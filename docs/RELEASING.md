# Publishing a new version

## Web app / Android

Bump `CACHE_NAME` in `webapp/sw.js` and push to `main`. `.github/workflows/pages.yml` publishes `webapp/`
to <https://mrburnzz.github.io/Burn-Locker/>. Installed copies update after being opened once or twice.
Renaming or deleting the repository takes that address down.

## Downloads for the other versions

1. Bump the version in `extension/manifest.json`, `windows/BurnLocker/BurnLocker.csproj`,
   and `displayVersion` in `ios/tools/make_playgrounds_package.py` (then rerun it).
   Bump `CACHE_NAME` in `webapp/sw.js` whenever webapp files change.
2. Windows (easiest): the workflow in `.github/workflows/windows-build.yml` builds the `.exe` on GitHub
   for you. Push to GitHub, open the **Actions** tab, open the latest "Windows build" run, and download
   the `BurnLocker-<version>-win-x64.exe` under **Artifacts** (a zip containing the .exe). If you push a
   tag like `v1.0.0`, it also attaches the .exe to a pre-release automatically.
   Or by hand on a Windows PC: `cd windows && dotnet publish BurnLocker -c Release -r win-x64 -p:SelfContained=true -p:PublishSingleFile=true`
   and rename the result to `BurnLocker-<version>-win-x64.exe`.
3. Everything else: `scripts/package-release.sh` writes the zips into `dist/`.
4. On GitHub: **Releases → Draft a new release**, tag `v<version>`, attach the files from `dist/`
   and the Windows .exe, mark it **pre-release** while testing.
5. This repository is public, so anyone can see its code and Releases. Never commit vault exports.
