// extension/popup.js
//
// UI logic for the extension popup. This file doesn't know anything about
// cryptography itself — it just calls into core/vault.js and reacts to the
// result. Keeping that boundary clean is why crypto.js was easy to test
// on its own earlier.

import { Vault, WrongPasswordError } from './core/vault.js';
import { exportKeyRaw } from './core/crypto.js';
import { mountToolsView, mountGeneratorPanel, attachStrengthMeter, resetAllTools } from './core/tools-ui.js';
import { restoreVaultFromCachedSession, SESSION_KEY_STORAGE } from './session-cache.js';
import { entryMatchesHostname, decideCaptureAction } from './site-match.js';

// A login captured by content-detect.js while the vault was LOCKED,
// waiting here for the popup to offer saving it once unlocked — see
// checkPendingCapture() below and background.js's comment on why the
// locked case can't just be saved automatically. Same memory-only
// lifetime as the cached session key.
const PENDING_CAPTURE_KEY = 'pendingCapture';

// Idle auto-lock: even while the cached session would otherwise keep the
// vault unlocked until Chrome closes, we also end it after this many
// minutes of no activity — the middle ground between "ask every time" and
// "unlocked until you quit the browser." The countdown is a chrome.alarms
// alarm (see background.js), reset on every meaningful action below.
const IDLE_TIMEOUT_MINUTES = 15;
const IDLE_LOCK_ALARM = 'idle-lock';

function resetIdleTimer() {
  try {
    chrome.alarms.create(IDLE_LOCK_ALARM, { delayInMinutes: IDLE_TIMEOUT_MINUTES });
  } catch (err) {
    // Never let the idle-timer bookkeeping break whatever action triggered
    // it (unlocking, copying, filling...). Worst case if this fails is the
    // vault just doesn't auto-lock on idle this session.
    console.error('Could not reset idle timer', err);
  }
}

// --- storage adapter: this is the only extension-specific glue the core needs ---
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

const vault = new Vault(storage);
let editingEntryId = null; // null = "add" mode, otherwise the id being edited
let currentHostname = null; // the site the active tab is on, used to surface relevant entries first

// --- theme (dark mode) ---
// Stored under its OWN key, separate from 'vaultBlob', on purpose: the
// burn/duress wipe is deliberately scoped to vault data only (see
// Vault.wipe() in core/vault.js), and forgetting your saved logins should
// never also reset how the app looks.
//
// Three-way preference — 'system' | 'light' | 'dark' — matching the Windows
// app's ThemePreference enum and SettingsView exactly: 'system' means "read
// whatever the OS/browser prefers right now and use that," checked once
// whenever the theme is applied (on load, or when this setting changes),
// not something that keeps following the OS live after that. The point of
// storing 'system' as an explicit value (rather than just "nothing saved
// yet") is that it's a real choice you can come back to — pick Light, then
// later decide you want to just match the OS again — not only a first-run
// default that gets permanently overwritten the first time you touch the
// setting.
const THEME_STORAGE_KEY = 'themePreference'; // 'system' | 'light' | 'dark'

function systemPrefersDark() {
  return window.matchMedia('(prefers-color-scheme: dark)').matches;
}

/** Resolves a stored preference ('system' | 'light' | 'dark') to the actual 'light' | 'dark' to render. */
function resolveTheme(preference) {
  if (preference === 'dark') return 'dark';
  if (preference === 'light') return 'light';
  return systemPrefersDark() ? 'dark' : 'light'; // 'system', or no preference saved yet
}

function applyTheme(preference) {
  document.documentElement.setAttribute('data-theme', resolveTheme(preference));
  const select = document.getElementById('theme-select');
  if (select) select.value = preference;
}

async function loadTheme() {
  const stored = (await chrome.storage.local.get(THEME_STORAGE_KEY))[THEME_STORAGE_KEY];
  applyTheme(stored || 'system'); // no explicit choice saved yet defaults to following the OS
}

document.getElementById('theme-select').addEventListener('change', async (e) => {
  const preference = e.target.value;
  applyTheme(preference);
  try {
    await chrome.storage.local.set({ [THEME_STORAGE_KEY]: preference });
  } catch (err) {
    console.error('Could not save theme preference', err);
  }
});

