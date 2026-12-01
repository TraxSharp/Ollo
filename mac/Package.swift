// swift-tools-version: 6.0
// The Ollo Mac app: the page in a window of its own, and a menu bar item. build.sh turns the executable into
// Ollo.app; `swift build` alone only compiles it, and `swift test` runs the tests.
import PackageDescription

let package = Package(
    name: "Ollo",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(name: "Ollo", path: "Sources/Ollo"),
        .testTarget(name: "OlloTests", dependencies: ["Ollo"], path: "Tests/OlloTests"),
    ]
)
