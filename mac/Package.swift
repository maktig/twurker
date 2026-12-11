// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "Twurker",
    platforms: [.macOS(.v13)],
    targets: [
        // Pure logic (Foundation only) so it can be unit-tested without a UI.
        .target(name: "LurkerCore", path: "Sources/LurkerCore"),
        // The menu bar app itself (AppKit + SwiftUI + WebKit).
        .executableTarget(
            name: "Twurker",
            dependencies: ["LurkerCore"],
            path: "Sources/Twurker"
        ),
        .testTarget(
            name: "LurkerCoreTests",
            dependencies: ["LurkerCore"],
            path: "Tests/LurkerCoreTests"
        ),
    ]
)