// --- view switching ---
const views = [
  'view-create',
  'view-unlock',
  'view-vault',
  'view-tools',
  'view-entry-form',
  'view-export',
  'view-import',
  'view-security',
  'view-burn-confirm',
  'view-duress-setup',
  'view-duress-remove',
  'view-pending-capture',
];
function showView(id) {
  for (const v of views) {
    document.getElementById(v).classList.toggle('active', v === id);
  }
}

function showToast(message) {
  const toast = document.getElementById('toast');
  toast.textContent = message;
  toast.classList.add('show');
  setTimeout(() => toast.classList.remove('show'), 1400);
}

/**
 * Reflects whether `input` is currently showing plaintext onto its toggle
 * button's visual state, title, and aria-label.
 */
function setToggleState(button, input) {
  const visible = input.type === 'text';
  button.classList.toggle('showing', visible);
  const label = visible ? 'Hide password' : 'Show password';
  button.title = label;
  button.setAttribute('aria-label', label);
}

/**
 * Clears a password field back to empty AND masked, and keeps its
 * show/hide toggle in sync with that. Used everywhere a form is reset
 * before being shown (so a wipe or a fresh open never leaves last time's
 * password sitting there) and right after a value has been used (so it
 * isn't left in the DOM, visible or not, any longer than necessary).
 */
function resetPasswordField(id) {
  const input = document.getElementById(id);
  if (!input) return;
  input.value = '';
  input.type = 'password';
  const btn = document.querySelector(`.toggle-visibility-btn[data-target="${id}"]`);
  if (btn) setToggleState(btn, input);
}

// Every password field's show/hide toggle works the same way — this wires
// all of them up in one place instead of repeating a click handler per
// field. Covers both entry-password's toggle (inside .password-row) and
// every master/export/import/duress password field (inside
// .password-field); both use the same data-target attribute.
document.querySelectorAll('.toggle-visibility-btn[data-target]').forEach((btn) => {
  const input = document.getElementById(btn.dataset.target);
  if (!input) return;
  setToggleState(btn, input);
  btn.addEventListener('click', () => {
    input.type = input.type === 'password' ? 'text' : 'password';
    setToggleState(btn, input);
  });
});

/**
 * Clears the "create your vault" form. Needed before showing that screen
 * after a wipe (burn button or duress password) — the popup's DOM stays
 * alive the whole time it's open, so without this, whatever was last
 * typed into these fields (e.g. when the vault was originally created)
 * would still be sitting there, visible, on the screen a wipe lands on.
 */
function resetCreateForm() {
  resetPasswordField('create-password');
  resetPasswordField('create-password-confirm');
  document.getElementById('create-error').textContent = '';
}

// --- startup: decide which screen to show first ---
async function init() {
  currentHostname = await getCurrentTabHostname();

  if (await tryRestoreSession()) {
    if (!(await checkPendingCapture())) {
      renderEntryList();
      showView('view-vault');
    }
    return;
  }

  if (await vault.exists()) {
    showView('view-unlock');
  } else {
    showView('view-create');
  }
}

/**
 * If content-detect.js captured a login while the vault was locked (see
 * background.js's checkLoginCapture), offer to save it now that we're
 * unlocked — the ONE place that offer is allowed to happen, since this is
 * the one screen in the whole extension a website can't spoof. Returns
 * true if it showed the prompt (caller should skip showing the normal
 * vault view), false if there was nothing pending.
 */
async function checkPendingCapture() {
  const pending = (await chrome.storage.session.get(PENDING_CAPTURE_KEY))[PENDING_CAPTURE_KEY];
  if (!pending) return false;

  const decision = decideCaptureAction(vault.getEntries(), pending);
  if (decision.action === 'none') {
    // Already saved by other means in the meantime (e.g. added by hand) — nothing to ask.
    await clearPendingCapture();
    return false;
  }

  const label = pending.username ? `${pending.hostname} (${pending.username})` : pending.hostname;
  document.getElementById('pending-capture-message').textContent =
    decision.action === 'update'
      ? `A new password for ${label} was captured while the vault was locked. Update the saved entry?`
      : `A login for ${label} was captured while the vault was locked. Save it?`;
  document.getElementById('btn-save-capture').textContent = decision.action === 'update' ? 'Update' : 'Save';
  showView('view-pending-capture');

  document.getElementById('btn-save-capture').onclick = async () => {
    try {
      if (decision.action === 'update') {
        await vault.updateEntry(decision.entryId, { password: pending.password });
      } else {
        await vault.addEntry({ title: pending.hostname, username: pending.username || '', password: pending.password, url: pending.hostname });
      }
    } catch (err) {
      console.error('Could not save captured login', err);
    }
    await clearPendingCapture();
    renderEntryList();
    showView('view-vault');
  };
  document.getElementById('btn-discard-capture').onclick = async () => {
    await clearPendingCapture();
    renderEntryList();
    showView('view-vault');
  };
  return true;
}

