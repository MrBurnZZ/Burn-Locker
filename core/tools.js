// core/tools.js
//
// The "Tools" feature set: password generator, passphrase generator,
// username generator and password-strength estimator. Pure functions, no
// DOM, no storage — nothing here ever leaves the device, and nothing here
// is saved. The Windows (C#) and iOS (Swift) apps carry line-for-line ports
// of this file; windows/vectors/tools-vectors.json holds expected
// strength results that all three implementations are tested against.
//
// Randomness: every random choice goes through randomInt(), which uses the
// browser's CSPRNG and rejection sampling, so each option is exactly equally
// likely (a plain `random % n` would slightly favor low values).

import { EFF_WORDS, ADJECTIVES, NOUNS, COMMON_PASSWORDS } from './wordlists.js';

// ---------------------------------------------------------------- random

/** Uniform random integer in [0, n). */
export function randomInt(n) {
  if (!Number.isInteger(n) || n <= 0) throw new Error('randomInt needs a positive integer');
  const max = Math.floor(0x100000000 / n) * n;
  const buf = new Uint32Array(1);
  for (;;) {
    globalThis.crypto.getRandomValues(buf);
    if (buf[0] < max) return buf[0] % n;
  }
}

function pick(list) {
  return list[randomInt(list.length)];
}

function shuffleInPlace(arr) {
  for (let i = arr.length - 1; i > 0; i--) {
    const j = randomInt(i + 1);
    const t = arr[i];
    arr[i] = arr[j];
    arr[j] = t;
  }
  return arr;
}

// -------------------------------------------------------------- password

export const PASSWORD_MIN_LENGTH = 6;
export const PASSWORD_MAX_LENGTH = 64;
export const PASSWORD_MAX_SYMBOLS = 20; // top of the limit slider

const LOWER = 'abcdefghijklmnopqrstuvwxyz';
const UPPER = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ';
const DIGITS = '0123456789';
const SYMBOLS = '!@#$%^&*()-_=+[]{}';
const AMBIGUOUS = 'Il1O0'; // easy to misread when typed from a screen

/**
 * Random password. Every enabled character type is guaranteed to appear at
 * least once; the rest is drawn uniformly from all enabled types, then the
 * whole thing is shuffled. `avoidAmbiguous` drops I, l, 1, O and 0.
 * `maxSymbols` caps the special characters (always at least one while symbols
 * are on); it can't apply when symbols are the only type.
 */
export function generatePassword({
  length = 20,
  uppercase = true,
  lowercase = true,
  numbers = true,
  symbols = true,
  maxSymbols = 4,
  avoidAmbiguous = true,
} = {}) {
  const strip = (s) => (avoidAmbiguous ? [...s].filter((c) => !AMBIGUOUS.includes(c)).join('') : s);
  const sets = [];
  if (lowercase) sets.push(strip(LOWER));
  if (uppercase) sets.push(strip(UPPER));
  if (numbers) sets.push(strip(DIGITS));
  if (symbols) sets.push(SYMBOLS);
  if (sets.length === 0) throw new Error('At least one character type must be enabled');

  const len = Math.min(PASSWORD_MAX_LENGTH, Math.max(sets.length, Math.floor(length)));
  const all = sets.join('');
  const plain = sets.filter((s) => s !== SYMBOLS).join('');
  let symbolsLeft = plain ? Math.max(1, Math.floor(maxSymbols)) - 1 : Infinity;
  const out = sets.map((s) => s[randomInt(s.length)]);
  while (out.length < len) {
    const from = symbolsLeft > 0 ? all : plain;
    const c = from[randomInt(from.length)];
    if (SYMBOLS.includes(c)) symbolsLeft--;
    out.push(c);
  }
  return shuffleInPlace(out).join('');
}

// ------------------------------------------------------------ passphrase

export const PASSPHRASE_MIN_WORDS = 3;
export const PASSPHRASE_MAX_WORDS = 12;
export const RANDOM_SEPARATORS = '-_.,:;!?+=*#';
/** Separator values the UI offers. 'random' picks a different symbol for each gap. */
export const PASSPHRASE_SEPARATORS = ['-', '.', '_', ' ', '', 'random'];

