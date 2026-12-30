#!/usr/bin/env python3
"""Assembles BurnLocker.swiftpm — the same app as the Xcode project, laid out
as a Swift Playgrounds "app project" so it can be built and run directly on
an iPad with no Mac.

Nothing is forked: this copies the exact Swift sources from BurnLocker/
(App/, Core/, Views/) and the asset catalog, and adds the one thing
Playgrounds needs that Xcode projects don't have — a Package.swift.

Usage (from the ios/ folder):
    python3 tools/make_playgrounds_package.py [output_dir]
Default output: ../ios-playgrounds/BurnLocker.swiftpm
"""
import pathlib, shutil, sys

ios = pathlib.Path(__file__).resolve().parent.parent
src = ios / "BurnLocker"
out_root = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else ios.parent / "ios-playgrounds"
pkg = out_root / "BurnLocker.swiftpm"

if pkg.exists():
    shutil.rmtree(pkg)
pkg.mkdir(parents=True)

for folder in ("App", "Core", "Views"):
    shutil.copytree(src / folder, pkg / folder)
shutil.copytree(src / "Assets.xcassets", pkg / "Assets.xcassets")

(pkg / "Package.swift").write_text('''// swift-tools-version: 5.8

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
''')
print("wrote", pkg)
