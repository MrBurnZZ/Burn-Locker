#!/usr/bin/env bash
# core/ is the source of truth for the shared JavaScript. The extension and
# webapp each ship their own copy (browsers can't import across folders), so
# run this after editing anything in core/.
set -euo pipefail
cd "$(dirname "$0")/.."
for dest in extension/core webapp/core; do
  mkdir -p "$dest"
  for f in crypto.js vault.js tools.js tools-ui.js wordlists.js tools.css; do
    cp "core/$f" "$dest/$f"
  done
done
echo "core/ copied to extension/core and webapp/core"
