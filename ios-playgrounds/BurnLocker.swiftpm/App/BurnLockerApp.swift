// App/BurnLockerApp.swift
//
// Entry point. Builds the app's one Vault instance — backed by
// FileVaultStorage, i.e. the real on-disk, backed-up-excluded,
// NSFileProtectionComplete JSON file described in
// Core/FileVaultStorage.swift — and the one AppModel that owns navigation
// and session state, then wires scene-phase changes into
// AppModel.handleScenePhaseChange. See AppModel's file comment for why
// backgrounding locks the vault immediately on this platform, unlike the
// desktop ports' "stay unlocked while minimized, resume on reopen."

import SwiftUI

// Brand accent (mauve), the same colours the Windows theme, extension and
// webapp use: #8B5A82 in light mode, #B57FAC in dark mode.
extension Color {
    static let brandPrimary = Color(UIColor { traits in
        traits.userInterfaceStyle == .dark
            ? UIColor(red: 0.710, green: 0.498, blue: 0.675, alpha: 1)
            : UIColor(red: 0.545, green: 0.353, blue: 0.510, alpha: 1)
    })
}

@main
struct BurnLockerApp: App {
    @StateObject private var appModel: AppModel
    @StateObject private var settings = AppSettings()
    @Environment(\.scenePhase) private var scenePhase

    init() {
        CrashReporter.install()
        let vault = Vault(storage: FileVaultStorage())
        _appModel = StateObject(wrappedValue: AppModel(vault: vault))
    }

    var body: some Scene {
        WindowGroup {
            RootView()
                .environmentObject(appModel)
                .environmentObject(settings)
                .preferredColorScheme(settings.theme.colorScheme)
                .tint(Color.brandPrimary)
                .task {
                    await appModel.start()
                }
        }
        // Single-parameter closure form (rather than the newer
        // (oldValue, newValue) one) deliberately, to stay compatible with
        // this project's iOS 16 minimum deployment target.
        .onChange(of: scenePhase) { newPhase in
            appModel.handleScenePhaseChange(newPhase)
        }
    }
}
