// Run with:  node --test tests/js/
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { webcrypto } from 'node:crypto';
if (!globalThis.crypto) globalThis.crypto = webcrypto;
const T = await import('../../core/tools.js');
const W = await import('../../core/wordlists.js');

test('password: honors length and guarantees each enabled type', () => {
  for (let i = 0; i < 2000; i++) {
    const p = T.generatePassword({ length: 6 });
    assert.equal(p.length, 6);
    assert.match(p, /[a-z]/); assert.match(p, /[A-Z]/); assert.match(p, /[0-9]/); assert.match(p, /[^A-Za-z0-9]/);
  }
});
test('password: only enabled types appear, ambiguous characters avoided', () => {
  for (let i = 0; i < 500; i++) {
    const p = T.generatePassword({ length: 40, symbols: false, uppercase: false });
    assert.match(p, /^[a-z0-9]+$/);
    assert.doesNotMatch(p, /[l10]/);
  }
  const wild = Array.from({ length: 300 }, () => T.generatePassword({ length: 64, avoidAmbiguous: false, symbols: false })).join('');
  assert.match(wild, /[Il1O0]/);
});
test('password: never more symbols than the limit, always at least one', () => {
  const count = (p) => p.replace(/[A-Za-z0-9]/g, '').length;
  for (const maxSymbols of [1, 3, 10]) {
    const counts = Array.from({ length: 500 }, () => count(T.generatePassword({ length: 64, maxSymbols })));
    assert.equal(Math.max(...counts), maxSymbols);
    assert.ok(Math.min(...counts) >= 1);
  }
  assert.equal(count(T.generatePassword({ length: 20, maxSymbols: 0 })), 1);
  assert.equal(count(T.generatePassword({ length: 20, symbols: false })), 0);
  const only = T.generatePassword({ length: 20, maxSymbols: 2, uppercase: false, lowercase: false, numbers: false });
  assert.equal(count(only), 20);
});
test('password: needs at least one type; clamps length', () => {
  assert.throws(() => T.generatePassword({ lowercase: false, uppercase: false, numbers: false, symbols: false }));
  assert.equal(T.generatePassword({ length: 500 }).length, T.PASSWORD_MAX_LENGTH);
  assert.equal(T.generatePassword({ length: 1 }).length, 4);
});
test('randomInt is in range and roughly uniform', () => {
  const c = new Array(7).fill(0);
  for (let i = 0; i < 70000; i++) c[T.randomInt(7)]++;
  for (const n of c) assert.ok(n > 9300 && n < 10700, `bucket ${n}`);
});
test('passphrase: word count, separators, capitals, number, entropy', () => {
  const a = T.generatePassphrase({ words: 6, capitalize: true, separator: '-' });
  assert.equal(a.text.split('-').length, 6);
  for (const w of a.text.split('-')) assert.match(w, /^[A-Z]/);
  assert.ok(Math.abs(a.bits - 6 * Math.log2(W.EFF_WORDS.length)) < 1e-9);
  const b = T.generatePassphrase({ words: 4, capitalize: false, separator: ' ', includeNumber: true });
  assert.equal(b.text.split(' ').length, 4);
  assert.equal((b.text.match(/[0-9]/g) || []).length, 1);
  const c = T.generatePassphrase({ words: 5, separator: '', capitalize: false });
  assert.ok(!/[ -]/.test(c.text) || c.text.includes('-')); // hyphenated list words may appear
  const d = T.generatePassphrase({ words: 5, separator: 'random', capitalize: false });
  assert.ok(d.bits > 5 * Math.log2(W.EFF_WORDS.length));
  assert.equal(T.generatePassphrase({ words: 1 }).text.split('-').length >= 3, true); // clamped to 3
  assert.equal(T.generatePassphrase({ words: 99, separator: ' ' }).text.split(' ').length, 12);
});
test('username: every style', () => {
  for (let i = 0; i < 200; i++) {
    assert.match(T.generateUsername({ style: 'words', digits: 2 }), /^[a-z]+[0-9]{2}$/);
    assert.match(T.generateUsername({ style: 'words', separator: '_', capitalize: true, digits: 3 }), /^[A-Z][a-z]+_[A-Z][a-z]+_[0-9]{3}$/);
    assert.match(T.generateUsername({ style: 'random', length: 12 }), /^[a-z][a-z0-9]{11}$/);
    assert.match(T.generateUsername({ style: 'alias', separator: '-', digits: 4 }), /^[a-z]+-[0-9]{4}$/);
    assert.match(T.generateUsername({ style: 'alias', digits: 0 }), /^[a-z]+$/);
  }
});
test('wordlists are clean', () => {
  for (const list of [W.EFF_WORDS, W.ADJECTIVES, W.NOUNS, W.COMMON_PASSWORDS]) {
    assert.equal(new Set(list).size, list.length);
    for (const w of list) assert.match(w, /^[a-z0-9-]+$/);
  }
});
test('strength: obvious cases', () => {
  const s = (p) => T.estimateStrength(p);
  for (const p of ['password', 'qwerty', '123456', 'aaaaaaaa', 'Password123!', 'letmein']) assert.ok(s(p).score <= 1, p);
  for (const p of ['xK9#mQ2$vL7!pR4@', 'correct horse battery staple']) assert.equal(s(p).score, 4, p);
  assert.equal(s('').score, 0);
  assert.ok(s('qwerty').tips.some((t) => /keyboard/i.test(t)));
  assert.ok(s('abcdef1').tips.some((t) => /sequence/i.test(t)));
  assert.ok(s('aaaa').tips.some((t) => /repeated/i.test(t)));
  // generator output rates very strong
  for (let i = 0; i < 300; i++) assert.equal(s(T.generatePassword({ length: 20 })).score, 4);
});
test('strength: matches the shared vectors (same file the C# and Swift ports use)', () => {
  const v = JSON.parse(readFileSync(new URL('../../windows/vectors/tools-vectors.json', import.meta.url), 'utf8'));
  assert.equal(v.wordlistCounts.eff, W.EFF_WORDS.length);
  for (const x of v.strength) {
    const r = T.estimateStrength(x.password);
    assert.ok(Math.abs(r.bits - x.bits) < 0.001, x.password);
    assert.equal(r.score, x.score, x.password);
    assert.deepEqual(r.tips, x.tips, x.password);
  }
});
