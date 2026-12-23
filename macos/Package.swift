// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "SnapFind",
    defaultLocalization: "zh-Hans",
    platforms: [
        .macOS(.v14)
    ],
    products: [
        .executable(name: "SnapFind", targets: ["SnapFind"]),
        .executable(name: "SnapFindOCR", targets: ["SnapFindOCR"])
    ],
    targets: [
        .executableTarget(
            name: "SnapFind",
            path: "Sources/SnapFind",
            exclude: ["Resources/Info.plist"],
            resources: [
                .copy("Resources/modelpacks.json"),
                .copy("Resources/AppIcon.icns")
            ],
            linkerSettings: [
                .linkedFramework("AppKit"),
                .linkedFramework("Carbon"),
                .linkedFramework("ServiceManagement")
            ]
        ),
        .executableTarget(
            name: "SnapFindOCR",
            path: "Sources/SnapFindOCR",
            exclude: [
                "Engines/ort_bridge.c",
                "Engines/ort_bridge.h"
            ],
            linkerSettings: [
                .linkedFramework("Vision"),
                .linkedFramework("CoreGraphics"),
                .linkedFramework("ImageIO"),
                .linkedFramework("Accelerate")
            ]
        )
    ]
)
