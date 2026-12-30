// App/AppSettings.swift
//
// Small, plain preferences — deliberately NOT part of the vault. Same
// reasoning as the extension's `themePreference` storage key and the
// Windows app's settings.json: kept in its own store (UserDefaults, not
// the vault's JSON file that FileVaultStorage owns) so Delete Vault or a
// duress wipe never resets how the app looks.

import Foundation
import SwiftUI

enum ThemePreference: String, CaseIterable, Identifiable, Hashable {
    /// No explicit choice saved yet — follow whatever iOS itself is set to.
    case system
    case light
    case dark

    var id: String { rawValue }

    var label: String {
        switch self {
        case .system: return "Match iOS"
        case .light: return "Light"
        case .dark: return "Dark"
        }
    }

    /// `nil` tells SwiftUI's `.preferredColorScheme` to defer to the
    /// system setting, rather than forcing one.
    var colorScheme: ColorScheme? {
        switch self {
        case .system: return nil
        case .light: return .light
        case .dark: return .dark
        }
    }
}

final class AppSettings: ObservableObject {
    private static let themeKey = "com.burnlocker.themePreference"
    private static let developerModeKey = "com.burnlocker.developerMode"

    @Published var theme: ThemePreference {
        didSet {
            UserDefaults.standard.set(theme.rawValue, forKey: Self.themeKey)
        }
    }

    /// Hidden "Developer options" switch (diagnostics: the crypto self-test,
    /// the vault-file protection readout, and the "last run" crash report).
    /// Off by default and not visible anywhere in the UI until it's unlocked
    /// by tapping the version label in Settings seven times. Like the theme,
    /// it lives in UserDefaults, not in the vault, so deleting the vault
    /// doesn't change it.
    @Published var developerMode: Bool {
        didSet {
            UserDefaults.standard.set(developerMode, forKey: Self.developerModeKey)
        }
    }

    init() {
        let stored = UserDefaults.standard.string(forKey: Self.themeKey)
        theme = stored.flatMap(ThemePreference.init(rawValue:)) ?? .system
        developerMode = UserDefaults.standard.bool(forKey: Self.developerModeKey)
    }
}
