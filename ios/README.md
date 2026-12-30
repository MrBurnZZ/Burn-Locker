# Burn Locker (iOS)

A native Swift/SwiftUI port of Burn Locker, matching the feature set of the
browser extension, the webapp, and the Windows app: create/unlock a vault,
add/edit/delete/search entries, copy username/password to the clipboard,
a password generator, a System/Light/Dark theme setting, export/import
(cross-compatible with every other platform's export files), a duress
password, Delete Vault, and Terms of Service/Privacy Policy pages.

## Status

An earlier build was run on a real iPad (iPadOS 26.6.2) with Swift Playgrounds: every feature worked, the
crypto self-test passed, and export/import round-tripped with the extension and web app both ways. See
[`../ios-playgrounds/README.md`](../ios-playgrounds/README.md).

Not done yet: re-testing on the iPad after the latest changes (strength rating and legal pages), a build
in Xcode on a Mac, and iPhone-sized layout testing.

Known issue: leaving the app at the exact moment it is saving may lose that save.

## Setting up the Xcode project

There's no `.xcodeproj` in this folder. Hand-writing one well enough to
trust without Xcode itself to validate it seemed riskier than it's worth —
unlike a C# `.csproj` (plain, forgiving XML) or the hand-written
`Contents.json` files in `BurnLocker/Assets.xcassets/` (small, rigidly
documented JSON), `project.pbxproj` is a complex, Xcode-generated format
that's easy to get subtly wrong in ways that only show up as a broken
project when you open it. Instead:

1. **Create the project shell in Xcode:**
   File → New → Project → iOS → **App**.
   - Product Name: `BurnLocker`
   - Interface: **SwiftUI**
   - Language: **Swift**
   - Uncheck "Use Core Data" and "Include Tests" (you can add tests later —
     see "Verifying the crypto port" below)
   - Save it anywhere you like — **not necessarily inside this `ios/`
     folder**; wherever is convenient on your machine.

2. **Set the minimum deployment target to iOS 16.** Select the project in
   the navigator → the BurnLocker target → General → Minimum Deployments →
   **iOS 16.0**. This project uses `NavigationStack` (iOS 16+) and Swift
   concurrency throughout; nothing here needs iOS 17's newer APIs (the
   `.onChange` calls are deliberately written in the iOS-16-compatible
   single-parameter form — see the comment in `App/BurnLockerApp.swift`).

3. **Delete the two placeholder files Xcode generates** —
   `ContentView.swift` and the default `BurnLockerApp.swift` it created —
   you're replacing both (see step 4). Leave `Assets.xcassets` alone for
   now; you'll replace its contents in step 5.

4. **Drag in every file from this folder's `BurnLocker/App/`,
   `BurnLocker/Core/`, and `BurnLocker/Views/` subfolders** into the Xcode
   project navigator (drag the three folders themselves, so Xcode keeps
   them as groups — mirrors the `App/`/`Core/`/`Views/` split in this
   delivery). In the dialog that appears: check **"Copy items if needed"**
   and make sure **BurnLocker** is checked under "Add to targets."

5. **Replace the generated `Assets.xcassets`** with this folder's
   `BurnLocker/Assets.xcassets` (drag it in the same way, choosing "Replace"
   if Xcode asks, so the `AppIcon.appiconset` inside — the 1024×1024 mauve
   padlock/flames icon, see "The app icon" below — takes over automatically;
   Xcode's SwiftUI template already points the project at an asset catalog
   named `AppIcon`, so nothing else needs configuring for the icon to take
   effect).

6. **Nothing to do for the Terms/Privacy pages.** Their text is embedded in
   `Views/LegalDocuments.swift` (generated from `Legal/*.html` by
   `tools/gen_legal_swift.py`), so there's no resource folder to add to the
   project. The `Legal/` folder in this delivery is only the source the
   generator reads — you don't need to drag it into Xcode.

7. **Build and run** (⌘R), in the Simulator first. `import CommonCrypto`
   (used in `Core/Crypto.swift`) should resolve with no extra setup — Xcode
   provides its module map automatically for app targets. If it doesn't
   resolve, see "Troubleshooting" below.

## What's here

