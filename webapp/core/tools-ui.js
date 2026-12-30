// core/tools-ui.js
//
// The "Tools" screen (password / passphrase / username generators and the
// strength tester), the small generator panel on the add/edit form, and the
// strength meter under a password field. It builds its own DOM, so the
// extension and the webapp get exactly the same UI from one file; styling
// is in tools.css. All the actual logic lives in tools.js.
//
// Nothing here is persisted. Option choices live in plain variables for as
// long as the page is open, and resetAllTools() wipes every generated value
// and typed password from the DOM — call it whenever the vault locks.

import {
  generatePassword, generatePassphrase, generateUsername, estimateStrength,
  PASSWORD_MIN_LENGTH, PASSWORD_MAX_LENGTH, PASSWORD_MAX_SYMBOLS, PASSPHRASE_MIN_WORDS, PASSPHRASE_MAX_WORDS,
  USERNAME_MIN_RANDOM_LENGTH, USERNAME_MAX_RANDOM_LENGTH, USERNAME_MAX_DIGITS,
} from './tools.js';
import { EFF_WORDS } from './wordlists.js';

// ---------------------------------------------------------------- helpers

function h(tag, attrs = {}, ...children) {
  const el = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs)) {
    if (v === false || v == null) continue;
    if (k === 'class') el.className = v;
    else if (k.startsWith('on')) el.addEventListener(k.slice(2), v);
    else if (k === 'value') el.value = v;
    else if (k === 'checked') el.checked = !!v;
    else el.setAttribute(k, v === true ? '' : v);
  }
  for (const c of children.flat()) {
    if (c == null || c === false) continue;
    el.append(c.nodeType ? c : document.createTextNode(String(c)));
  }
  return el;
}

const resetters = [];
/** Wipes every generated value / typed password from the DOM. Call on lock. */
export function resetAllTools() {
  for (const fn of resetters) fn();
}

// ------------------------------------------------------------ strength meter

/**
 * A strength meter. Returns { el, update(password) }. With a blank password
 * the meter hides itself. `showTips` lists what to improve.
 */
export function createStrengthMeter({ showTips = true } = {}) {
  const fill = h('span', { class: 'strength-fill' });
  const text = h('div', { class: 'strength-text', 'aria-live': 'polite' });
  const tips = h('ul', { class: 'strength-tips' });
  const el = h('div', { class: 'strength', hidden: true },
    h('div', { class: 'strength-bar' }, fill), text, showTips ? tips : null);

  function update(password, bitsOverride) {
    if (!password) {
      el.hidden = true;
      fill.style.width = '0%';
      text.textContent = '';
      tips.textContent = '';
      return;
    }
    const r = estimateStrength(password);
    const bits = bitsOverride ?? r.bits;
    el.hidden = false;
    el.dataset.score = String(r.score);
    fill.style.width = `${(r.score + 1) * 20}%`;
    text.textContent = `${r.label} · about ${Math.round(bits)} bits`;
    tips.textContent = '';
    if (showTips && r.score < 4) for (const t of r.tips) tips.append(h('li', {}, t));
  }
  resetters.push(() => update(''));
  return { el, update };
}

/** Puts a live strength meter into `host`, driven by `input`'s value. */
export function attachStrengthMeter(input, host) {
  const meter = createStrengthMeter();
  host.append(meter.el);
  const refresh = () => meter.update(input.value);
  input.addEventListener('input', refresh);
  return { refresh };
}

// ----------------------------------------------------------- option widgets

function checkbox(label, get, set, onChange) {
  const box = h('input', { type: 'checkbox', checked: get() });
  box.addEventListener('change', () => { set(box.checked); onChange(box); });
  return h('label', { class: 'tools-check' }, box, h('span', {}, label));
}