async function clearPendingCapture() {
  await chrome.storage.session.remove(PENDING_CAPTURE_KEY);
  try {
    await chrome.action.setBadgeText({ text: '' });
  } catch (err) {
    console.error('Could not clear badge', err);
  }
}

/**
 * If a previous unlock this browser session cached a key, try to use it
 * instead of asking for the master password again. Returns true only if
 * that cached key actually still unlocks the vault. The actual restore
 * logic is shared with background.js (see session-cache.js) — this just
 * adds the popup-specific bit (counting a successful restore as activity).
 */
async function tryRestoreSession() {
  const restored = await restoreVaultFromCachedSession(vault);
  if (restored) resetIdleTimer(); // reopening and successfully restoring counts as activity
  return restored;
}

/**
 * Called right after a successful create() or unlock() to remember this
 * session so later popup opens skip the master password prompt. This is
 * the ONE extra place the master password gets used per unlock — it's
 * derived a second time (with extractable: true) purely to produce raw
 * bytes to cache; the key actually used for ongoing vault operations
 * (from vault.create()/unlock()) stays non-extractable throughout.
 */
async function cacheSessionKey(masterPassword) {
  try {
    const extractableKey = await vault.deriveExtractableKey(masterPassword);
    const rawKeyB64 = await exportKeyRaw(extractableKey);
    await chrome.storage.session.set({ [SESSION_KEY_STORAGE]: rawKeyB64 });
    resetIdleTimer();
  } catch (err) {
    // Caching the session is a convenience on top of an already-successful
    // unlock — it must NEVER be able to block access to a vault the user
    // just correctly unlocked. Worst case on failure: you're simply asked
    // for the master password again next time, same as before this feature
    // existed.
    console.error('Could not cache this session — you will be asked for your master password next time too', err);
  }
}

/**
 * The site the popup was opened on top of — used to bubble the relevant
 * saved login to the top of the list. Reading the active tab's URL here is
 * allowed under the "activeTab" permission because the user just clicked
 * the toolbar icon to open this popup, which counts as invoking it.
 */
async function getCurrentTabHostname() {
  try {
    const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    if (!tab?.url) return null;
    return new URL(tab.url).hostname.replace(/^www\./, '');
  } catch {
    return null;
  }
}

// --- create vault ---
document.getElementById('form-create').addEventListener('submit', async (e) => {
  e.preventDefault();
  const pw = document.getElementById('create-password').value;
  const confirm = document.getElementById('create-password-confirm').value;
  const errorEl = document.getElementById('create-error');

  if (pw !== confirm) {
    errorEl.textContent = "Passwords don't match.";
    return;
  }
  if (pw.length < 8) {
    errorEl.textContent = 'Use at least 8 characters — longer is better.';
    return;
  }
  errorEl.textContent = '';
  await vault.create(pw);
  await cacheSessionKey(pw);
  renderEntryList();
  showView('view-vault');
});

// --- unlock vault ---
document.getElementById('form-unlock').addEventListener('submit', async (e) => {
  e.preventDefault();
  const pw = document.getElementById('unlock-password').value;
  const errorEl = document.getElementById('unlock-error');

  // Check the duress password BEFORE attempting a normal unlock. This has
  // to run first and separately — the duress password was never used to
  // encrypt the vault, so vault.unlock(pw) would just fail on it like any
  // other wrong password, and by design there's no error message or other
  // visible difference here: a match wipes the vault and quietly falls
  // through to "no vault exists yet," the same screen a brand new install
  // would show.
  try {
    if (await vault.isDuressPassword(pw)) {
      await vault.wipe();
      await clearSessionArtifacts();
      resetPasswordField('unlock-password');
      errorEl.textContent = '';
      resetCreateForm();
      showView('view-create');
      return;
    }
  } catch (err) {
    console.error('Duress-password check failed', err);
    // Fall through to a normal unlock attempt — never let a broken check
    // here be the reason a legitimate unlock doesn't happen.
  }

  try {
    await vault.unlock(pw);
    await cacheSessionKey(pw);
    errorEl.textContent = '';
    resetPasswordField('unlock-password');
    if (!(await checkPendingCapture())) {
      renderEntryList();
      showView('view-vault');
    }
  } catch (err) {
    if (err instanceof WrongPasswordError) {
      errorEl.textContent = 'Incorrect master password.';
    } else {
      errorEl.textContent = 'Something went wrong. Please try again.';
      console.error(err);
    }
  }
});

