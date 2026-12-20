// swift-tools-version: 6.2
import PackageDescription

let package = Package(
    name: "DeskHost",
    products: [.executable(name: "SwitcherHost", targets: ["SwitcherHost"])],
    targets: [
        .target(name: "SwitcherPlatform", linkerSettings: [
            .linkedLibrary("advapi32", .when(platforms: [.windows])),
            .linkedLibrary("ole32", .when(platforms: [.windows]))
        ]),
        .target(name: "SwitcherCore", dependencies: ["SwitcherPlatform"]),
        .executableTarget(name: "SwitcherHost", dependencies: ["SwitcherCore"])
    ]
)
