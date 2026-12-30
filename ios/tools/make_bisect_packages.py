#!/usr/bin/env python3
"""Builds two small Swift Playgrounds projects used to find WHICH layer fails
to compile when the full app says "Build failed" and the error text isn't
available:

  Test1-Hello.swiftpm  same manifest + asset catalog as the real app, but
                       one trivial screen. Fails => packaging/manifest issue.
  Test2-Core.swiftpm   Test1 + all of Core/ (crypto, vault, storage) + the
                       crash reporter, with a tiny screen that runs the
                       crypto self-test. Fails => a compile error in Core.

If both build, the problem is in App/ or Views/ (the full app).
Usage (from ios/): python3 tools/make_bisect_packages.py
"""
import pathlib, shutil

ios = pathlib.Path(__file__).resolve().parent.parent
src = ios / "BurnLocker"
out = ios.parent / "ios-playgrounds"

MANIFEST = '''// swift-tools-version: 5.8
import PackageDescription
import AppleProductTypes

let package = Package(
    name: "%(name)s",
    platforms: [
        .iOS("16.0")
    ],
    products: [
        .iOSApplication(
            name: "%(name)s",
            targets: ["AppModule"],
            bundleIdentifier: "%(bundle)s",
            displayVersion: "1.0",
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
'''

HELLO = '''import SwiftUI

@main
struct HelloApp: App {
    var body: some Scene {
        WindowGroup {
            VStack(spacing: 12) {
                Image(systemName: "lock.fill").font(.system(size: 48))
                Text("Test 1 builds and runs").font(.title2.bold())
                Text("Packaging and manifest are fine.").foregroundStyle(.secondary)
            }
            .padding()
        }
    }
}
'''

CORE = '''import SwiftUI

@main
struct CoreTestApp: App {
    init() { CrashReporter.install() }
    var body: some Scene {
        WindowGroup { CoreTestView() }
    }
}

struct CoreTestView: View {
    @State private var lines: [String] = []
    @State private var running = false
    @State private var verdict = ""

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 12) {
                Text("Test 2: Core compiled").font(.title2.bold())
                Text("Tap the button to run the crypto self-test (about 1 s, or a few seconds on the fallback).")
                    .foregroundStyle(.secondary)
                Button(running ? "Running..." : "Run crypto self-test") {
                    Task {
                        running = true
                        let outcome = await CryptoSelfTest.run()
                        lines = outcome.lines
                        verdict = outcome.passed ? "ALL PASSED" : "SOMETHING FAILED"
                        running = false
                    }
                }
                .buttonStyle(.borderedProminent)
                .disabled(running)
                if !verdict.isEmpty { Text(verdict).font(.headline) }
                ForEach(lines, id: \\.self) { line in
                    Text(line)
                        .font(.system(.footnote, design: .monospaced))
                        .textSelection(.enabled)
                }
            }
            .padding()
        }
    }
}
'''

def make(dirname, name, bundle, main_code, with_core, extra=None):
    pkg = out / dirname
    if pkg.exists():
        shutil.rmtree(pkg)
    pkg.mkdir(parents=True)
    shutil.copytree(src / "Assets.xcassets", pkg / "Assets.xcassets")
    (pkg / "Package.swift").write_text(MANIFEST % {"name": name, "bundle": bundle})
    (pkg / "TestApp.swift").write_text(main_code)
    if with_core:
        shutil.copytree(src / "Core", pkg / "Core")
        (pkg / "CrashReporter.swift").write_text((src / "App" / "CrashReporter.swift").read_text())
    if extra:
        extra(pkg)
    print("wrote", pkg)

STUB_ROOT = '''import SwiftUI

struct RootView: View {
    @EnvironmentObject private var appModel: AppModel
    var body: some View {
        VStack(spacing: 12) {
            Text("Test 3: App layer compiled").font(.title2.bold())
            Text("Screen: \\(appModel.screen.debugName)").foregroundStyle(.secondary)
        }
        .padding()
    }
}
'''

STUB_EXPORT = '''import SwiftUI
struct ExportView: View { var body: some View { Text("export stub") } }
'''
STUB_IMPORT = '''import SwiftUI
struct ImportView: View { var body: some View { Text("import stub") } }
'''
STUB_LEGAL = '''import SwiftUI
enum LegalDocuments {
    static let termsOfService = "<p>stub</p>"
    static let privacyPolicy = "<p>stub</p>"
}
struct LegalDocumentView: View {
    let html: String
    let title: String
    var body: some View { Text(title) }
}
'''

def add_app(pkg):
    for f in ("AppModel.swift", "AppSettings.swift", "BurnLockerApp.swift"):
        shutil.copy(src / "App" / f, pkg / f)
    (pkg / "TestApp.swift").unlink()          # the real @main replaces it
    (pkg / "RootView.swift").write_text(STUB_ROOT)

def add_views(pkg, stub_export, stub_import, stub_legal):
    add_app(pkg)
    (pkg / "RootView.swift").unlink()
    for f in (src / "Views").glob("*.swift"):
        n = f.name
        if n == "ExportView.swift" and stub_export: continue
        if n == "ImportView.swift" and stub_import: continue
        if n in ("LegalDocumentView.swift", "LegalDocuments.swift") and stub_legal: continue
        shutil.copy(f, pkg / n)
    if stub_export: (pkg / "ExportView.swift").write_text(STUB_EXPORT)
    if stub_import: (pkg / "ImportView.swift").write_text(STUB_IMPORT)
    if stub_legal: (pkg / "LegalStub.swift").write_text(STUB_LEGAL)

make("Test1-Hello.swiftpm", "Test One", "com.burnlocker.testone", HELLO, False)
make("Test2-Core.swiftpm", "Test Two", "com.burnlocker.testtwo", CORE, True)

make("Test3-App.swiftpm", "Test Three", "com.burnlocker.testthree", CORE, True, add_app)
make("Test4-ViewsNoFiles.swiftpm", "Test Four", "com.burnlocker.testfour", CORE, True,
     lambda p: add_views(p, True, True, True))
make("Test5-ViewsPlusLegal.swiftpm", "Test Five", "com.burnlocker.testfive", CORE, True,
     lambda p: add_views(p, True, True, False))
make("Test6-ViewsPlusFiles.swiftpm", "Test Six", "com.burnlocker.testsix", CORE, True,
     lambda p: add_views(p, False, False, True))

make("Test7-ExportOnly.swiftpm", "Test Seven", "com.burnlocker.testseven", CORE, True,
     lambda p: add_views(p, False, True, False))
make("Test8-ImportOnly.swiftpm", "Test Eight", "com.burnlocker.testeight", CORE, True,
     lambda p: add_views(p, True, False, False))

def with_export_variant(variant):
    def f(p):
        add_views(p, False, False, False)
        shutil.copy(ios / "tools" / "export_variants" / ("ExportView_%s.swift" % variant), p / "ExportView.swift")
    return f

make("Test9A-ExportFileSheet.swiftpm", "Test Nine A", "com.burnlocker.testninea", CORE, True, with_export_variant("A"))
make("Test9B-ExportShareSheet.swiftpm", "Test Nine B", "com.burnlocker.testnineb", CORE, True, with_export_variant("B"))
