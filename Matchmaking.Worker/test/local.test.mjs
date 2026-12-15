import test from 'node:test';
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';

test('real Worker and D1 publish/list/ownership/delete', { skip: !process.env.ROOM_DIRECTORY_TEST_URL }, async () => {
  const base = process.env.ROOM_DIRECTORY_TEST_URL;
  assert.match(base, /^http:\/\/(127\.0\.0\.1|localhost):\d+$/);
  const id = randomBytes(16).toString('hex'), token = randomBytes(32).toString('hex');
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
  const payload = { title: 'ローカル検証', gameId: -123456789, players: 2, maxPlayers: 15, mapId: 4,
    port: 443, region: 'Asia', matchmaker: '', modVersion: '3.3.0.6α', mode: 'SuperHostRoles', state: 'Lobby' };
  try {
    const health = await fetch(base + '/health');
    assert.deepEqual(await health.json(), { ok: true, protocol: 1 });
    const write = await fetch(`${base}/rooms/${id}`, { method: 'PUT', headers, body: JSON.stringify(payload) });
    assert.equal(write.status, 200, await write.text());
    const list = await fetch(base + '/rooms');
    const text = await list.text();
    const snapshot = JSON.parse(text);
    const entry = snapshot.rooms.find(r => r.id === id);
    const { expiresAt, ...details } = entry;
    assert.deepEqual(details, { id, ...payload });
    assert.ok(expiresAt > snapshot.serverTime && expiresAt <= snapshot.serverTime + 180);
    assert.equal(text.includes(token), false);
    const before = await (await fetch(base + '/summary')).json();
    assert.ok(before.publicRooms >= 1);
    const started = await fetch(`${base}/rooms/${id}`, { method: 'PUT', headers, body: JSON.stringify({ ...payload, state: 'Started' }) });
    assert.equal(started.status, 200);
    const after = await (await fetch(base + '/summary')).json();
    assert.equal(after.publicRooms, before.publicRooms - 1);
    assert.equal(after.startedRooms, before.startedRooms + 1);
    const waiting = await (await fetch(base + '/rooms')).json();
    assert.equal(waiting.rooms.some(r => r.id === id), false);
    const wrong = await fetch(`${base}/rooms/${id}`, { method: 'DELETE', headers: { Authorization: `Bearer ${'f'.repeat(64)}` } });
    assert.equal(wrong.status, 403);
  } finally {
    const deleted = await fetch(`${base}/rooms/${id}`, { method: 'DELETE', headers });
    assert.equal(deleted.status, 200);
  }
  const final = await (await fetch(base + '/rooms')).json();
  assert.equal(final.rooms.some(r => r.id === id), false);
});
