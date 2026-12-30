// extension/site-match.js
//
// Small, pure, browser-API-free logic shared between popup.js (bubbling
// "this site" entries to the top of the list) and background.js (deciding
// whether a just-submitted login already matches something saved, before
// ever prompting to save it). Being pure and dependency-free means it can
// be unit tested directly — see tests/test-site-match.mjs — the same way
// core/crypto.js and core/vault.js are, without needing a browser.

/** Does a saved entry's website look like it belongs to the given hostname? */
export function entryMatchesHostname(entryUrl, hostname) {
  if (!entryUrl || !hostname) return false;
  let entryHost = entryUrl.trim().toLowerCase();
  try {
    entryHost = new URL(entryHost.includes('://') ? entryHost : `https://${entryHost}`).hostname;
  } catch {
    // not a parseable URL — fall back to treating it as a raw hostname string
  }
  entryHost = entryHost.replace(/^www\./, '');
  if (!entryHost) return false;
  return entryHost === hostname || hostname.endsWith(`.${entryHost}`) || entryHost.endsWith(`.${hostname}`);
}

/**
 * Given the vault's current entries and a login just captured from a
 * submitted form, decides what (if anything) should happen:
 *   - 'none'   — an entry for this site+username already has this exact
 *                password; nothing to prompt about.
 *   - 'update' — an entry for this site+username exists but with a
 *                DIFFERENT password (it changed) — offer to update it in
 *                place, carrying its id and title so the caller can show
 *                "update the saved X?" rather than creating a duplicate.
 *   - 'new'    — no matching entry — offer to save a new one.
 * Matching is by hostname (via entryMatchesHostname) + exact username, the
 * same heuristic the "this site" badge already uses — not a guarantee,
 * just a reasonable approximation.
 */
export function decideCaptureAction(entries, { hostname, username, password }) {
  const match = (entries || []).find((e) => entryMatchesHostname(e.url, hostname) && e.username === (username || ''));
  if (!match) return { action: 'new' };
  if (match.password === password) return { action: 'none' };
  return { action: 'update', entryId: match.id, existingTitle: match.title };
}
