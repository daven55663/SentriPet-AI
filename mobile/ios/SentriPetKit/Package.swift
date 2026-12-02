// swift-tools-version: 5.9
// The parts of the iOS app that need no device: the phone-sync format (docs/phone-sync.md) and the choice of the
// main AIs. `swift test` checks them on a Mac against mobile/shared/test-vectors.json, like the desktop and Android.
import PackageDescription

let package = Package(
    name: "SentriPetKit",
    platforms: [.iOS(.v17), .macOS(.v14)],
    products: [
        .library(name: "SentriPetKit", targets: ["SentriPetKit"]),
    ],
    targets: [
        .target(name: "SentriPetKit"),
        .testTarget(name: "SentriPetKitTests", dependencies: ["SentriPetKit"]),
    ]
)