```
BurnLocker/
  App/
    BurnLockerApp.swift     @main entry point. Builds the one Vault
                             instance and wires scene-phase changes
                             (foreground/background) into AppModel.
    AppModel.swift           Navigation ("which screen is showing") +
                             session state (idle timeout, lock-on-
                             background) — the SwiftUI equivalent of the
                             Windows app's MainWindow.xaml.cs +
                             SessionController.cs combined into one
                             observable object.
    AppSettings.swift        Theme preference (System/Light/Dark),
                             persisted via UserDefaults — deliberately
                             separate from the vault file, so Delete
                             Vault/a duress wipe never resets it.

  Core/
    Crypto.swift             PBKDF2 (via CommonCrypto) + AES-GCM (via
                             CryptoKit) + the password generator. The
                             only file here that touches actual
                             cryptography. Read this one closely if
                             you're reviewing the security-critical part.
    CryptoSelfTest.swift      Known-answer test (the verified JS vector) you can
                             run with one tap: Settings -> Developer options ->
                             "Run crypto self-test". Checks key derivation,
                             ciphertext layout, decryption, wrong-key
                             rejection and the generator on the device itself.
    Models.swift              Entry/VaultData/DuressConfig/VaultBlob/
                             ExportFile/ImportResult — plain Codable
                             shapes matching the JS/C# wire format.
    VaultStorage.swift        The storage protocol Vault.swift is
                             written against (so a fake can stand in for
                             tests) — equivalent of IVaultStorage.cs.
    FileVaultStorage.swift    The real, on-disk storage: one JSON file
                             under Application Support, excluded from
                             iCloud backup, protected with
                             NSFileProtectionComplete. See its file
                             comment for why both of those matter on
                             this platform specifically.
    Vault.swift               "The vault" as a concept — create/unlock,
                             entry CRUD, export/import, duress password,
                             wipe, the PBKDF2 iteration-upgrade-on-unlock.
                             Direct port of vault.js / Vault.cs.

  Views/
    RootView.swift            Reads AppModel.screen and swaps in the
                             matching full-screen view — the SwiftUI
                             equivalent of MainWindow's Navigate()/
                             ShowXxx() methods. Also renders the toast
                             and the privacy cover (see AppModel's file
                             comment on `isObscured`).
    PasswordField.swift        Reusable Show/Hide password field, used
                             everywhere except EntryFormView (which
                             needs its own inline copy — see its
                             comment for why).
    CreateVaultView/UnlockView/VaultListView/EntryFormView/
    SettingsView/BurnConfirmView/DuressSetupView/DuressRemoveView/
    ExportView/ImportView     One screen each, named the same as their
                             Windows equivalents and doing the same job
                             — see each file's header comment for what's
                             platform-specific (clipboard instead of
                             autofill, .fileImporter and the share
                             sheet instead of Save/Open dialogs, lock-on-
                             background instead of a tray "stay
                             unlocked" cache).
    LegalDocumentView.swift    WKWebView showing the Terms/Privacy HTML
                             from LegalDocuments.swift (generated from
                             Legal/*.html) — no network request, no
                             bundle lookup.

  Assets.xcassets/            App icon (see below) — hand-written
                             Contents.json files, not Xcode-generated,
                             since there's no Xcode here to generate them.

  Legal/
    PrivacyPolicy.html,
    TermsOfService.html       Identical copies of the Windows app's files.
                             Source for tools/gen_legal_swift.py only;
                             not added to the Xcode project.
```

## What's deliberately different from the other three platforms

- **No "stay unlocked while backgrounded" session cache.** The Windows app
  caches a re-derived key so hiding the window to the tray and reopening it
  doesn't ask for the master password again; this app locks the instant it
  leaves the foreground instead (`AppModel.handleScenePhaseChange`). A
  phone gets backgrounded far more often and less predictably than a
  desktop window gets minimized — a call, Control Center, switching away to
  read a text with a 2FA code — and the expectation for an app like this is
  the same as a banking app: leaving it shows a locked screen, full stop.
  The 15-minute idle timeout the other platforms use while a session stays
  open is still here too, for the case where the app is left open and
  foregrounded but untouched.
- **A privacy cover while the app isn't frontmost.** Separately from the
  lock above, `RootView` shows a plain cover screen the instant the app
  becomes inactive (not just backgrounded) — this is what keeps a visible
  password out of the snapshot iOS takes for the app switcher, and out of a
  Control Center/notification-center swipe. No equivalent exists (or is
  needed) on desktop.
- **Copy-to-clipboard instead of autofill**. Filling other apps
  would need a separate iOS credential provider extension.
- **Export goes through iOS's share sheet ("Save to Files") and Import through
  the system document picker** (`.fileImporter`) instead of a native Save/Open dialog or a browser
  download — same underlying behavior (you choose where the file goes; it
  never touches any server), different platform picker.
- **Settings is one screen**, same choice the Windows app made for the same
  reason (room for it) — the extension splits this across several popup
  views to fit a small popup.

## The app icon

