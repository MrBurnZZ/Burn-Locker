# Burn Locker

A local, encrypted password vault. No server, no account, no sync: your vault lives only on the
device it was created on, encrypted with a key derived from your master password.

**Use the web app now:** <https://mrburnzz.github.io/Burn-Locker/> (on Android, open it in Chrome and
choose **Install app**).

**Download the Windows app:** get the `.exe` from [Releases](https://github.com/MrBurnZZ/Burn-Locker/releases).
It is a test version and isn't signed, so Windows will warn you: **More info > Run anyway**.

| Platform | Folder | Status |
|---|---|---|
| Browser extension (Chrome/Edge, Manifest V3) | [`extension/`](extension/) | Working |
| Web app, also the Android version | [`webapp/`](webapp/) | Working |
| Windows desktop app (WPF, .NET 8) | [`windows/`](windows/) | Working, unsigned |
| iPhone / iPad app (SwiftUI) | [`ios/`](ios/) and [`ios-playgrounds/`](ios-playgrounds/) | Run on an iPad with Swift Playgrounds; latest changes not re-tested, no Xcode build yet |

There is no recovery if you forget your master password. Keep an export as a backup.

## Features

Every version can add, edit, delete and search logins, copy a username or password, export and import,
set a duress password, delete the vault, switch between light, dark and system themes, and lock itself
after 15 minutes without use. The differences:

| | Windows | Web / Android | Extension | iPhone / iPad |
|---|---|---|---|---|
| Autofill | Other Windows apps, by hotkey | No | Websites | No |
| Offers to save new logins | No | No | Yes | No |
| Locks when you leave the app | No, stays in the tray | Yes on phones and tablets | No | Yes |
| Tray icon, start at sign-in | Yes | No | No | No |

### Tools

Everything is generated on the device and never saved or sent anywhere. Settings reset when the app closes.

- **Password generator:** length, character types, a limit on how many symbols are used, and a
  "no look-alike characters" switch. The Generate button on the add/edit screen opens it inline.
- **Passphrase generator:** 3-12 words from the EFF large wordlist, with separator, capitals and number options.
- **Username generator:** two words, random letters and digits, or an email-alias tag.
- **Strength meter:** on the Tools screen and under the password field when editing a login. It is an
  estimate based on length, character mix and common patterns, not a guarantee. Passwords under 12
  characters never rate above "Fair".

## How it works

- Key derivation: PBKDF2-HMAC-SHA256, 600,000 iterations. Older vaults (310,000) are upgraded at unlock.
- Encryption: AES-256-GCM, random 16-byte salt, random 12-byte IV per encryption.
- Duress password (optional): entering it at the unlock screen silently and permanently wipes the vault.
- Export/import: an encrypted `.json` file (format tag `burn-locker-export`, version 1) that every version
  reads and writes.

## Install

See [`docs/TESTING.md`](docs/TESTING.md) to install and check each version, and
[`docs/RELEASING.md`](docs/RELEASING.md) to publish a new one.

## Development

`core/` is the shared JavaScript for the vault, encryption and tools. The extension and web app each ship
their own copy of it.

- After editing anything in `core/`, run `scripts/sync-core.sh` to refresh both copies.
- JavaScript tests: `node --test` from this folder. Windows tests: `dotnet test` from `windows/`.
- The strength logic exists in `core/tools.js`, `windows/BurnLocker.Core/Tools.cs` and
  `ios/BurnLocker/Core/Tools.swift`, all checked against `windows/vectors/tools-vectors.json`. After
  changing it, run `node windows/vectors/generate-tools-vectors.mjs`, then
  `python3 tools/gen_swift_vectors.py`, then the Windows tests and the iOS self-test.
- Wordlists live in `tools/wordlists/`; `python3 tools/gen_wordlists.py` regenerates the JS, C# and Swift copies.
- The Privacy Policy and Terms exist in `extension/`, `webapp/`, `windows/BurnLocker/Legal/` and
  `ios/BurnLocker/Legal/`. After editing the iOS ones, run `ios/tools/gen_legal_swift.py` and
  `ios/tools/make_playgrounds_package.py` from `ios/`.

## Open items before a public release

- Sign the Windows build.
- Build and test the iOS app in Xcode and on an iPhone.
- Stop two copies of the Windows app running at once; each saves the whole vault, so one can overwrite the other.
- iOS: leaving the app at the exact moment it is saving may lose that save.
- Choose a license. Until then, all rights are reserved.

## Legal

[Privacy Policy](https://mrburnzz.github.io/Burn-Locker/privacy.html) and
[Terms of Service](https://mrburnzz.github.io/Burn-Locker/terms.html). Contact: MrBurnZZ@protonmail.com.

The passphrase wordlist is the [EFF Large Wordlist for Passphrases](https://www.eff.org/dice) by the
Electronic Frontier Foundation, used under [CC BY 3.0 US](https://creativecommons.org/licenses/by/3.0/us/).
Five of the original 7,776 words were left out.

All versions are currently **1.0.0**.
