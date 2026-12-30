// Views/ToolsSupport.swift
//
// Shared pieces of the Tools feature: the generator-options state that the
// Tools screen and the add/edit form's inline generator both use, the strength
// meter, and the password-options controls. Mirrors core/tools-ui.js and the
// Windows StrengthMeter / PasswordOptionsPanel controls.
//
// Only generator *options* live here (length, which character types, ...). They
// hold no secrets and are never written to disk. Generated and typed passwords
// are @State in the views that show them, so they vanish when the view goes away
// (leaving the screen, locking, backgrounding).

import SwiftUI

/// Password-generator options shared between the Tools screen and the inline generator.
final class ToolsState: ObservableObject {
    static let shared = ToolsState()
    @Published var password = PasswordOptions()
}

/// A five-step strength bar, a "Label · about N bits" line and (optionally) tips.
/// Call it only with a non-empty password.
struct StrengthMeterView: View {
    let password: String
    var bitsOverride: Double? = nil
    var showTips: Bool = true

    private static let colors: [Color] = [
        Color(red: 0.84, green: 0.27, blue: 0.27),
        Color(red: 0.88, green: 0.54, blue: 0.18),
        Color(red: 0.79, green: 0.64, blue: 0.15),
        Color(red: 0.30, green: 0.62, blue: 0.36),
        Color(red: 0.18, green: 0.55, blue: 0.34),
    ]

    private var result: StrengthResult { Tools.estimateStrength(password) }

    var body: some View {
        let r = result
        let bits = bitsOverride ?? r.bits
        let score = max(0, min(4, r.score))
        VStack(alignment: .leading, spacing: 4) {
            GeometryReader { geo in
                ZStack(alignment: .leading) {
                    Capsule().fill(Color(.systemGray5))
                    Capsule()
                        .fill(StrengthMeterView.colors[score])
                        .frame(width: geo.size.width * CGFloat(score + 1) / 5.0)
                }
            }
            .frame(height: 6)

            Text("\(r.label) \u{00B7} about \(Int(bits.rounded())) bits")
                .font(.footnote)
                .foregroundStyle(.secondary)

            if showTips && score < 4 {
                ForEach(r.tips, id: \.self) { tip in
                    Text("\u{2022} " + tip)
                        .font(.footnote)
                        .foregroundStyle(.secondary)
                }
            }
        }
    }
}

/// Length slider + character-type toggles for the password generator.
struct PasswordOptionsView: View {
    @ObservedObject var state: ToolsState
    let onChange: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Length: \(state.password.length)")
                .font(.subheadline)
            Slider(
                value: Binding(
                    get: { Double(state.password.length) },
                    set: { newValue in
                        state.password.length = Int(newValue.rounded())
                        onChange()
                    }
                ),
                in: Double(Tools.passwordMinLength)...Double(Tools.passwordMaxLength),
                step: 1
            )
            typeToggle("Uppercase (A\u{2013}Z)", \.uppercase)
            typeToggle("Lowercase (a\u{2013}z)", \.lowercase)
            typeToggle("Numbers (0\u{2013}9)", \.numbers)
            typeToggle("Symbols (!@#$)", \.symbols)
            if limitApplies {
                Text("Max symbols: \(state.password.maxSymbols)")
                    .font(.subheadline)
                Slider(
                    value: Binding(
                        get: { Double(state.password.maxSymbols) },
                        set: { newValue in
                            state.password.maxSymbols = Int(newValue.rounded())
                            onChange()
                        }
                    ),
                    in: 1...Double(Tools.passwordMaxSymbols),
                    step: 1
                )
            }
            Toggle("Avoid look-alike characters (I l 1 O 0)", isOn: Binding(
                get: { state.password.avoidAmbiguous },
                set: { newValue in
                    state.password.avoidAmbiguous = newValue
                    onChange()
                }
            ))
        }
    }

    /// The limit means nothing with symbols off, or when they are the only type.
    private var limitApplies: Bool {
        let o = state.password
        return o.symbols && (o.uppercase || o.lowercase || o.numbers)
    }

    private func typeToggle(_ title: String, _ keyPath: WritableKeyPath<PasswordOptions, Bool>) -> some View {
        Toggle(title, isOn: Binding(
            get: { state.password[keyPath: keyPath] },
            set: { newValue in
                var updated = state.password
                updated[keyPath: keyPath] = newValue
                // Never allow every character type to be off.
                if updated.uppercase || updated.lowercase || updated.numbers || updated.symbols {
                    state.password = updated
                    onChange()
                }
            }
        ))
    }
}