`Assets.xcassets/AppIcon.appiconset/icon-1024.png` — the same mauve
padlock-with-flames design as the other three platforms, generated by a
Python/Pillow script (same technique as `windows/make_icon.py`, scaled
2x to 1024×1024 and given a solid dark-plum background instead of the
Windows `.ico`'s transparency — **iOS app icons must be fully opaque**; the
OS applies its own rounded-corner mask on top, and a transparent source
would show as undefined/black on a real device instead of "no background").
Modern Xcode (14+) only needs this one 1024×1024 "universal" image — no
more generating a dozen individual sizes by hand, which is why
`AppIcon.appiconset/Contents.json` here only lists one entry.

To change the design, start from `../windows/make_icon.py`; the iOS icon is a 2x scale-up of it.

## Tools

`Core/Tools.swift` is the port of `core/tools.js` (generators and strength estimator);
`Views/ToolsView.swift` is the Tools screen and `Views/ToolsSupport.swift` holds the strength meter and
password options. The inline generator is in `Views/EntryFormView.swift`. `Core/ToolsSelfTest.swift`
(run from Settings → Developer options, together with the crypto self-test) checks the wordlists, the
strength estimates against `Core/ToolsVectors.swift` (generated from the real JavaScript) and the
generators.

## Verifying the crypto port

Once you can build this, the fastest real confidence check is turning the
test vector already written into `Core/Crypto.swift`'s header comment into
an actual XCTest:

```swift
import XCTest
import CryptoKit
@testable import BurnLocker

final class CryptoVectorTests: XCTestCase {
    func testKnownAnswerVector() throws {
        let salt = Data([0x00,0x01,0x02,0x03,0x04,0x05,0x06,0x07,0x08,0x09,0x0a,0x0b,0x0c,0x0d,0x0e,0x0f])
        let key = Crypto.deriveKey(password: "correct horse battery staple", salt: salt, iterations: 600_000)
        let expectedKeyB64 = "7xdxRO7JQgy8EJPSqLNEqSvFBtDU7JwCjdGfgyTYweY="
        XCTAssertEqual(key.withUnsafeBytes { Data($0) }.base64EncodedString(), expectedKeyB64)

        // Encrypting with a forced IV isn't something encryptJSON exposes
        // (by design — every real call generates a fresh random one), so
        // the ciphertext half of the vector is best checked by decrypting
        // the known ciphertext instead, with decryptJSON, and comparing
        // the plaintext:
        struct Vector: Codable { struct E: Codable { let id, title, username, password, url, notes: String; let updatedAt: Int }; let entries: [E] }
        let decoded: Vector = try Crypto.decryptJSON(
            key: key,
            ivBase64: "AAECAwQFBgcICQoL",
            ciphertextBase64: "deTt7wXGVemfC70Yx5/h2cejnxr8ZqVAV3JLQLVMxxiMVW39/UIpYy4WjvQtTySyxrylEyIJNIQ68W5r190NBeULkUm50doh7cMWj0//8pzf9cEAI+NMMwFYmsVmkZxDtdaNOLd3YGlQGGfi937//k53E4Jxtwo=",
            as: Vector.self
        )
        XCTAssertEqual(decoded.entries.first?.title, "Test")
    }
}
```

(Add this to a new "BurnLockerTests" target — File → New → Target → Unit
Testing Bundle — if you unchecked "Include Tests" in step 1 above.) If this
passes, the key derivation and decryption are confirmed byte-for-byte
compatible with the real JS implementation, which is the part that matters
most for "can this read a vault/export file made by any other platform."

## Troubleshooting

**`import CommonCrypto` doesn't resolve** ("No such module"): this
shouldn't happen in an app target (Xcode provides CommonCrypto's module map
automatically), but if it does, add a bridging header: File → New → File →
Header File, name it e.g. `BurnLocker-Bridging-Header.h`, with one line:
`#import <CommonCrypto/CommonCrypto.h>`. Then set it under the target's
Build Settings → Swift Compiler - General → Objective-C Bridging Header.

**A SwiftUI modifier or API doesn't exist / needs a newer iOS version**:
check the error's "available in iOS X.X" message against the project's
minimum deployment target (should be 16.0, per step 2 above) — if
something here needs iOS 17+, replace it with the iOS 16 equivalent rather than raising the target.

## Testing without a Mac: Swift Playgrounds on an iPad

`../ios-playgrounds/` holds the same app packaged for Swift Playgrounds on
an iPad (see its README). It's built from this folder's exact sources by
`tools/make_playgrounds_package.py`, so the two never drift. In that build
`Core/Crypto.swift` falls back automatically to a CryptoKit-based PBKDF2 if
CommonCrypto isn't available — the in-app self-test confirms either path
against the verified vector.
