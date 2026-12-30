// Views/ToolsView.swift
//
// Tools screen: password generator, passphrase generator, username generator
// and password-strength tester. Mirrors mountToolsView() in core/tools-ui.js and
// the Windows ToolsView. Nothing is saved: generated values and the tested
// password are @State here, so leaving the screen (or locking) discards them.

import SwiftUI

struct ToolsView: View {
    @EnvironmentObject private var appModel: AppModel
    @ObservedObject private var state = ToolsState.shared

    private enum Tab: String, CaseIterable, Identifiable {
        case password = "Password"
        case passphrase = "Passphrase"
        case username = "Username"
        case strength = "Strength"
        var id: String { rawValue }
    }

    @State private var tab: Tab = .password

    @State private var generatedPassword = ""

    @State private var passphraseOptions = PassphraseOptions()
    @State private var generatedPassphrase = ""
    @State private var passphraseBits = 0.0

    @State private var usernameOptions = UsernameOptions()
    @State private var generatedUsername = ""

    @State private var testPassword = ""
    @State private var showTestPassword = false

    var body: some View {
        Form {
            Section {
                Picker("Tool", selection: $tab) {
                    ForEach(Tab.allCases) { t in
                        Text(t.rawValue).tag(t)
                    }
                }
                .pickerStyle(.segmented)
            } footer: {
                Text("Everything here is generated on this device. Nothing is saved, and it is cleared when you leave this screen or lock.")
            }

            switch tab {
            case .password:
                passwordSections
            case .passphrase:
                passphraseSections
            case .username:
                usernameSections
            case .strength:
                strengthSections
            }
        }
        .navigationTitle("Tools")
        .toolbar {
            ToolbarItem(placement: .cancellationAction) {
                Button("Done") { appModel.screen = .vaultList }
            }
        }
        .onAppear { ensureGenerated() }
        .onChange(of: tab) { _ in
            appModel.resetIdleTimer()
            ensureGenerated()
        }
    }

    // MARK: - Password

    @ViewBuilder
    private var passwordSections: some View {
        Section {
            outputText(generatedPassword)
            if !generatedPassword.isEmpty {
                StrengthMeterView(password: generatedPassword, showTips: false)
            }
            generateCopyRow(copyText: generatedPassword, toast: "Password copied") {
                regeneratePassword()
            }
        }
        Section("Options") {
            PasswordOptionsView(state: state) { regeneratePassword() }
        }
    }

    private func regeneratePassword() {
        generatedPassword = Tools.generatePassword(state.password)
        appModel.resetIdleTimer()
    }

    // MARK: - Passphrase

    @ViewBuilder
    private var passphraseSections: some View {
        Section {
            outputText(generatedPassphrase)
            if !generatedPassphrase.isEmpty {
                // Exact entropy of the generator, not the pattern estimate.
                StrengthMeterView(password: generatedPassphrase, bitsOverride: passphraseBits, showTips: false)
            }
            generateCopyRow(copyText: generatedPassphrase, toast: "Passphrase copied") {
                regeneratePassphrase()
            }
        }
        Section {
            Stepper(
                "Words: \(passphraseOptions.words)",
                value: Binding(
                    get: { passphraseOptions.words },
                    set: { newValue in
                        passphraseOptions.words = newValue
                        regeneratePassphrase()
                    }
                ),
                in: Tools.passphraseMinWords...Tools.passphraseMaxWords
            )
            Picker("Separator", selection: Binding(
                get: { passphraseOptions.separator },
                set: { newValue in
                    passphraseOptions.separator = newValue
                    regeneratePassphrase()
                }
            )) {
                Text("Hyphen  -").tag("-")
                Text("Period  .").tag(".")
                Text("Underscore  _").tag("_")
                Text("Space").tag(" ")
                Text("None").tag("")
                Text("Random symbols").tag("random")
            }
            Toggle("Capitalize words", isOn: Binding(
                get: { passphraseOptions.capitalize },
                set: { newValue in
                    passphraseOptions.capitalize = newValue
                    regeneratePassphrase()
                }
            ))
            Toggle("Add a number", isOn: Binding(
                get: { passphraseOptions.includeNumber },
                set: { newValue in
                    passphraseOptions.includeNumber = newValue
                    regeneratePassphrase()
                }
            ))
        } header: {
            Text("Options")
        } footer: {
            Text("Words come from the EFF large wordlist (\(Wordlists.effWords.count) words, about \(String(format: "%.1f", log2(Double(Wordlists.effWords.count)))) bits each).")
        }
    }

