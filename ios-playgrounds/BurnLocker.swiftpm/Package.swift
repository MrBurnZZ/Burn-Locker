// swift-tools-version: 5.8

// AppleProductTypes is what makes this folder a Swift Playgrounds / Xcode
// "app project" rather than a plain Swift package: it provides the
// .iOSApplication product below (name, icon, supported devices, etc.).
import PackageDescription
import AppleProductTypes

let package = Package(
    name: "Burn Locker",
    platforms: [
        .iOS("16.0")
    ],
    products: [
        .iOSApplication(
            name: "Burn Locker",
            targets: ["AppModule"],
            // Playgrounds may ask you to change this to something unique to
            // you (it must be a reverse-domain-style identifier).
            bundleIdentifier: "com.burnlocker.app",
            displayVersion: "1.0.0",
            bundleVersion: "1",
            appIcon: .asset("AppIcon"),
            accentColor: .presetColor(.purple),
            supportedDeviceFamilies: [
                .pad,
                .phone
            ],
            supportedInterfaceOrientations: [
                .portrait,
                .landscapeRight,
                .landscapeLeft,
                .portraitUpsideDown(.when(deviceFamilies: [.pad]))
            ]
        )
    ],
    targets: [
        .executableTarget(
            name: "AppModule",
            path: "."
        )
    ]
)