function slider(label, min, max, get, set, onChange) {
  const val = h('span', { class: 'tools-slider-value' }, String(get()));
  const input = h('input', { type: 'range', min, max, value: get(), 'aria-label': label });
  input.addEventListener('input', () => { set(Number(input.value)); val.textContent = input.value; onChange(); });
  return { row: h('div', { class: 'tools-slider' }, h('span', { class: 'tools-slider-label' }, label), input, val), input, val };
}

function select(label, options, get, set, onChange) {
  const sel = h('select', { 'aria-label': label }, options.map(([value, text]) =>
    h('option', { value, selected: value === get() }, text)));
  sel.addEventListener('change', () => { set(sel.value); onChange(); });
  return h('label', { class: 'tools-select' }, h('span', {}, label), sel);
}

// ------------------------------------------------------- password options

// Shared by the Tools tab and the form's generator panel, so changing a
// setting in one carries over to the other.
const passwordOpts = { length: 20, lowercase: true, uppercase: true, numbers: true, symbols: true, maxSymbols: 4, avoidAmbiguous: true };

function passwordOptionControls(onChange) {
  const types = ['uppercase', 'lowercase', 'numbers', 'symbols'];
  const boxes = {};
  const guard = (key) => (box) => {
    // never allow every type to be off
    if (!types.some((t) => passwordOpts[t])) { passwordOpts[key] = true; box.checked = true; }
    syncMaxSymbols();
    onChange();
  };
  const mk = (label, key) => {
    const c = checkbox(label, () => passwordOpts[key], (v) => { passwordOpts[key] = v; }, guard(key));
    boxes[key] = c;
    return c;
  };
  const len = slider('Length', PASSWORD_MIN_LENGTH, PASSWORD_MAX_LENGTH, () => passwordOpts.length, (v) => { passwordOpts.length = v; }, onChange);
  const maxSymbols = slider('Max symbols', 1, PASSWORD_MAX_SYMBOLS, () => passwordOpts.maxSymbols, (v) => { passwordOpts.maxSymbols = v; }, onChange);
  // The limit means nothing with symbols off, or when they are the only type.
  function syncMaxSymbols() {
    maxSymbols.input.disabled = !passwordOpts.symbols || !types.some((t) => t !== 'symbols' && passwordOpts[t]);
  }
  syncMaxSymbols();
  const el = h('div', { class: 'tools-options' },
    len.row,
    h('div', { class: 'tools-checks' },
      mk('A–Z', 'uppercase'), mk('a–z', 'lowercase'), mk('0–9', 'numbers'), mk('!@#$', 'symbols')),
    maxSymbols.row,
    checkbox('Avoid look-alike characters (I l 1 O 0)', () => passwordOpts.avoidAmbiguous, (v) => { passwordOpts.avoidAmbiguous = v; }, onChange));
  return el;
}

// --------------------------------------------------- output row (text + copy)

// A read-only box that wraps long values (an <input> would cut a long
// passphrase off). Exposes .value like an input so callers can treat it as one.
function outputRow() {
  const el = h('div', { class: 'tools-output', tabindex: '0', 'aria-label': 'Generated value' });
  Object.defineProperty(el, 'value', {
    get() { return el.textContent; },
    set(v) { el.textContent = v; },
  });
  return el;
}

// ----------------------------------------------- generator panel (add/edit form)

/**
 * The compact generator that opens under the password field on the add/edit
 * form. `onUse(password)` receives the password when the user accepts it.
 */
export function mountGeneratorPanel(host, { onUse }) {
  const out = outputRow();
  const meter = createStrengthMeter({ showTips: false });
  function regenerate() {
    out.value = generatePassword(passwordOpts);
    meter.update(out.value);
  }
  const options = passwordOptionControls(regenerate);
  const panel = h('div', { class: 'gen-panel', hidden: true },
    out, meter.el, options,
    h('div', { class: 'tools-buttons' },
      h('button', { type: 'button', onclick: regenerate }, 'Regenerate'),
      h('button', { type: 'button', class: 'primary', onclick: () => { const v = out.value; close(); onUse(v); } }, 'Use this password'),
      h('button', { type: 'button', onclick: () => close() }, 'Cancel')));
  host.append(panel);

  function open() { panel.hidden = false; regenerate(); }
  function close() { panel.hidden = true; out.value = ''; meter.update(''); }
  resetters.push(close);
  return { open, close, isOpen: () => !panel.hidden };
}