/**
 * Clears everything OUTSIDE the vault's own persisted blob that
 * represents "this browser session is unlocked" — the cached session key
 * and the idle-lock alarm. Shared by an explicit Lock, deleting the vault,
 * and a duress-password wipe, since all three need the same cleanup: the
 * vault itself (vault.lock() / vault.wipe()) only owns its own in-memory
 * state and its one storage entry, never these session-cache artifacts.
 */
async function clearSessionArtifacts() {
  resetAllTools(); // locking or wiping must not leave generated passwords in the page
  await chrome.storage.session.remove(SESSION_KEY_STORAGE);
  try {
    await chrome.alarms.clear(IDLE_LOCK_ALARM);
  } catch (err) {
    console.error('Could not clear idle timer', err);
  }
}

// --- lock ---
document.getElementById('btn-lock').addEventListener('click', async () => {
  vault.lock();
  await clearSessionArtifacts();
  showView('view-unlock');
});

// --- entry list rendering + search ---
function renderEntryList() {
  const listEl = document.getElementById('entry-list');
  const emptyEl = document.getElementById('empty-state');
  const query = document.getElementById('search-box').value.trim().toLowerCase();

  const entries = vault
    .getEntries()
    .filter((e) => !query || e.title.toLowerCase().includes(query) || e.username.toLowerCase().includes(query))
    .map((e) => ({ entry: e, matchesSite: entryMatchesHostname(e.url, currentHostname) }))
    .sort((a, b) => {
      if (a.matchesSite !== b.matchesSite) return a.matchesSite ? -1 : 1; // matches float to top
      return a.entry.title.localeCompare(b.entry.title);
    });

  listEl.innerHTML = '';
  emptyEl.style.display = entries.length ? 'none' : 'block';

  for (const { entry, matchesSite } of entries) {
    const li = document.createElement('li');
    li.className = 'entry-row';
    li.innerHTML = `
      <div class="entry-info">
        <span class="title"></span>
        <span class="site-badge">This site</span>
        <span class="username"></span>
      </div>
      <div class="entry-actions">
        <button data-action="fill" class="fill-btn" title="Fill into this page">Fill</button>
        <button data-action="copy-username" title="Copy username">User</button>
        <button data-action="copy-password" title="Copy password">Pass</button>
        <button data-action="edit" title="Edit">Edit</button>
      </div>
    `;
    li.querySelector('.title').textContent = entry.title;
    li.querySelector('.username').textContent = entry.username || '(no username)';
    li.querySelector('.site-badge').style.display = matchesSite ? 'inline-block' : 'none';

    li.querySelector('[data-action="fill"]').addEventListener('click', () => fillIntoActiveTab(entry));
    li.querySelector('[data-action="copy-username"]').addEventListener('click', () => copyToClipboard(entry.username, 'Username copied'));
    li.querySelector('[data-action="copy-password"]').addEventListener('click', () => copyToClipboard(entry.password, 'Password copied'));
    li.querySelector('[data-action="edit"]').addEventListener('click', () => openEntryForm(entry));

    listEl.appendChild(li);
  }
}

// --- autofill: runs a small function directly in the active tab's page ---
async function fillIntoActiveTab(entry) {
  try {
    const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    if (!tab?.id) throw new Error('No active tab');
    const [{ result }] = await chrome.scripting.executeScript({
      target: { tabId: tab.id },
      func: fillCredentialsInPage,
      args: [entry.username, entry.password],
    });
    resetIdleTimer();
    if (result === 'no-password-field') {
      showToast('No password field found on this page');
    } else {
      window.close(); // filled successfully — close the popup like a real autofill would
    }
  } catch (err) {
    console.error('Fill failed', err);
    showToast('Could not fill this page');
  }
}

