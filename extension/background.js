// extension/background.js
//
// Two independent jobs live here, both because they need to work whether
// or not the popup happens to be open right now:
//
//   1. Idle auto-lock: end the cached "stay unlocked" session after 15
//      minutes of no activity (popup.js creates/resets the alarm; this
//      just reacts when it fires).
//   2. Login capture: when content-detect.js notices you've submitted an
//      ordinary login form, this decides whether it's worth prompting you
//      to save it — comparing against what's already in the vault, if
//      it's currently unlocked — and does the actual save when you say
//      yes. It never shows any UI itself: that's the banner
//      content-detect.js injects into the page (when the vault is
//      already unlocked), or Burn Locker's own popup (when it's locked —
//      see PENDING_CAPTURE_KEY below). This file only ever handles data.
//      Deliberately never asks for the master password anywhere but the
//      popup: that's the one UI on this whole extension whose origin the
//      browser guarantees a website can't spoof, so that's the only place
//      that's allowed to prompt for it.
//
// MV3 service workers are ephemeral — Chrome can unload this file between
// messages and re-run it fresh for the next one. So nothing here relies on
// in-memory state surviving between messages; every handler below
// re-derives whatever it needs (the unlocked vault, in particular) from
// scratch each time it runs.

import { Vault } from './core/vault.js';
import { restoreVaultFromCachedSession, SESSION_KEY_STORAGE } from './session-cache.js';
import { decideCaptureAction } from './site-match.js';

const IDLE_LOCK_ALARM = 'idle-lock';
// Plaintext hostnames the user opted out of ever being prompted for — not
// sensitive on their own (just a list of sites), so it lives outside the
// encrypted vault blob in ordinary chrome.storage.local, same reasoning as
// the theme preference.
const NEVER_SAVE_HOSTS_KEY = 'neverSaveHosts';
// A login captured while the vault was LOCKED, waiting for the popup to
// offer saving it once you next unlock. Lives in chrome.storage.session —
// memory-only, never written to disk, cleared the moment the browser
// fully closes — same lifetime as the cached session key itself.
const PENDING_CAPTURE_KEY = 'pendingCapture';

const storage = {
  async get(key) {
    const result = await chrome.storage.local.get(key);
    return result[key];
  },
  async set(key, value) {
    await chrome.storage.local.set({ [key]: value });
  },
  async remove(key) {
    await chrome.storage.local.remove(key);
  },
};

chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm.name === IDLE_LOCK_ALARM) {
    chrome.storage.session.remove(SESSION_KEY_STORAGE);
  }
});

// Registered synchronously at module load, as MV3 requires for a service
// worker to reliably receive events after being woken up.
chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
  handleMessage(message).then(sendResponse);
  return true; // keep the message channel open for the async response above
});

async function handleMessage(message) {
  switch (message?.type) {
    case 'CHECK_LOGIN_CAPTURE':
      return checkLoginCapture(message.payload);
    case 'SAVE_LOGIN_CAPTURE':
      return saveLoginCapture(message.payload, message.entryId);
    case 'NEVER_SAVE_HOST':
      return neverSaveHost(message.hostname);
    default:
      return undefined;
  }
}

async function isNeverSaveHost(hostname) {
  const list = (await chrome.storage.local.get(NEVER_SAVE_HOSTS_KEY))[NEVER_SAVE_HOSTS_KEY] || [];
  return list.includes(hostname);
}

async function setBadge(count) {
  try {
    await chrome.action.setBadgeText({ text: count > 0 ? String(count) : '' });
    await chrome.action.setBadgeBackgroundColor({ color: '#8b5a82' });
  } catch (err) {
    console.error('Could not update badge', err);
  }
}

/**
 * A form was just submitted somewhere with a password in it. Decide
 * whether Burn Locker should offer to save/update it, WITHOUT ever
 * showing anything itself — just answers the content script's question.
 */
async function checkLoginCapture(payload) {
  const { hostname, password } = payload || {};
  if (!hostname || !password) return { show: false };
  if (await isNeverSaveHost(hostname)) return { show: false };

  const vault = new Vault(storage);
  const unlocked = await restoreVaultFromCachedSession(vault);

  if (!unlocked) {
    // Can't compare against what's already saved without the key, so this
    // defers the decision to the popup instead of guessing (e.g. showing
    // "save?" every single day for a site that's already saved, just
    // because the vault happens to be locked right now).
    await chrome.storage.session.set({ [PENDING_CAPTURE_KEY]: { ...payload, capturedAt: Date.now() } });
    await setBadge(1);
    return { show: true, mode: 'locked' };
  }

  const decision = decideCaptureAction(vault.getEntries(), payload);
  vault.lock();

  if (decision.action === 'none') return { show: false };
  if (decision.action === 'new') return { show: true, mode: 'new' };
  return { show: true, mode: 'update', entryId: decision.entryId, existingTitle: decision.existingTitle };
}

/** The user clicked Save/Update on the in-page banner (vault was unlocked at CHECK time). */
async function saveLoginCapture(payload, entryId) {
  const { hostname, username, password } = payload || {};
  if (!hostname || !password) return { ok: false };

  const vault = new Vault(storage);
  const unlocked = await restoreVaultFromCachedSession(vault);
  if (!unlocked) return { ok: false }; // session expired between the prompt appearing and clicking Save

  try {
    if (entryId) {
      await vault.updateEntry(entryId, { password });
    } else {
      await vault.addEntry({ title: hostname, username: username || '', password, url: hostname });
    }
    return { ok: true };
  } catch (err) {
    console.error('Could not save captured login', err);
    return { ok: false };
  } finally {
    vault.lock();
  }
}

async function neverSaveHost(hostname) {
  if (!hostname) return { ok: false };
  const list = (await chrome.storage.local.get(NEVER_SAVE_HOSTS_KEY))[NEVER_SAVE_HOSTS_KEY] || [];
  if (!list.includes(hostname)) {
    list.push(hostname);
    await chrome.storage.local.set({ [NEVER_SAVE_HOSTS_KEY]: list });
  }
  // A pending capture for this same host is no longer relevant.
  const pending = (await chrome.storage.session.get(PENDING_CAPTURE_KEY))[PENDING_CAPTURE_KEY];
  if (pending && pending.hostname === hostname) {
    await chrome.storage.session.remove(PENDING_CAPTURE_KEY);
    await setBadge(0);
  }
  return { ok: true };
}
