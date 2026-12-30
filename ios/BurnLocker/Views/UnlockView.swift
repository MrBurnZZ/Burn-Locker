// Views/UnlockView.swift
//
// Direct equivalent of popup.js's "form-unlock" handler / the Windows
// port's UnlockView, including the duress-password check that has to run
// BEFORE a normal unlock attempt — see the comment on that block below,
// carried over from the same reasoning in popup.js and UnlockView.xaml.cs,
// since it's a security-relevant ordering decision, not just a style
// choice.

import SwiftUI

struct UnlockView: View {
    @EnvironmentObject private var appModel: AppModel

    @State private var password = ""
    @State private var errorMessage: String?
    @State private var isWorking = false

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Unlock Burn Locker")
                    .font(.largeTitle.bold())

                PasswordField(label: "Master password", text: $password)

                if let errorMessage {
                    Text(errorMessage).foregroundStyle(.red).font(.footnote)
                }

                Button {
                    Task { await unlock() }
                } label: {
                    HStack {
                        Spacer()
                        if isWorking {
                            ProgressView()
                        } else {
                            Text("Unlock")
                        }
                        Spacer()
                    }
                }
                .buttonStyle(.borderedProminent)
                .disabled(isWorking)
            }
            .padding()
        }
    }

    private func unlock() async {
        errorMessage = nil
        isWorking = true
        defer { isWorking = false }

        // Check the duress password BEFORE attempting a normal unlock —
        // see Vault.isDuressPassword's doc comment for why this has to run
        // as its own separate check, first, rather than being something a
        // failed normal unlock falls back to. By design there is no
        // visible difference here: a match wipes the vault and quietly
        // falls through to "no vault exists yet," the exact same screen a
        // brand new install shows.
        if let isDuress = try? await appModel.vault.isDuressPassword(password), isDuress {
            try? await appModel.vault.wipe()
            password = ""
            await appModel.start()
            return
        }

        do {
            try await appModel.vault.unlock(masterPassword: password)
            password = ""
            appModel.resetIdleTimer()
            appModel.screen = .vaultList
        } catch VaultError.wrongPassword {
            errorMessage = "Incorrect master password."
        } catch {
            errorMessage = "Something went wrong. Please try again."
        }
    }
}
