// Locking can land in the middle of a save or unlock (phones lock the moment you leave the app).
import test from 'node:test';
import assert from 'node:assert/strict';
import { webcrypto } from 'node:crypto';
if (!globalThis.crypto) globalThis.crypto = webcrypto;
const { Vault } = await import('../../core/vault.js');
const C = await import('../../core/crypto.js');

function memoryStorage() {
  const m = new Map();
  return { m, get: async (k) => m.get(k), set: async (k, v) => { m.set(k, v); }, remove: async (k) => { m.delete(k); } };
}
const login = { title: 'Site', username: 'me', password: 'pw' };

test('a save already under way finishes when the vault locks', async () => {
  const storage = memoryStorage();
  const vault = new Vault(storage);
  await vault.create('master-password');
  const saving = vault.addEntry(login);
  vault.lock();
  await saving;
  await vault.unlock('master-password');
  assert.equal(vault.getEntries().length, 1);
});

test('locking during the old-vault upgrade never overwrites the saved logins', async () => {
  const storage = memoryStorage();
  const salt = C.generateSalt();
  const key = await C.deriveKey('master-password', salt, { iterations: 1000 });
  const body = await C.encryptJSON(key, { entries: [{ id: '1', ...login, url: '', notes: '', createdAt: 1, updatedAt: 1 }] });
  storage.m.set('vaultBlob', { salt: Buffer.from(salt).toString('base64'), iterations: 1000, ...body, updatedAt: 1 });
  const vault = new Vault(storage);
  const lockWhenOpen = setInterval(() => { if (vault.data) { clearInterval(lockWhenOpen); vault.lock(); } }, 0);
  await vault.unlock('master-password');
  assert.equal(vault.unlocked, false);
  await vault.unlock('master-password');
  assert.equal(vault.getEntries().length, 1);
});
