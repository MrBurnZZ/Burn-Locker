// Views/SettingsView.swift
//
// Settings screen. Folds together what the browser extension spreads
// across a few different popup views (appearance, a separate "security
// hub" for duress-password status, the delete-vault confirmation's entry
// point) into one screen — same choice the Windows app's SettingsView
// makes, since a full screen has room for it. The actual duress
// setup/remove and delete-vault CONFIRMATION flows are still their own
// screens (DuressSetupView/DuressRemoveView/BurnConfirmView), same as the
// extension and the Windows app, since those need their own password
// fields.

import SwiftUI

struct SettingsView: View {
    @EnvironmentObject private var appModel: AppModel
    @EnvironmentObject private var settings: AppSettings

    @State private var hasDuressPassword = false
    @State private var showingTerms = false
    @State private var showingPrivacy = false
    @State private var isRunningSelfTest = false
    @State private var selfTestLines: [String] = []
    @State private var selfTestPassed: Bool?
    @State private var versionTaps = 0

    var body: some View {
        Form {
            Section("Appearance") {
                Picker("Theme", selection: $settings.theme) {
                    ForEach(ThemePreference.allCases) { theme in
                        Text(theme.label).tag(theme)
                    }
                }
            }

            Section("Security") {
                Text(hasDuressPassword ? "A duress password is currently set." : "No duress password is set.")
                    .foregroundStyle(.secondary)
                if hasDuressPassword {
                    Button("Remove duress password") { appModel.screen = .duressRemove }
                } else {
                    Button("Set up duress password") { appModel.screen = .duressSetup }
                }
            }

            Section("Danger zone") {
                Text("Permanently deletes this vault's saved logins from this device. There is no undo and nothing is recoverable afterward.")
                    .font(.footnote)
                    .foregroundStyle(.secondary)
                Button("Delete Vault", role: .destructive) { appModel.screen = .burnConfirm }
            }

            Section("Legal") {
                Button("Terms of Service") { showingTerms = true }
                Button("Privacy Policy") { showingPrivacy = true }
            }

            Section("About") {
                // Tapping this seven times unlocks "Developer options"
                // below (a deliberately hidden gesture: ordinary users never
                // need the diagnostics, and they shouldn't be one stray tap
                // away from them).
                Text(versionLabel)
                    .foregroundStyle(.secondary)
                    .contentShape(Rectangle())
                    .onTapGesture { registerVersionTap() }
            }

            if settings.developerMode {
                // Runs the built-in known-answer check
                // (Core/CryptoSelfTest.swift) on this device: confirms this
                // build's crypto produces exactly what the JavaScript
                // version does. Uses made-up data only — never touches the
                // real vault.
                Section("Developer options") {
                    Button {
                        Task { await runSelfTest() }
                    } label: {
                        if isRunningSelfTest {
                            HStack {
                                ProgressView()
                                Text("Running…")
                            }
                        } else {
                            Text("Run crypto self-test")
                        }
                    }
                    .disabled(isRunningSelfTest)

                    Text("Vault file protection: \(FileVaultStorage.describeProtection())")
                        .font(.footnote)
                        .foregroundStyle(.secondary)

                    if let selfTestPassed {
                        Text(selfTestPassed ? "All checks passed" : "A check FAILED — see below")
                            .fontWeight(.semibold)
                            .foregroundStyle(selfTestPassed ? Color.green : Color.red)
                    }
                    ForEach(selfTestLines, id: \.self) { line in
                        Text(line)
                            .font(.system(.footnote, design: .monospaced))
                            .foregroundStyle(.secondary)
                            .textSelection(.enabled)
                    }

                    Text("While this is on, the app also shows a \"last run report\" after an unexpected exit.")
                        .font(.footnote)
                        .foregroundStyle(.secondary)
                    Button("Turn off developer options") {
                        settings.developerMode = false
                        selfTestLines = []
                        selfTestPassed = nil
                    }
                }
            }
        }
        .navigationTitle("Settings")
        .toolbar {
            ToolbarItem(placement: .cancellationAction) {
                Button("Back") { appModel.screen = .vaultList }
            }
        }
        .task { await refreshDuressStatus() }
        .sheet(isPresented: $showingTerms) {
            LegalDocumentView(html: LegalDocuments.termsOfService, title: "Terms of Service")
        }
        .sheet(isPresented: $showingPrivacy) {
            LegalDocumentView(html: LegalDocuments.privacyPolicy, title: "Privacy Policy")
        }
    }

    private var versionLabel: String {
        let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "1.0.0"
        return "Burn Locker " + version
    }

    private func registerVersionTap() {
        if settings.developerMode { return }
        versionTaps += 1
        if versionTaps >= 7 {
            versionTaps = 0
            settings.developerMode = true
            appModel.showToast("Developer options enabled")
        }
    }

    private func runSelfTest() async {
        isRunningSelfTest = true
        selfTestLines = []
        selfTestPassed = nil
        let outcome = await CryptoSelfTest.run()
        selfTestLines = outcome.lines
        selfTestPassed = outcome.passed
        isRunningSelfTest = false
    }

    private func refreshDuressStatus() async {
        hasDuressPassword = (try? await appModel.vault.hasDuressPassword()) ?? false
    }
}
