// Generates real known-answer test vectors using the ACTUAL core/crypto.js
// and core/vault.js — not hand-invented numbers — so the C# port's tests
// assert against genuine JS output. Run with: node generate-vectors.mjs
import { webcrypto } from 'node:crypto';
if (!globalThis.crypto) globalThis.crypto = webcrypto;

import { deriveKey, encryptJSON, decryptJSON, hashRawKey, exportKeyRaw, generateSalt } from '../../core/crypto.js';

function bytesToBase64(bytes) {
  return Buffer.from(bytes).toString('base64');
}

const vectors = {};

// --- Vector 1: low iteration count, fast, for quick round-trip checks ---
{
  const password = 'correct horse battery staple';
  const salt = new Uint8Array([1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16]);
  const iterations = 1000;
  const key = await deriveKey(password, salt, { iterations });
  const payload = { entries: [{ id: 'e1', title: 'Example', username: 'nate', password: 'hunter2', url: 'example.com', notes: '', updatedAt: 1700000000000 }] };
  const { iv, ciphertext } = await encryptJSON(key, payload);
  vectors.lowIterations = {
    password, saltBase64: bytesToBase64(salt), iterations, iv, ciphertext,
    expectedPlaintext: payload,
  };
}

// --- Vector 2: real production iteration count (600,000) ---
{
  const password = 'Tr0ub4dor&3 correct horse';
  const salt = new Uint8Array([16,15,14,13,12,11,10,9,8,7,6,5,4,3,2,1]);
  const iterations = 600000;
  const key = await deriveKey(password, salt, { iterations });
  const payload = { entries: [] };
  const { iv, ciphertext } = await encryptJSON(key, payload);
  vectors.productionIterations = {
    password, saltBase64: bytesToBase64(salt), iterations, iv, ciphertext,
    expectedPlaintext: payload,
  };
}

// --- Vector 3: wrong password must fail to decrypt (auth tag check) ---
{
  const password = 'the real password';
  const wrongPassword = 'not the real password';
  const salt = new Uint8Array([5,5,5,5,5,5,5,5,5,5,5,5,5,5,5,5]);
  const iterations = 1000;
  const key = await deriveKey(password, salt, { iterations });
  const payload = { entries: [{ id: 'x', title: 'Secret', username: 'a', password: 'b', url: '', notes: '', updatedAt: 1 }] };
  const { iv, ciphertext } = await encryptJSON(key, payload);
  vectors.wrongPasswordMustFail = {
    correctPassword: password, wrongPassword, saltBase64: bytesToBase64(salt), iterations, iv, ciphertext,
  };
}

// --- Vector 4: duress verifier hash (hashRawKey over an exported key) ---
{
  const duressPassword = 'a totally different password!';
  const salt = new Uint8Array([9,9,9,9,9,9,9,9,9,9,9,9,9,9,9,9]);
  const iterations = 1000;
  const key = await deriveKey(duressPassword, salt, { iterations, extractable: true });
  const raw = await exportKeyRaw(key);
  const verifier = await hashRawKey(raw);
  vectors.duressVerifier = {
    duressPassword, saltBase64: bytesToBase64(salt), iterations, expectedVerifier: verifier,
  };
}

// --- Vector 5: a real exportEntries()-shaped file, for import-side parity ---
{
  const { Vault } = await import('../../core/vault.js');
  const store = new Map();
  const storage = {
    async get(k) { return store.get(k); },
    async set(k, v) { store.set(k, v); },
    async remove(k) { store.delete(k); },
  };
  const vault = new Vault(storage);
  await vault.create('Master Password 123!');
  await vault.addEntry({ title: 'Email', username: 'nate@example.com', password: 'p4ssw0rd', url: 'mail.example.com', notes: 'primary' });
  await vault.addEntry({ title: 'Bank', username: 'nate2', password: 'xyz789', url: 'mybank.com' });
  const exported = await vault.exportEntries('Master Password 123!');
  vectors.realExportFile = exported;
}

console.log(JSON.stringify(vectors, null, 2));