/**
 * Random passphrase from the EFF large wordlist. Returns { text, bits } where
 * `bits` is the exact entropy of the choices made (capitalization is
 * deterministic, so it adds nothing).
 */
export function generatePassphrase({
  words = 5,
  capitalize = true,
  includeNumber = false,
  separator = '-',
} = {}) {
  const count = Math.min(PASSPHRASE_MAX_WORDS, Math.max(PASSPHRASE_MIN_WORDS, Math.floor(words)));
  const parts = [];
  for (let i = 0; i < count; i++) {
    let w = pick(EFF_WORDS);
    if (capitalize) w = w.charAt(0).toUpperCase() + w.slice(1);
    parts.push(w);
  }
  if (includeNumber) {
    const i = randomInt(count);
    parts[i] += String(randomInt(10));
  }
  let text = parts[0];
  for (let i = 1; i < count; i++) {
    const sep = separator === 'random' ? RANDOM_SEPARATORS[randomInt(RANDOM_SEPARATORS.length)] : separator;
    text += sep + parts[i];
  }
  let bits = count * Math.log2(EFF_WORDS.length);
  if (includeNumber) bits += Math.log2(count) + Math.log2(10);
  if (separator === 'random') bits += (count - 1) * Math.log2(RANDOM_SEPARATORS.length);
  return { text, bits };
}

// -------------------------------------------------------------- username

export const USERNAME_STYLES = ['words', 'random', 'alias'];
export const USERNAME_SEPARATORS = ['', '-', '_', '.'];
export const USERNAME_MIN_RANDOM_LENGTH = 6;
export const USERNAME_MAX_RANDOM_LENGTH = 24;
export const USERNAME_MAX_DIGITS = 6;

function capitalizeWord(w) {
  return w.charAt(0).toUpperCase() + w.slice(1);
}

function randomDigits(n) {
  let s = '';
  for (let i = 0; i < n; i++) s += String(randomInt(10));
  return s;
}

/**
 * Random username.
 *   style 'words'  : adjective + noun (+ digits)      e.g. QuietFalcon42
 *   style 'random' : letters and digits               e.g. k7x2mq9d
 *   style 'alias'  : noun + digits, the "tag" part of  you+TAG@example.com
 * `separator` goes between words ('' | '-' | '_' | '.'); `capitalize` makes
 * each word start with a capital (for 'random', only the first letter).
 */
export function generateUsername({
  style = 'words',
  separator = '',
  capitalize = false,
  digits = 2,
  length = 10,
} = {}) {
  const nDigits = Math.min(USERNAME_MAX_DIGITS, Math.max(0, Math.floor(digits)));
  if (style === 'random') {
    const len = Math.min(USERNAME_MAX_RANDOM_LENGTH, Math.max(USERNAME_MIN_RANDOM_LENGTH, Math.floor(length)));
    const alnum = 'abcdefghijklmnopqrstuvwxyz0123456789';
    let s = LOWER[randomInt(26)]; // start with a letter: many sites require it
    for (let i = 1; i < len; i++) s += alnum[randomInt(alnum.length)];
    return capitalize ? capitalizeWord(s) : s;
  }
  if (style === 'alias') {
    let noun = pick(NOUNS);
    if (capitalize) noun = capitalizeWord(noun);
    return nDigits > 0 ? noun + separator + randomDigits(nDigits) : noun;
  }
  let adj = pick(ADJECTIVES);
  let noun = pick(NOUNS);
  if (capitalize) {
    adj = capitalizeWord(adj);
    noun = capitalizeWord(noun);
  }
  return adj + separator + noun + (nDigits > 0 ? separator + randomDigits(nDigits) : '');
}

// -------------------------------------------------------------- strength

export const STRENGTH_LABELS = ['Very weak', 'Weak', 'Fair', 'Strong', 'Very strong'];

