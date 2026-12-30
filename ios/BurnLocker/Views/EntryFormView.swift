// Views/EntryFormView.swift
//
// Add/edit-login screen. Direct equivalent of popup.js's openEntryForm() +
// "form-entry" submit handler / the Windows port's EntryFormView,
// including the "Generate briefly shows the password so you can see what
// you got" behavior.

import SwiftUI

struct EntryFormView: View {
    @EnvironmentObject private var appModel: AppModel

    let entry: Entry?

    @State private var title = ""
    @State private var username = ""
    @State private var password = ""
    @State private var url = ""
    @State private var notes = ""
    @State private var isPasswordVisible = false

    // Inline generator: opened by the Generate button. Nothing touches the
    // password field until "Use this password" is tapped, and the preview is
    // discarded when the panel closes or the screen is left.
    @ObservedObject private var toolsState = ToolsState.shared
    @State private var showGenerator = false
    @State private var generatedPassword = ""

    var body: some View {
        Form {
            Section {
                TextField("Title", text: $title)
                TextField("Username", text: $username)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()

                HStack {
                    Group {
                        if isPasswordVisible {
                            TextField("Password", text: $password)
                        } else {
                            SecureField("Password", text: $password)
                        }
                    }
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()

                    Button(isPasswordVisible ? "Hide" : "Show") {
                        isPasswordVisible.toggle()
                    }
                    .font(.footnote)

                    Button("Generate") {
                        if showGenerator {
                            closeGenerator()
                        } else {
                            showGenerator = true
                            regenerate()
                        }
                    }
                    .font(.footnote)
                }

                if !password.isEmpty {
                    StrengthMeterView(password: password)
                }

                TextField("Website (optional)", text: $url)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                    .keyboardType(.URL)

                TextField("Notes (optional)", text: $notes, axis: .vertical)
                    .lineLimit(3...6)
            }

            if showGenerator {
                Section("Generate a password") {
                    Text(generatedPassword.isEmpty ? " " : generatedPassword)
                        .font(.system(.body, design: .monospaced))
                        .textSelection(.enabled)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    if !generatedPassword.isEmpty {
                        StrengthMeterView(password: generatedPassword, showTips: false)
                    }
                    HStack {
                        Button("Use this password") { useGenerated() }
                            .buttonStyle(.borderedProminent)
                        Button("Regenerate") { regenerate() }
                            .buttonStyle(.bordered)
                        Button("Close") { closeGenerator() }
                            .buttonStyle(.bordered)
                    }
                    PasswordOptionsView(state: toolsState) { regenerate() }
                }
            }

            Section {
                Button("Save") {
                    Task { await save() }
                }
                if entry != nil {
                    Button("Delete", role: .destructive) {
                        Task { await delete() }
                    }
                }
            }
        }
        .navigationTitle(entry == nil ? "Add login" : "Edit login")
        .toolbar {
            ToolbarItem(placement: .cancellationAction) {
                Button("Cancel") { appModel.screen = .vaultList }
            }
        }
        .onAppear {
            guard let entry else { return }
            title = entry.title
            username = entry.username
            password = entry.password
            url = entry.url
            notes = entry.notes
        }
    }

    private func regenerate() {
        generatedPassword = Tools.generatePassword(toolsState.password)
        appModel.resetIdleTimer()
    }

    private func closeGenerator() {
        showGenerator = false
        generatedPassword = ""
    }

    private func useGenerated() {
        guard !generatedPassword.isEmpty else { return }
        password = generatedPassword
        // Show it so you can see what was generated, same as the extension/Windows app.
        isPasswordVisible = true
        closeGenerator()
        appModel.resetIdleTimer()
    }

    private func save() async {
        let trimmedTitle = title.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedUsername = username.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedUrl = url.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedNotes = notes.trimmingCharacters(in: .whitespacesAndNewlines)

        do {
            if let entry {
                try await appModel.vault.updateEntry(id: entry.id) { updated in
                    updated.title = trimmedTitle
                    updated.username = trimmedUsername
                    updated.password = password
                    updated.url = trimmedUrl
                    updated.notes = trimmedNotes
                }
            } else {
                try await appModel.vault.addEntry(
                    title: trimmedTitle, username: trimmedUsername, password: password,
                    url: trimmedUrl, notes: trimmedNotes
                )
            }
            appModel.resetIdleTimer()
            appModel.screen = .vaultList
        } catch {
            // Entry CRUD only fails if the vault isn't unlocked, which
            // can't happen while this screen is showing — nothing
            // actionable for the user to do here beyond trying again.
        }
    }

    private func delete() async {
        guard let entry else { return }
        try? await appModel.vault.deleteEntry(id: entry.id)
        appModel.resetIdleTimer()
        appModel.screen = .vaultList
    }
}
