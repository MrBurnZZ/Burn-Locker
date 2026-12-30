# Installing Burn Locker for testing

Always test with throwaway passwords first. Export files are encrypted, but treat them as sensitive.

## Browser extension (Chrome / Edge)
1. Download `burn-locker-extension-<version>.zip` from the latest GitHub Release and unzip it, or download
   this repository and use its `extension` folder.
2. Open `chrome://extensions`, turn on **Developer mode**.
3. Click **Load unpacked** and choose that folder.

## Web app / Android
1. Open <https://mrburnzz.github.io/Burn-Locker/> in Chrome. (To host your own copy, put the `webapp/`
   folder on any HTTPS host.)
2. Choose **Install app** / **Add to Home screen**.

## Windows
1. Download `BurnLocker-<version>-win-x64.exe` from the Release (or build it; see `windows/README.md`).
2. Windows SmartScreen will warn that the app is unsigned: **More info → Run anyway**.

## iPhone / iPad
- Needs TestFlight (Apple Developer Program, $99/yr) for outside testers.
- For your own device without a Mac: unzip `burn-locker-ipad-playgrounds-<version>.zip`, open
  `BurnLocker.swiftpm` in Swift Playgrounds (iPad), tap Run.

## Tools (all platforms)
Open **Tools** from the main screen (Windows: toolbar button; iOS: the menu at the top left).

- Password: change length and character types; every option change makes a new password; Copy works.
  Turning off the last character type is not allowed.
- Max symbols: set it to 1 and Generate a few times; each password should have exactly one symbol.
- Passphrase: change word count, separator, capitals, number.
- Username: try all three styles.
- Strength: type `password`, `Tr0ub4dor&3`, a 20-character random password; the bar and tips should change.
- Add a login: the strength bar shows under the password field; Generate opens the inline generator and
  "Use this password" fills the field.
- Android / iPhone / iPad: switch to another app and back; the vault should be locked. Choosing a file to import should not lock it.
- Lock, then unlock: the Tools screen should come back empty.
- iOS: Settings → tap the version 7 times → Developer options → run the self-test; the Tools lines
  (wordlists, strength estimates, generators) should all say PASS.
- JavaScript: `node --test` from the main folder should pass.
- Windows: `dotnet test` from `windows/` should pass, including the strength-vector test.

## Cross-platform check
Export from any platform and import on another; entries should merge with no errors.
