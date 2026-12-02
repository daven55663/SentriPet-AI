#if DEBUG
import SentriPetKit
import SwiftUI

/// Launch arguments for trying a debug build on a simulator without touching it (CI takes its screenshots this way):
/// `-unpair`, `-pair <link>` (and wait for the first numbers), `-show-picker`, `-scroll-details`, `-scroll-away`,
/// `-render-widgets`.
@MainActor
enum DebugTools {
    static func run(_ model: AppModel) async {
        let args = ProcessInfo.processInfo.arguments
        if args.contains("-unpair") { model.unpair() }
        if let i = args.firstIndex(of: "-pair"), i + 1 < args.count {
            model.pair(args[i + 1])
            for _ in 0..<40 where model.view.snapshot == nil {
                try? await Task.sleep(nanoseconds: 250_000_000)
                model.view = SyncState().view()
            }
        }
        if args.contains("-show-picker") { model.picking = true }
        if args.contains("-scroll-details") {
            try? await Task.sleep(nanoseconds: 800_000_000)
            model.scrollToDetails = true
        }
        if args.contains("-scroll-away") {
            try? await Task.sleep(nanoseconds: 3_000_000_000)
            model.scrollToAway = true
        }
        if args.contains("-render-widgets") { WidgetRender.run() }
    }
}

/// Draws every widget size, light and dark, into Documents/widgets (the simulator cannot add widgets by itself).
@MainActor
enum WidgetRender {
    static func run() {
        let now = Date()
        var entry = RingsEntry.load(now: now)
        if entry.main.isEmpty { entry = .sample(now: now) }
        let fm = FileManager.default
        let dir = fm.urls(for: .documentDirectory, in: .userDomainMask)[0].appendingPathComponent("widgets", isDirectory: true)
        try? fm.removeItem(at: dir)
        try? fm.createDirectory(at: dir, withIntermediateDirectories: true)

        let home: [(String, CGSize, AnyView)] = [
            ("small", CGSize(width: 170, height: 170), AnyView(SmallRings(entry: entry))),
            ("medium", CGSize(width: 364, height: 170), AnyView(MediumRings(entry: entry))),
            ("large", CGSize(width: 364, height: 382), AnyView(LargeRings(entry: entry))),
        ]
        for (scheme, suffix) in [(ColorScheme.light, "light"), (ColorScheme.dark, "dark")] {
            for (name, size, view) in home {
                let card = view
                    .padding(16)
                    .frame(width: size.width, height: size.height)
                    .background(Color("WidgetBackground"))
                    .clipShape(RoundedRectangle(cornerRadius: 22, style: .continuous))
                    .padding(12)
                    .background(scheme == .dark ? Color.black : Color(white: 0.88))
                    .environment(\.colorScheme, scheme)
                save(card, to: dir.appendingPathComponent("\(name)-\(suffix).png"))
            }
        }

        let lock: [(String, CGSize, AnyView)] = [
            ("circular", CGSize(width: 76, height: 76), AnyView(CircularRing(entry: entry))),
            ("rectangular", CGSize(width: 172, height: 76), AnyView(RectangularRings(entry: entry))),
            ("inline", CGSize(width: 300, height: 24), AnyView(InlineText(entry: entry))),
        ]
        for (name, size, view) in lock {
            let face = view
                .frame(width: size.width, height: size.height)
                .foregroundStyle(.white)
                .padding(12)
                .background(Color(red: 0.12, green: 0.16, blue: 0.3))
                .environment(\.colorScheme, .dark)
            save(face, to: dir.appendingPathComponent("lock-\(name).png"))
        }
        try? Data("done".utf8).write(to: dir.appendingPathComponent("done.txt"))
    }

    private static func save<V: View>(_ view: V, to url: URL) {
        let renderer = ImageRenderer(content: view)
        renderer.scale = 3
        if let data = renderer.uiImage?.pngData() { try? data.write(to: url) }
    }
}
#endif
