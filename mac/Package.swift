// swift-tools-version: 6.0
// The Ollo Mac app: the page in a window of its own, and a menu bar item. build.sh turns the executable into
// Ollo.app; `swift build` alone only compiles it, and `swift test` runs the tests.
import PackageDescription

let package = Package(
    name: "Ollo",
    platforms: [.macOS(.v14)],
    dependencies: [
        // Updates (Check for Updates…), pinned: a new version is a deliberate change.
        .package(url: "https://github.com/sparkle-project/Sparkle", exact: "2.10.1"),
    ],
    targets: [
        .executableTarget(name: "Ollo", dependencies: [.product(name: "Sparkle", package: "Sparkle")], path: "Sources/Ollo"),
        .testTarget(name: "OlloTests", dependencies: ["Ollo"], path: "Tests/OlloTests"),
    ]
)