/**
 * IMPORTANT: this function is sent by Chrome to run inside the actual web
 * page, not inside the extension. It cannot see any other variable in this
 * file — only the `username`/`password` arguments passed in — because
 * chrome.scripting.executeScript serializes it and runs it in an isolated
 * context on the page. That isolation is what keeps this page-filling code
 * from ever having access to the vault, the storage, or the master key —
 * it only ever sees the two plaintext values it was explicitly handed for
 * this one fill.
 */
function fillCredentialsInPage(username, password) {
  function setNativeValue(el, value) {
    // Frameworks like React track their own copy of an input's value and
    // ignore a plain `el.value = x` assignment. Calling the browser's
    // built-in setter directly (bypassing any framework override) and then
    // firing input/change events is what makes the page's own JS notice.
    const proto = Object.getPrototypeOf(el);
    const descriptor = Object.getOwnPropertyDescriptor(proto, 'value');
    descriptor.set.call(el, value);
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
  }

  const passwordField = document.querySelector('input[type="password"]');
  if (!passwordField) return 'no-password-field';

  setNativeValue(passwordField, password);

  // Look for a username/email field before the password field, preferring
  // one inside the same <form> if there is one.
  const scope = passwordField.closest('form') || document;
  const candidates = scope.querySelectorAll('input[type="text"], input[type="email"], input:not([type])');
  for (const candidate of candidates) {
    if (candidate.compareDocumentPosition(passwordField) & Node.DOCUMENT_POSITION_FOLLOWING) {
      if (username) setNativeValue(candidate, username);
      break;
    }
  }
  return 'filled';
}

document.getElementById('search-box').addEventListener('input', renderEntryList);

async function copyToClipboard(text, message) {
  try {
    await navigator.clipboard.writeText(text || '');
    showToast(message);
    resetIdleTimer();
  } catch (err) {
    console.error('Clipboard write failed', err);
    showToast('Could not copy — clipboard access blocked');
  }
}

// --- add / edit entry form ---
document.getElementById('btn-add').addEventListener('click', () => openEntryForm(null));

function openEntryForm(entry) {
  editingEntryId = entry ? entry.id : null;
  document.getElementById('entry-form-title').textContent = entry ? 'Edit login' : 'Add login';
  document.getElementById('entry-id').value = entry ? entry.id : '';
  document.getElementById('entry-title').value = entry ? entry.title : '';
  document.getElementById('entry-username').value = entry ? entry.username : '';
  document.getElementById('entry-password').value = entry ? entry.password : '';
  document.getElementById('entry-url').value = entry ? entry.url : '';
  document.getElementById('entry-notes').value = entry ? entry.notes : '';
  document.getElementById('entry-password').type = 'password';
  const toggleBtn = document.querySelector('.toggle-visibility-btn[data-target="entry-password"]');
  if (toggleBtn) setToggleState(toggleBtn, document.getElementById('entry-password'));
  document.getElementById('btn-delete-entry').style.display = entry ? 'inline-block' : 'none';
  generatorPanel.close();
  entryStrength.refresh();
  showView('view-entry-form');
}

document.getElementById('btn-cancel-entry').addEventListener('click', () => {
  renderEntryList();
  showView('view-vault');
});

// entry-password's own toggle button is wired up generically, alongside
// every other password field's, by the .toggle-visibility-btn[data-target]
// loop near the top of this file.

// --- Tools: strength meter under the password field + generator panel ---
// Both come from core/tools-ui.js. The Generate button opens a compact
// generator (length, character types, strength) under the field; "Use this
// password" copies the result into the field and shows it so you can see it.
const entryPasswordInput = document.getElementById('entry-password');
const entryStrength = attachStrengthMeter(entryPasswordInput, document.getElementById('entry-strength'));
const generatorPanel = mountGeneratorPanel(document.getElementById('gen-host'), {
  onUse(pw) {
    entryPasswordInput.value = pw;
    entryPasswordInput.type = 'text'; // show it so the user can see what was generated
    const toggleBtn = document.querySelector('.toggle-visibility-btn[data-target="entry-password"]');
    if (toggleBtn) setToggleState(toggleBtn, entryPasswordInput);
    entryStrength.refresh();
    resetIdleTimer();
  },
});
document.getElementById('btn-generate').addEventListener('click', () => {
  if (generatorPanel.isOpen()) generatorPanel.close();
  else generatorPanel.open();
  resetIdleTimer();
});

