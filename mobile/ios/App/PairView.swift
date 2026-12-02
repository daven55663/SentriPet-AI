import AVFoundation
import SentriPetKit
import SwiftUI
import Vision
import VisionKit

/// Pairing: three steps, the in-app scanner (or the Camera app) and a field for the link.
struct PairView: View {
    @EnvironmentObject private var model: AppModel
    @State private var link = ""
    @State private var scanning = false

    var body: some View {
        NavigationStack {
            List {
                Section {
                    VStack(spacing: 18) {
                        AppIconView(size: 88)
                        Text(verbatim: L("pair_title"))
                            .font(.title.bold())
                            .multilineTextAlignment(.center)
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.top, 12)
                    .listRowBackground(Color.clear)
                }
                Section {
                    StepRow(number: 1, text: L("pair_step_1"))
                    StepRow(number: 2, text: L("pair_step_2"))
                    StepRow(number: 3, text: L("pair_step_3"))
                } footer: {
                    Text(verbatim: L("pair_network_note"))
                }
                Section {
                    Button(action: scan) {
                        Text(verbatim: L("scan_qr"))
                            .font(.headline)
                            .frame(maxWidth: .infinity, minHeight: 50)
                    }
                    .buttonStyle(.borderedProminent)
                    .buttonBorderShape(.roundedRectangle(radius: 14))
                    .listRowInsets(EdgeInsets())
                    .listRowBackground(Color.clear)
                }
                Section {
                    HStack {
                        TextField(text: $link, prompt: Text(verbatim: "sentripet://pair?v=1&s=…")) {
                            Text(verbatim: L("paste_label"))
                        }
                        .keyboardType(.URL)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .submitLabel(.done)
                        .onSubmit { if !link.isEmpty { model.pair(link) } }
                        Button(L("pair_button")) { model.pair(link) }
                            .fontWeight(.semibold)
                            .disabled(link.trimmingCharacters(in: .whitespaces).isEmpty)
                    }
                } header: {
                    Text(verbatim: L("paste_label"))
                } footer: {
                    if let message = model.message {
                        Text(verbatim: message).foregroundStyle(.red)
                    }
                }
            }
            .listStyle(.insetGrouped)
            .sheet(isPresented: $scanning) {
                ScannerSheet { code in
                    scanning = false
                    model.pair(code)
                }
            }
        }
    }

    private func scan() {
        Task {
            // the scanner counts as unavailable until the camera is allowed, so ask the first time
            if AVCaptureDevice.authorizationStatus(for: .video) == .notDetermined {
                _ = await AVCaptureDevice.requestAccess(for: .video)
            }
            if DataScannerViewController.isSupported && DataScannerViewController.isAvailable {
                model.message = nil
                scanning = true
            } else {
                model.message = L("scanner_unavailable_ios")
            }
        }
    }
}

private struct StepRow: View {
    let number: Int
    let text: String

    var body: some View {
        HStack(spacing: 14) {
            Text(verbatim: String(number))
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(.white)
                .frame(width: 26, height: 26)
                .background(Circle().fill(Color.accentColor))
            Text(verbatim: text)
                .font(.subheadline)
        }
        .padding(.vertical, 4)
    }
}

/// The camera, scanning for the pairing QR code only.
private struct ScannerSheet: View {
    let onCode: (String) -> Void
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            QRScanner(onCode: onCode)
                .ignoresSafeArea()
                .navigationTitle(Text(verbatim: L("scan_qr")))
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .cancellationAction) {
                        Button(L("cancel")) { dismiss() }
                    }
                }
        }
    }
}

private struct QRScanner: UIViewControllerRepresentable {
    let onCode: (String) -> Void

    func makeUIViewController(context: Context) -> DataScannerViewController {
        let scanner = DataScannerViewController(
            recognizedDataTypes: [.barcode(symbologies: [.qr])],
            qualityLevel: .balanced,
            recognizesMultipleItems: false,
            isHighFrameRateTrackingEnabled: false,
            isHighlightingEnabled: true)
        scanner.delegate = context.coordinator
        DispatchQueue.main.async { try? scanner.startScanning() }
        return scanner
    }

    func updateUIViewController(_ controller: DataScannerViewController, context: Context) {}

    func makeCoordinator() -> Coordinator { Coordinator(onCode: onCode) }

    @MainActor
    final class Coordinator: NSObject, DataScannerViewControllerDelegate {
        let onCode: (String) -> Void
        private var done = false

        init(onCode: @escaping (String) -> Void) {
            self.onCode = onCode
        }

        func dataScanner(_ dataScanner: DataScannerViewController, didAdd addedItems: [RecognizedItem],
                         allItems: [RecognizedItem]) {
            guard !done else { return }
            for item in addedItems {
                if case let .barcode(code) = item, let text = code.payloadStringValue, text.hasPrefix(Pairing.prefix) {
                    done = true
                    dataScanner.stopScanning()
                    onCode(text)
                    return
                }
            }
        }
    }
}