const WORD_SET = new Set(EFF_WORDS);
const WORD_BITS = Math.log2(EFF_WORDS.length);
const MAX_WORD_LEN = EFF_WORDS.reduce((m, w) => Math.max(m, w.length), 0);
const COMMON_SET = new Set(COMMON_PASSWORDS);
const COMMON_BITS = Math.log2(COMMON_PASSWORDS.length);
const TRAILING_BITS = Math.log2(43); // a trailing digit or symbol
const KEY_ROWS = ['qwertyuiop', 'asdfghjkl', 'zxcvbnm'];
const KEY_ROWS_BOTH = KEY_ROWS.concat(KEY_ROWS.map((r) => [...r].reverse().join('')));
const LEET = { '@': 'a', '0': 'o', '1': 'l', '3': 'e', '4': 'a', '5': 's', '7': 't', $: 's', '!': 'i' };

// All character tests work on UTF-16 code units and ASCII only, so the C# and
// Swift ports (which also use UTF-16 units) agree with this file exactly.
const isLowerCode = (c) => c >= 97 && c <= 122;
const isUpperCode = (c) => c >= 65 && c <= 90;
const isDigitCode = (c) => c >= 48 && c <= 57;
const isAlnumCode = (c) => isLowerCode(c) || isUpperCode(c) || isDigitCode(c);

function asciiLower(s) {
  let out = '';
  for (let i = 0; i < s.length; i++) {
    const c = s.charCodeAt(i);
    out += isUpperCode(c) ? String.fromCharCode(c + 32) : s.charAt(i);
  }
  return out;
}

function leetNormalize(s) {
  let out = '';
  for (let k = 0; k < s.length; k++) {
    const ch = s.charAt(k);
    out += Object.prototype.hasOwnProperty.call(LEET, ch) ? LEET[ch] : ch;
  }
  return out;
}

// Bits to guess `s` if it is a very common password, a simple l33t version of
// one, or one of those followed by trailing digits/symbols; Infinity if not.
function commonMatchBits(s) {
  if (COMMON_SET.has(s) || COMMON_SET.has(leetNormalize(s))) return COMMON_BITS;
  let end = s.length;
  while (end > 0 && !isLowerCode(s.charCodeAt(end - 1))) end--;
  if (end >= 3 && end < s.length) {
    const stem = s.slice(0, end);
    if (COMMON_SET.has(stem) || COMMON_SET.has(leetNormalize(stem))) {
      return COMMON_BITS + (s.length - end) * TRAILING_BITS;
    }
  }
  return Infinity;
}

/**
 * Estimates how hard a password is to guess. Returns
 *   { bits, score (0-4), label, tips: [string] }.
 * Method: count the characters it could be drawn from, then charge each
 * piece — a lone character costs log2(pool) bits, but runs (aaaa), sequences
 * (abc, 4321), keyboard walks (qwerty) and dictionary words are charged as
 * the small number of choices they really are. A password that is (or is a
 * trivial variation of) a very common one is capped at a few bits.
 * This is an estimate, not a guarantee; it never leaves the device.
 */