// --- Tools screen ---
const toolsHost = document.getElementById('tools-host');
const toolsView = mountToolsView(toolsHost, { copy: copyToClipboard });
['click', 'input', 'change'].forEach((evt) => toolsHost.addEventListener(evt, () => resetIdleTimer()));
document.getElementById('btn-open-tools').addEventListener('click', () => {
  resetAllTools();
  toolsView.show();
  showView('view-tools');
});
document.getElementById('btn-close-tools').addEventListener('click', () => {
  resetAllTools(); // don't leave generated passwords sitting in the page
  showView('view-vault');
});

document.getElementById('form-entry').addEventListener('submit', async (e) => {
  e.preventDefault();
  const payload = {
    title: document.getElementById('entry-title').value.trim(),
    username: document.getElementById('entry-username').value.trim(),
    password: document.getElementById('entry-password').value,
    url: document.getElementById('entry-url').value.trim(),
    notes: document.getElementById('entry-notes').value.trim(),
  };
  if (editingEntryId) {
    await vault.updateEntry(editingEntryId, payload);
  } else {
    await vault.addEntry(payload);
  }
  resetIdleTimer();
  renderEntryList();
  showView('view-vault');
});

document.getElementById('btn-delete-entry').addEventListener('click', async () => {
  if (!editingEntryId) return;
  await vault.deleteEntry(editingEntryId);
  resetIdleTimer();
  renderEntryList();
  showView('view-vault');
});

// --- export ---
document.getElementById('btn-open-export').addEventListener('click', () => {
  resetPasswordField('export-password');
  document.getElementById('export-error').textContent = '';
  showView('view-export');
});

document.getElementById('btn-cancel-export').addEventListener('click', () => showView('view-vault'));

document.getElementById('form-export').addEventListener('submit', async (e) => {
  e.preventDefault();
  const pw = document.getElementById('export-password').value;
  const errorEl = document.getElementById('export-error');
  try {
    const exported = await vault.exportEntries(pw);
    downloadJSON(`burn-locker-export-${todayStamp()}.json`, exported);
    resetIdleTimer();
    showToast('Export downloaded');
    showView('view-vault');
  } catch (err) {
    if (err instanceof WrongPasswordError) {
      errorEl.textContent = 'Incorrect master password.';
    } else {
      errorEl.textContent = 'Something went wrong. Please try again.';
      console.error(err);
    }
  }
});

// --- import ---
document.getElementById('btn-open-import').addEventListener('click', () => {
  document.getElementById('import-file').value = '';
  resetPasswordField('import-password');
  document.getElementById('import-error').textContent = '';
  showView('view-import');
});

document.getElementById('btn-cancel-import').addEventListener('click', () => {
  renderEntryList();
  showView('view-vault');
});

document.getElementById('form-import').addEventListener('submit', async (e) => {
  e.preventDefault();
  const fileInput = document.getElementById('import-file');
  const pw = document.getElementById('import-password').value;
  const errorEl = document.getElementById('import-error');
  const file = fileInput.files[0];

  if (!file) {
    errorEl.textContent = 'Choose an export file first.';
    return;
  }

  try {
    const exported = JSON.parse(await file.text());
    const result = await vault.importEntries(exported, pw);
    resetIdleTimer();
    renderEntryList();
    showToast(summarizeImport(result));
    showView('view-vault');
  } catch (err) {
    if (err instanceof WrongPasswordError) {
      errorEl.textContent = 'Incorrect password for that export file.';
    } else if (err instanceof SyntaxError) {
      errorEl.textContent = "That file doesn't look like a valid export.";
    } else {
      errorEl.textContent = err.message || 'Something went wrong. Please try again.';
      console.error(err);
    }
  }
});

// --- security hub ---
document.getElementById('btn-open-security').addEventListener('click', async () => {
  const hasDuress = await vault.hasDuressPassword();
  document.getElementById('duress-status').textContent = hasDuress
    ? 'A duress password is currently set.'
    : 'No duress password is set.';
  document.getElementById('btn-setup-duress').style.display = hasDuress ? 'none' : 'inline-block';
  document.getElementById('btn-remove-duress').style.display = hasDuress ? 'inline-block' : 'none';
  showView('view-security');
});