// ---------------------------------------------------------------- Tools view

/**
 * Builds the four-tab Tools screen inside `host`. `copy(text, message)` must
 * put text on the clipboard and show a confirmation.
 */
export function mountToolsView(host, { copy }) {
  const tabs = [];
  const panels = [];
  const tablist = h('div', { class: 'tools-tabs', role: 'tablist' });
  const body = h('div', { class: 'tools-body' });
  host.append(tablist, body);

  function addTab(id, label, panel) {
    const tab = h('button', { type: 'button', class: 'tools-tab', role: 'tab', 'aria-selected': 'false' }, label);
    tab.addEventListener('click', () => select_(id));
    tabs.push([id, tab]);
    panels.push([id, panel]);
    panel.hidden = true;
    tablist.append(tab);
    body.append(panel);
  }
  function select_(id) {
    for (const [tid, tab] of tabs) tab.setAttribute('aria-selected', String(tid === id));
    for (const [pid, panel] of panels) panel.hidden = pid !== id;
    const refresh = refreshers[id];
    if (refresh) refresh();
  }
  const refreshers = {};

  // ---- Password
  {
    const out = outputRow();
    const meter = createStrengthMeter({ showTips: false });
    const regenerate = () => { out.value = generatePassword(passwordOpts); meter.update(out.value); };
    const panel = h('div', { class: 'tools-panel' }, out, meter.el,
      h('div', { class: 'tools-buttons' },
        h('button', { type: 'button', class: 'primary', onclick: regenerate }, 'Generate'),
        h('button', { type: 'button', onclick: () => out.value && copy(out.value, 'Password copied') }, 'Copy')),
      passwordOptionControls(regenerate));
    refreshers.password = () => { if (!out.value) regenerate(); };
    resetters.push(() => { out.value = ''; meter.update(''); });
    addTab('password', 'Password', panel);
  }

  // ---- Passphrase
  {
    const opts = { words: 5, capitalize: true, includeNumber: false, separator: '-' };
    const out = outputRow();
    const meter = createStrengthMeter({ showTips: false });
    let lastBits = 0;
    const regenerate = () => {
      const r = generatePassphrase(opts);
      out.value = r.text;
      lastBits = r.bits;
      meter.update(r.text, lastBits); // exact entropy of the generator, not the pattern estimate
    };
    const panel = h('div', { class: 'tools-panel' }, out, meter.el,
      h('div', { class: 'tools-buttons' },
        h('button', { type: 'button', class: 'primary', onclick: regenerate }, 'Generate'),
        h('button', { type: 'button', onclick: () => out.value && copy(out.value, 'Passphrase copied') }, 'Copy')),
      h('div', { class: 'tools-options' },
        slider('Words', PASSPHRASE_MIN_WORDS, PASSPHRASE_MAX_WORDS, () => opts.words, (v) => { opts.words = v; }, regenerate).row,
        select('Separator', [['-', 'Hyphen  -'], ['.', 'Period  .'], ['_', 'Underscore  _'], [' ', 'Space'], ['', 'None'], ['random', 'Random symbols']],
          () => opts.separator, (v) => { opts.separator = v; }, regenerate),
        h('div', { class: 'tools-checks' },
          checkbox('Capitalize words', () => opts.capitalize, (v) => { opts.capitalize = v; }, regenerate),
          checkbox('Add a number', () => opts.includeNumber, (v) => { opts.includeNumber = v; }, regenerate)),
        h('p', { class: 'hint' }, `Words come from the EFF large wordlist (${EFF_WORDS.length.toLocaleString('en-US')} words, about ${Math.log2(EFF_WORDS.length).toFixed(1)} bits each).`)));
    refreshers.passphrase = () => { if (!out.value) regenerate(); };
    resetters.push(() => { out.value = ''; meter.update(''); });
    addTab('passphrase', 'Passphrase', panel);
  }

  // ---- Username
  {
    const opts = { style: 'words', separator: '', capitalize: false, digits: 2, length: 10 };
    const out = outputRow();
    const hint = h('p', { class: 'hint' });
    const lengthSlider = slider('Length', USERNAME_MIN_RANDOM_LENGTH, USERNAME_MAX_RANDOM_LENGTH, () => opts.length, (v) => { opts.length = v; }, () => regenerate());
    const sepSelect = select('Separator', [['', 'None'], ['-', 'Hyphen  -'], ['_', 'Underscore  _'], ['.', 'Period  .']],
      () => opts.separator, (v) => { opts.separator = v; }, () => regenerate());
    const digitsSlider = slider('Digits', 0, USERNAME_MAX_DIGITS, () => opts.digits, (v) => { opts.digits = v; }, () => regenerate());
    function regenerate() {
      out.value = generateUsername(opts);
      lengthSlider.row.hidden = opts.style !== 'random';
      sepSelect.hidden = opts.style === 'random';
      digitsSlider.row.hidden = opts.style === 'random';
      hint.textContent = opts.style === 'alias'
        ? 'Add this tag to your own email address, e.g. you+' + out.value + '@example.com, to give each site its own alias.'
        : '';
      hint.hidden = !hint.textContent;
    }
    const panel = h('div', { class: 'tools-panel' }, out,
      h('div', { class: 'tools-buttons' },
        h('button', { type: 'button', class: 'primary', onclick: regenerate }, 'Generate'),
        h('button', { type: 'button', onclick: () => out.value && copy(out.value, 'Username copied') }, 'Copy')),
      hint,
      h('div', { class: 'tools-options' },
        select('Style', [['words', 'Two words'], ['random', 'Random letters and digits'], ['alias', 'Email alias tag']],
          () => opts.style, (v) => { opts.style = v; }, regenerate),
        lengthSlider.row, sepSelect, digitsSlider.row,
        checkbox('Capitalize', () => opts.capitalize, (v) => { opts.capitalize = v; }, regenerate)));
    refreshers.username = () => { if (!out.value) regenerate(); };
    resetters.push(() => { out.value = ''; });
    addTab('username', 'Username', panel);
  }

  // ---- Strength tester
  {
    const input = h('input', { type: 'password', class: 'tools-input', autocomplete: 'off', spellcheck: 'false', placeholder: 'Type or paste a password to test', 'aria-label': 'Password to test' });
    const toggle = h('button', { type: 'button', class: 'tools-eye', title: 'Show password', 'aria-label': 'Show password' }, '👁');
    toggle.addEventListener('click', () => {
      const show = input.type === 'password';
      input.type = show ? 'text' : 'password';
      const label = show ? 'Hide password' : 'Show password';
      toggle.title = label;
      toggle.setAttribute('aria-label', label);
    });
    const meter = createStrengthMeter({ showTips: true });
    input.addEventListener('input', () => meter.update(input.value));
    const panel = h('div', { class: 'tools-panel' },
      h('div', { class: 'tools-inputrow' }, input, toggle), meter.el,
      h('p', { class: 'hint' }, 'Checked on this device only. Nothing you type here is saved or sent anywhere. This is an estimate of how hard a password is to guess; it can\'t know if a password has leaked.'));
    resetters.push(() => { input.value = ''; input.type = 'password'; meter.update(''); });
    addTab('strength', 'Strength', panel);
  }

  select_('password');
  return { show: () => select_('password') };
}