export function estimateStrength(password) {
  const pw = String(password ?? '');
  const n = pw.length;
  if (n === 0) return { bits: 0, score: 0, label: STRENGTH_LABELS[0], tips: ['Enter a password.'] };

  const codes = [];
  for (let i = 0; i < n; i++) codes.push(pw.charCodeAt(i));
  const lower = asciiLower(pw);

  let pool = 0;
  let hasLower = false, hasUpper = false, hasDigit = false, hasSymbol = false, hasOther = false;
  for (const c of codes) {
    if (isLowerCode(c)) hasLower = true;
    else if (isUpperCode(c)) hasUpper = true;
    else if (isDigitCode(c)) hasDigit = true;
    else if (c >= 32 && c <= 126) hasSymbol = true;
    else hasOther = true;
  }
  if (hasLower) pool += 26;
  if (hasUpper) pool += 26;
  if (hasDigit) pool += 10;
  if (hasSymbol) pool += 33;
  if (hasOther) pool += 64;
  const classCount = [hasLower, hasUpper, hasDigit, hasSymbol, hasOther].filter(Boolean).length;
  const poolBits = Math.log2(pool);

  let bits = 0;
  let flagRepeat = false, flagSeq = false, flagKeys = false, flagCommon = false;
  let dictWords = 0;
  let i = 0;
  while (i < n) {
    // 1. the same character repeated: aaaa
    let r = 1;
    while (i + r < n && codes[i + r] === codes[i]) r++;
    if (r >= 3) {
      bits += poolBits + Math.log2(r);
      flagRepeat = true;
      i += r;
      continue;
    }

    // 2. a sequence stepping by +1 or -1: abc, 4321
    if (i + 2 < n && isAlnumCode(codes[i])) {
      const lc = (k) => lower.charCodeAt(k);
      const d = lc(i + 1) - lc(i);
      if ((d === 1 || d === -1) && lc(i + 2) - lc(i + 1) === d && isAlnumCode(codes[i + 1]) && isAlnumCode(codes[i + 2])) {
        let k = 3;
        while (i + k < n && isAlnumCode(codes[i + k]) && lc(i + k) - lc(i + k - 1) === d) k++;
        bits += poolBits + 1 + Math.log2(k);
        flagSeq = true;
        i += k;
        continue;
      }
    }

    // 3. a walk along a keyboard row: qwerty, lkjh
    let bestKey = 0;
    for (const row of KEY_ROWS_BOTH) {
      const p = row.indexOf(lower.charAt(i));
      if (p < 0) continue;
      let k = 0;
      while (i + k < n && p + k < row.length && row.charAt(p + k) === lower.charAt(i + k)) k++;
      if (k > bestKey) bestKey = k;
    }
    if (bestKey >= 3) {
      bits += poolBits + 2 + Math.log2(bestKey);
      flagKeys = true;
      i += bestKey;
      continue;
    }

    // 4. a dictionary word (longest match, 4+ letters): costs one pick from the list
    let matched = 0;
    for (let len = Math.min(MAX_WORD_LEN, n - i); len >= 4; len--) {
      if (WORD_SET.has(lower.slice(i, i + len))) {
        matched = len;
        break;
      }
    }
    if (matched > 0) {
      let hasCap = false;
      for (let k = i; k < i + matched; k++) if (isUpperCode(codes[k])) hasCap = true;
      bits += WORD_BITS + (hasCap ? 1 : 0);
      dictWords++;
      i += matched;
      continue;
    }

    // 5. a year, 1900-2099: costs about 150 choices
    if (
      i + 3 < n &&
      isDigitCode(codes[i + 2]) && isDigitCode(codes[i + 3]) &&
      ((codes[i] === 49 && codes[i + 1] === 57) || (codes[i] === 50 && codes[i + 1] === 48))
    ) {
      bits += Math.log2(150);
      i += 4;
      continue;
    }

    // 6. an ordinary character
    bits += poolBits;
    i++;
  }

  // very common passwords (and password+digits, or simple l33t versions)
  const common = commonMatchBits(lower);
  if (common !== Infinity) {
    flagCommon = true;
    bits = Math.min(bits, common);
  }

  // under 12 characters never rates above Fair: l33t words look random to this estimate
  const score = bits < 28 ? 0 : bits < 36 ? 1 : bits < 60 || n < 12 ? 2 : bits < 80 ? 3 : 4;

  const tips = [];
  if (n < 12) tips.push('Use at least 12 characters.');
  if (flagCommon) tips.push('This is a very common password, or a small variation of one.');
  if (flagKeys) tips.push('Avoid keyboard patterns like qwerty.');
  if (flagSeq) tips.push('Avoid sequences like abc or 123.');
  if (flagRepeat) tips.push('Avoid repeated characters.');
  if (dictWords === 1) tips.push('Avoid relying on a single dictionary word.');
  if (classCount === 1 && n < 16) tips.push('Mix upper and lower case, numbers and symbols.');

  return { bits, score, label: STRENGTH_LABELS[score], tips };
}
