import BackgroundTasks
import SentriPetKit
import SwiftUI
import WidgetKit

@main
struct SentriPetApp: App {
    @UIApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    @StateObject private var model = AppModel()

    var body: some Scene {
        WindowGroup {
            RootView()
                .environmentObject(model)
                // a pairing link: the Camera app scanned the desktop's QR code
                .onOpenURL { model.pair($0.absoluteString) }
        }
        .backgroundTask(.appRefresh(AppRefresh.id)) {
            AppRefresh.schedule()
            await Sync.refresh(budget: 20)
            await Notices.update()
        }
    }
}

/// iOS wakes the app now and then to fetch new numbers (how often is up to iOS); the widgets also fetch for themselves.
enum AppRefresh {
    static let id = "io.github.daven55663.sentripet.refresh"

    static func schedule() {
        let request = BGAppRefreshTaskRequest(identifier: id)
        request.earliestBeginDate = Date(timeIntervalSinceNow: 15 * 60)
        try? BGTaskScheduler.shared.submit(request)
    }
}

@MainActor
final class AppModel: ObservableObject {
    @Published var view: SyncView
    @Published var busy = false
    @Published var message: String?
    @Published var chosen: [String]?
    @Published var now = Date()
    @Published var picking = false
    @Published var scrollToDetails = false
    @Published var scrollToAway = false
    /// Away from home: the user wants notifications, and iOS lets the app show them.
    @Published var notify = RemoteStore().notify
    @Published var notifyAllowed = true

    private var loop: Task<Void, Never>?

    init() {
        view = SyncState().view()
        chosen = MainChoice.chosen()
    }

    func refresh() async {
        if busy { return }
        busy = true
        await Sync.refresh()
        view = SyncState().view()
        now = Date()
        busy = false
        await Notices.update()
        notifyAllowed = await Notices.allowed()
    }

    /// The notifications switch (away from home): asks iOS when it is turned on.
    func setNotify(_ on: Bool) async {
        let store = RemoteStore()
        store.notify = on
        notify = on
        if on { _ = await Notices.ask() }
        notifyAllowed = await Notices.allowed()
        await Notices.update()
    }

    func pair(_ link: String) {
        guard let p = Pairing.parse(link) else {
            message = L("bad_link")
            return
        }
        message = nil
        let store = PairingStore()
        // the same computer again (the same QR code scanned twice): keep what the phone already has
        let same = store.load()?.secret == p.secret
        guard store.save(p) else {
            // the old secret is gone as well: show the pairing screen with the message
            message = L("pair_save_failed")
            view = SyncState().view()
            return
        }
        if !same {
            SyncState().clear()
            MainChoice.forget()
            RemoteStore().forgetAll()
            Notices.forget()
            notify = false
            chosen = nil
        }
        view = SyncState().view()
        AppRefresh.schedule()
        Task { await refresh() }
    }

    func unpair() {
        // off the relay's push list first (best effort: the relay forgets it anyway when the pass runs out)
        let remotes = RemoteStore()
        if remotes.registered != nil, let remote = remotes.load(), remote.valid(Date()) {
            let device = remotes.deviceId
            Task.detached { _ = await RelayClient.unregister(remote, device: device) }
        }
        remotes.forgetAll()
        Notices.forget()
        notify = false
        PairingStore().clear()
        SyncState().clear()
        MainChoice.forget()
        chosen = nil
        view = SyncState().view()
        WidgetCenter.shared.reloadAllTimelines()
    }

    func choose(_ ids: [String]) {
        MainChoice.choose(ids)
        chosen = ids
    }

    /// While the app is in front: fetch now and every minute, and keep the countdowns moving. Starting it twice (at
    /// launch both `.task` and the scene becoming active do) keeps the loop that runs: a new one would cancel its fetch.
    func start() {
        if loop != nil { return }
        loop = Task { [weak self] in
            while !Task.isCancelled {
                guard let self else { return }
                if self.view.paired { await self.refresh() }
                for _ in 0..<4 {
                    try? await Task.sleep(nanoseconds: 15_000_000_000)
                    if Task.isCancelled { return }
                    self.now = Date()
                }
            }
        }
    }

    func stop() {
        loop?.cancel()
        loop = nil
    }
}

struct RootView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.scenePhase) private var phase

    var body: some View {
        Group {
            if model.view.paired {
                UsageView()
            } else {
                PairView()
            }
        }
        .onChange(of: phase) { _, now in
            if now == .active {
                model.start()
            } else {
                model.stop()
                if now == .background {
                    AppRefresh.schedule()
                    WidgetCenter.shared.reloadAllTimelines()
                }
            }
        }
        .task {
            #if DEBUG
            await DebugTools.run(model)
            #endif
            model.start()
        }
    }
}