    private func regeneratePassphrase() {
        let result = Tools.generatePassphrase(passphraseOptions)
        generatedPassphrase = result.text
        passphraseBits = result.bits
        appModel.resetIdleTimer()
    }

    // MARK: - Username

    @ViewBuilder
    private var usernameSections: some View {
        Section {
            outputText(generatedUsername)
            generateCopyRow(copyText: generatedUsername, toast: "Username copied") {
                regenerateUsername()
            }
        } footer: {
            if usernameOptions.style == .alias && !generatedUsername.isEmpty {
                Text("Add this tag to your own email address, e.g. you+\(generatedUsername)@example.com, to give each site its own alias.")
            }
        }
        Section("Options") {
            Picker("Style", selection: Binding(
                get: { usernameOptions.style },
                set: { newValue in
                    usernameOptions.style = newValue
                    regenerateUsername()
                }
            )) {
                Text("Two words").tag(UsernameStyle.words)
                Text("Random letters and digits").tag(UsernameStyle.random)
                Text("Email alias tag").tag(UsernameStyle.alias)
            }

            if usernameOptions.style == .random {
                Stepper(
                    "Length: \(usernameOptions.length)",
                    value: Binding(
                        get: { usernameOptions.length },
                        set: { newValue in
                            usernameOptions.length = newValue
                            regenerateUsername()
                        }
                    ),
                    in: Tools.usernameMinRandomLength...Tools.usernameMaxRandomLength
                )
            } else {
                Picker("Separator", selection: Binding(
                    get: { usernameOptions.separator },
                    set: { newValue in
                        usernameOptions.separator = newValue
                        regenerateUsername()
                    }
                )) {
                    Text("None").tag("")
                    Text("Hyphen  -").tag("-")
                    Text("Underscore  _").tag("_")
                    Text("Period  .").tag(".")
                }
                Stepper(
                    "Digits: \(usernameOptions.digits)",
                    value: Binding(
                        get: { usernameOptions.digits },
                        set: { newValue in
                            usernameOptions.digits = newValue
                            regenerateUsername()
                        }
                    ),
                    in: 0...Tools.usernameMaxDigits
                )
            }

            Toggle("Capitalize", isOn: Binding(
                get: { usernameOptions.capitalize },
                set: { newValue in
                    usernameOptions.capitalize = newValue
                    regenerateUsername()
                }
            ))
        }
    }

    private func regenerateUsername() {
        generatedUsername = Tools.generateUsername(usernameOptions)
        appModel.resetIdleTimer()
    }

    // MARK: - Strength

    @ViewBuilder
    private var strengthSections: some View {
        Section {
            HStack {
                Group {
                    if showTestPassword {
                        TextField("Type or paste a password to test", text: $testPassword)
                    } else {
                        SecureField("Type or paste a password to test", text: $testPassword)
                    }
                }
                .textInputAutocapitalization(.never)
                .autocorrectionDisabled()

                Button(showTestPassword ? "Hide" : "Show") {
                    showTestPassword.toggle()
                }
                .font(.footnote)
                .buttonStyle(.borderless)
            }
            if !testPassword.isEmpty {
                StrengthMeterView(password: testPassword)
            }
        } footer: {
            Text("This is an estimate of how hard the password is to guess. It is checked on this device only.")
        }
        .onChange(of: testPassword) { _ in appModel.resetIdleTimer() }
    }

    // MARK: - Shared

    private func ensureGenerated() {
        switch tab {
        case .password:
            if generatedPassword.isEmpty { regeneratePassword() }
        case .passphrase:
            if generatedPassphrase.isEmpty { regeneratePassphrase() }
        case .username:
            if generatedUsername.isEmpty { regenerateUsername() }
        case .strength:
            break
        }
    }

    private func outputText(_ value: String) -> some View {
        Text(value.isEmpty ? " " : value)
            .font(.system(.body, design: .monospaced))
            .textSelection(.enabled)
            .frame(maxWidth: .infinity, alignment: .leading)
    }

    private func generateCopyRow(copyText: String, toast: String, generate: @escaping () -> Void) -> some View {
        HStack {
            Button("Generate", action: generate)
                .buttonStyle(.borderedProminent)
            Button("Copy") {
                guard !copyText.isEmpty else { return }
                UIPasteboard.general.string = copyText
                appModel.showToast(toast)
                appModel.resetIdleTimer()
            }
            .buttonStyle(.bordered)
        }
    }
}