document.getElementById('btn-cancel-security').addEventListener('click', () => showView('view-vault'));

// --- delete vault ("burn") ---
document.getElementById('btn-open-burn').addEventListener('click', () => {
  resetPasswordField('burn-password');
  document.getElementById('burn-error').textContent = '';
  showView('view-burn-confirm');
});

document.getElementById('btn-cancel-burn').addEventListener('click', () => showView('view-security'));

document.getElementById('form-burn-confirm').addEventListener('submit', async (e) => {
  e.preventDefault();
  const pw = document.getElementById('burn-password').value;
  const errorEl = document.getElementById('burn-error');
  try {
    const correct = await vault.verifyMasterPassword(pw);
    if (!correct) {
      errorEl.textContent = 'Incorrect master password.';
      return;
    }
    await vault.wipe();
    await clearSessionArtifacts();
    resetPasswordField('burn-password');
    resetCreateForm();
    showView('view-create'); // same screen a brand new install shows
  } catch (err) {
    errorEl.textContent = 'Something went wrong. Please try again.';
    console.error(err);
  }
});

// --- set up duress password ---
document.getElementById('btn-setup-duress').addEventListener('click', () => {
  resetPasswordField('duress-setup-master');
  resetPasswordField('duress-setup-password');
  resetPasswordField('duress-setup-confirm');
  document.getElementById('duress-setup-error').textContent = '';
  showView('view-duress-setup');
});

document.getElementById('btn-cancel-duress-setup').addEventListener('click', () => showView('view-security'));

document.getElementById('form-duress-setup').addEventListener('submit', async (e) => {
  e.preventDefault();
  const masterPw = document.getElementById('duress-setup-master').value;
  const duressPw = document.getElementById('duress-setup-password').value;
  const confirmPw = document.getElementById('duress-setup-confirm').value;
  const errorEl = document.getElementById('duress-setup-error');

  if (duressPw !== confirmPw) {
    errorEl.textContent = "Duress passwords don't match.";
    return;
  }
  try {
    await vault.setDuressPassword(masterPw, duressPw);
    errorEl.textContent = '';
    showToast('Duress password set');
    showView('view-vault');
    renderEntryList();
  } catch (err) {
    if (err instanceof WrongPasswordError) {
      errorEl.textContent = 'Incorrect master password.';
    } else {
      errorEl.textContent = err.message || 'Something went wrong. Please try again.';
    }
  }
});

// --- remove duress password ---
document.getElementById('btn-remove-duress').addEventListener('click', () => {
  resetPasswordField('duress-remove-master');
  document.getElementById('duress-remove-error').textContent = '';
  showView('view-duress-remove');
});

document.getElementById('btn-cancel-duress-remove').addEventListener('click', () => showView('view-security'));

document.getElementById('form-duress-remove').addEventListener('submit', async (e) => {
  e.preventDefault();
  const pw = document.getElementById('duress-remove-master').value;
  const errorEl = document.getElementById('duress-remove-error');
  try {
    await vault.removeDuressPassword(pw);
    errorEl.textContent = '';
    showToast('Duress password removed');
    showView('view-vault');
    renderEntryList();
  } catch (err) {
    if (err instanceof WrongPasswordError) {
      errorEl.textContent = 'Incorrect master password.';
    } else {
      errorEl.textContent = 'Something went wrong. Please try again.';
      console.error(err);
    }
  }
});

function downloadJSON(filename, dataObj) {
  const blob = new Blob([JSON.stringify(dataObj, null, 2)], { type: 'application/json' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
  URL.revokeObjectURL(url);
}

function todayStamp() {
  return new Date().toISOString().slice(0, 10); // YYYY-MM-DD
}

/** Turns { added, updated, skipped } from importEntries() into one readable line. */
function summarizeImport({ added, updated, skipped }) {
  const parts = [];
  if (added) parts.push(`${added} added`);
  if (updated) parts.push(`${updated} updated`);
  if (skipped) parts.push(`${skipped} already up to date`);
  return parts.length ? parts.join(', ') : 'Nothing new to import';
}

loadTheme(); // independent of vault/session setup, so runs alongside init()
init();
