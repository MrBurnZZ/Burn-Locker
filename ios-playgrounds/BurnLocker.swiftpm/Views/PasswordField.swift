// Views/PasswordField.swift
//
// A password entry field with a Show/Hide toggle, reused everywhere a
// vault-level password needs typing in — master password, duress
// password, export/import password. SwiftUI's SecureField (like WPF's
// PasswordBox) never lets you see what you typed, as a real security
// feature, so "show/hide" works by swapping to a plain TextField instead
// of trying to un-mask a SecureField — same technique, same reasoning, as
// the Windows port's PasswordField.xaml.
//
// The one password field this control is deliberately NOT used for is the
// saved-entry password in EntryFormView — that one also needs a Generate
// button wired to the same show/hidden state, so it keeps its own inline
// copy of this toggle rather than this control growing a `generate`
// parameter it would otherwise never use, matching the Windows port's
// EntryFormView, which keeps its own inline toggle for the same reason.

import SwiftUI

struct PasswordField: View {
    let label: String
    @Binding var text: String
    @State private var isVisible = false

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(label)
                .font(.subheadline)
                .foregroundStyle(.secondary)

            Group {
                if isVisible {
                    TextField(label, text: $text)
                } else {
                    SecureField(label, text: $text)
                }
            }
            .textFieldStyle(.roundedBorder)
            .textInputAutocapitalization(.never)
            .autocorrectionDisabled()

            Button(isVisible ? "Hide" : "Show") {
                isVisible.toggle()
            }
            .font(.footnote)
        }
    }
}
