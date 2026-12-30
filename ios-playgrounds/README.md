# Burn Locker on iPad — Swift Playgrounds version

This is the same app as `../ios/`, packaged as a Swift Playgrounds "app
project" (`BurnLocker.swiftpm`) so you can build and run it on an iPad with
no Mac. It's generated from the exact same Swift files by
`../ios/tools/make_playgrounds_package.py` — nothing is forked, so a fix in
one is a fix in both.

## Status

**An earlier build was tested on a real iPad (iPadOS 26.6.2) in Swift Playgrounds.** The latest changes
(strength rating and legal pages) have not been re-tested there. Everything below was confirmed working: create vault, unlock, add/edit/
delete entries, search, copy, generator, theme, duress password, delete
vault, Terms/Privacy pages, export and import, lock on leaving the app, and
the built-in crypto self-test (all six checks PASS — this build's
encryption matches the JavaScript version byte for byte; CommonCrypto
backend, about 0.1 s per key derivation).

Notes from getting it to build: Swift Playgrounds only says "Build failed"
without detail, so the failing piece was found by bisecting. The system
"save file" dialog (`.fileExporter`) was the one that failed, so Export uses
the iOS share sheet instead — pick **Save to Files**.

The cross-platform round trip (export from the extension/webapp and import
here, and back) was also run with real files, with no errors.

Still not done: a real Xcode build on a Mac, and iPhone-sized layout testing.

## Getting it onto the iPad

1. Install **Swift Playgrounds** from the App Store (free) if it isn't
   already on the iPad.
2. Get `BurnLocker.swiftpm` onto the iPad: download the zip from GitHub
   Releases, then tap it in the Files app to unzip. (AirDrop works too.) You
   should end up with a folder named `BurnLocker.swiftpm` — the name has
   to end in `.swiftpm`.
3. Open it in Swift Playgrounds: tapping the folder in Files may offer to
   open it there; if not, open Swift Playgrounds → Browse/Open → pick the
   folder from Files.
4. Tap **Run My App** (the play button). Playgrounds builds it and
   launches the app. The first build takes a bit.
5. If Playgrounds complains about the bundle identifier, change
   `com.burnlocker.app` in `Package.swift` (or the app settings pane) to
   something unique to you, like `com.yourname.burnlocker`.

No Apple Developer account is needed to run it this way. (Running inside
Playgrounds is not the same as installing it on the home screen — that
needs TestFlight/App Store Connect and the paid developer program, and
isn't needed for testing.)

## Unlocking Developer options (hidden on purpose)

The self-test, the vault-file protection readout, and the "last run report"
are hidden from normal use. To turn them on: Settings → tap the
"Burn Locker 1.0" line at the bottom **7 times**. A "Developer options"
section appears (and a toast says so). "Turn off developer options" there
hides everything again. The setting survives Delete Vault.

## What to do once it's running — in this order

1. **Create a throwaway vault** (any 8+ character password you don't care
   about) and add a couple of fake entries. Don't use real passwords yet.
2. **Settings → Developer options → Run crypto self-test.** All six lines
   should say PASS. This is the one test that matters most: it proves this
   build's encryption produces byte-for-byte what the browser extension's
   JavaScript produced. It also shows which PBKDF2 backend is active and
   how long key derivation took. If anything says FAIL, stop: that's a real bug, not a quirk.
3. **Cross-platform check (the real-world version of step 2):** export a
   file from the browser extension or webapp, import it here, then export
   from here and import it back there. Both directions should work.
4. **Security behavior checks** (these are the reason to test on a real
   device rather than a simulator):
   - Swipe up to the app switcher: the app should show a lock icon cover,
     not your entries.
   - Leave the app (go Home) and come back: it should be locked and ask
     for the master password.
   - Set a duress password, then enter it at the unlock screen: the vault
     should vanish with no message and show the "Create your vault" screen.
   - Delete Vault should ask for the master password and then wipe.
5. Once all that behaves, the remaining gap is a build through Xcode on a
   Mac (see `../ios/README.md`) before trusting it with real passwords.

## If it crashes

Playgrounds shows no crash log, so the app keeps its own. When it dies,
the **next** time you open it a "Last run report" sheet appears listing the
last steps it took (screen changes, "key derivation started", "writing
temp file"…) and, if it was a crash the app could see, the crash type and
top of the call stack. Tap **Copy** to keep it. It only
contains fixed step names and technical details, never passwords or vault
contents, and it's deleted as soon as it's shown.

Also in Settings → Developer options: the **vault file protection** line shows
what protection level iOS actually gave the vault file on disk ("complete"
is the strongest, and what the app asks for).

## Limitations of testing this way

- **No debugger, simulator, or unit-test runner** in Playgrounds — which is
  why the self-test is built into the app itself.
- **iPad multitasking can trigger the privacy cover.** The app covers its
  contents any time it stops being the active window (Split View,
  Stage Manager focus changes, Control Center). That's intentional, but on
  an iPad you may see it more often than on a phone.
- **Test data lives inside Playgrounds' sandbox.** Treat it as disposable;
  editing or re-importing the project can reset it.

## Regenerating

If the Swift sources in `../ios/BurnLocker/` change, rebuild this package
with:

```
cd ../ios && python3 tools/make_playgrounds_package.py
```
