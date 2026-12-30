#!/usr/bin/env bash
# Builds the zip files you attach to a GitHub Release (the Windows .exe and the
# iOS build are made separately — see docs/RELEASING.md).
# Usage: scripts/package-release.sh      -> writes ./dist/
set -euo pipefail
cd "$(dirname "$0")/.."
VERSION="$(python3 -c 'import json;print(json.load(open("extension/manifest.json"))["version"])')"
mkdir -p dist
rm -f "dist/burn-locker-extension-$VERSION.zip" "dist/burn-locker-webapp-$VERSION.zip"
(cd extension && zip -qr "../dist/burn-locker-extension-$VERSION.zip" . -x '*.DS_Store')
(cd webapp    && zip -qr "../dist/burn-locker-webapp-$VERSION.zip"    . -x '*.DS_Store')
(cd ios-playgrounds && zip -qr "../dist/burn-locker-ipad-playgrounds-$VERSION.zip" BurnLocker.swiftpm -x '*.DS_Store')
ls -l dist
