// extension/session-cache.js
//
// Shared between popup.js and background.js: both need to turn a cached
// "stay unlocked for this browser session" key (see popup.js's
// cacheSessionKey) back into a working, unlocked Vault, without asking for
// the master password again. Keeping this in exactly one place means a
// future change to how that cache works only ever has to happen once —
// this project already got bitten by two copies of similar logic quietly
// drifting apart (see the "master password no longer works" incident in
// ROADMAP.md) and that's not a mistake worth repeating.

import { importKeyRaw } from './core/crypto.js';

export const SESSION_KEY_STORAGE = 'sessionKey';

/**
 * Tries to unlock `vault` using whatever key is currently cached in
 * chrome.storage.session, WITHOUT asking for the master password. Returns
 * true if that succeeded (vault is now unlocked), false otherwise (no
 * cached key, or it didn't work — e.g. it's stale). Never throws; a
 * failure here should never be the reason something else breaks, since
 * "couldn't restore" just means "treat it as locked."
 */
export async function restoreVaultFromCachedSession(vault) {
  try {
    const cached = await chrome.storage.session.get(SESSION_KEY_STORAGE);
    const rawKeyB64 = cached[SESSION_KEY_STORAGE];
    if (!rawKeyB64) return false;
    const workingKey = await importKeyRaw(rawKeyB64); // non-extractable, same as a fresh unlock
    await vault.unlockWithKey(workingKey);
    return true;
  } catch (err) {
    console.error('Could not restore cached session', err);
    try {
      await chrome.storage.session.remove(SESSION_KEY_STORAGE); // don't keep retrying a cache that doesn't work
    } catch {
      /* ignore */
    }
    return false;
  }
}
