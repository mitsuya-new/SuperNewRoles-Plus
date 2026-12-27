import test from 'node:test';
import assert from 'node:assert/strict';
import { webcrypto } from 'node:crypto';
import worker from '../src/index.mjs';
import { validateRoom } from '../src/validation.mjs';

globalThis.crypto ??= webcrypto;

const room = { title: 'テスト部屋', gameId: -123456789, players: 2, maxPlayers: 15, mapId: 4,
  port: 443, region: 'Asia', matchmaker: '', modVersion: '3.3.0.6α', mode: 'SuperHostRoles', state: 'Lobby' };
const id = 'a'.repeat(32), token = 'b'.repeat(64);

class Database {
  rows = new Map();
  prepare(sql) {
    const db = this;
    return { bind(...args) {
      return {
        async first() {
          if (sql.includes('SUM')) {
            const rows = [...db.rows.values()].filter(r => r.expires_at > args[0]);
            return { publicRooms: rows.filter(r => (JSON.parse(r.payload).state ?? 'Lobby') === 'Lobby').length,
              startedRooms: rows.filter(r => JSON.parse(r.payload).state === 'Started').length };
          }
          if (sql.includes('COUNT')) return { count: [...db.rows.values()].filter(r => r.ip_hash === args[0] && r.expires_at > args[1]).length };
          return db.rows.get(args[0]) || null;
        },
        async all() { return { results: [...db.rows.values()].filter(r => r.expires_at > args[0] && (JSON.parse(r.payload).state ?? 'Lobby') === 'Lobby').sort((a, b) => b.updated_at - a.updated_at).slice(0, 100) }; },
        async run() {
          if (sql.startsWith('DELETE FROM report_cooldowns')) return { meta: { changes: 0 } };
          if (sql.startsWith('INSERT')) {
            const [key, token_hash, ip_hash, payload, updated_at, expires_at] = args;
            if (db.rows.has(key) && db.rows.get(key).token_hash !== token_hash) return { meta: { changes: 0 } };
            db.rows.set(key, { id: key, token_hash, ip_hash, payload, updated_at, expires_at });
          } else if (sql.includes('WHERE id')) {
            if (db.rows.get(args[0])?.token_hash === args[1]) db.rows.delete(args[0]);
          } else {
            for (const [key, row] of db.rows) if (row.expires_at <= args[0]) db.rows.delete(key);
          }
          return { meta: { changes: 1 } };
        }
      };
    } };
  }
}

function request(method, key = id, owner = token, body = room, headers = {}) {
  return new Request(`https://rooms.example/rooms/${key}`, { method,
    headers: { Authorization: `Bearer ${owner}`, 'Content-Type': 'application/json', ...headers },
    ...(method === 'PUT' ? { body: JSON.stringify(body) } : {}) });
}

test('signed game IDs and custom HTTPS regions survive validation; extra fields do not', () => {
  assert.deepEqual(validateRoom({ ...room, token: 'secret' }), room);
  assert.equal(validateRoom({ ...room, region: 'Custom', matchmaker: 'https://match.example:8443' }).matchmaker, 'https://match.example:8443');
});

for (const [label, invalid] of Object.entries({
  markup: { title: '<size=0>hidden' }, controls: { title: 'a\nb' }, oversized: { title: 'a'.repeat(49) },
  fullOverflow: { players: 16 }, zeroId: { gameId: 0 }, overflowId: { gameId: 2147483648 },
  privateHost: { region: 'Custom', matchmaker: 'https://127.0.0.1' },
  localHost: { region: 'Custom', matchmaker: 'https://host.local' },
  credentials: { region: 'Custom', matchmaker: 'https://user:pass@match.example' },
  customPath: { region: 'Custom', matchmaker: 'https://match.example/rooms' },
  http: { region: 'Custom', matchmaker: 'http://match.example' },
  invalidUrl: { region: 'Custom', matchmaker: 'bad url' },
  invalidState: { state: 'unknown' }
})) test(`rejects ${label}`, () => assert.throws(() => validateRoom({ ...room, ...invalid }), /Invalid/));

test('publish/list/update/delete keeps ownership tokens private', async () => {
  const env = { DB: new Database(), READ_RATE_LIMITER: { limit: async () => ({ success: true }) } };
  assert.equal((await worker.fetch(request('PUT'), env)).status, 200);
  let response = await worker.fetch(new Request('https://rooms.example/rooms'), env);
  const snapshot = await response.json();
  assert.deepEqual(snapshot.rooms, [{ id, ...room, expiresAt: env.DB.rows.get(id).expires_at }]);
  assert.equal(snapshot.publicRooms, 1);
  assert.equal(snapshot.startedRooms, 0);
  assert.ok(Number.isInteger(snapshot.serverTime));
  assert.ok(snapshot.rooms[0].expiresAt > snapshot.serverTime && snapshot.rooms[0].expiresAt <= snapshot.serverTime + 180);
  assert.notEqual(env.DB.rows.get(id).token_hash, token);
  assert.equal((await worker.fetch(request('PUT', id, 'c'.repeat(64)), env)).status, 403);
  assert.equal((await worker.fetch(request('DELETE', id, 'c'.repeat(64)), env)).status, 403);
  env.DB.rows.get(id).updated_at -= 61;
  assert.equal((await worker.fetch(request('PUT', id, token, { ...room, players: 3 }), env)).status, 200);
  assert.equal(JSON.parse(env.DB.rows.get(id).payload).players, 3);
  assert.equal((await worker.fetch(request('DELETE'), env)).status, 200);
  assert.equal(env.DB.rows.size, 0);
});

test('expired rooms are hidden and removed by cleanup', async () => {
  const env = { DB: new Database(), READ_RATE_LIMITER: { limit: async () => ({ success: true }) } };
  await worker.fetch(request('PUT'), env);
  env.DB.rows.get(id).expires_at = 0;
  const result = await worker.fetch(new Request('https://rooms.example/rooms'), env);
  assert.deepEqual((await result.json()).rooms, []);
  await worker.scheduled({}, env);
  assert.equal(env.DB.rows.size, 0);
});

test('native writes require a token and reject browser origins', async () => {
  const env = { DB: new Database(), READ_RATE_LIMITER: { limit: async () => ({ success: true }) } };
  assert.equal((await worker.fetch(request('PUT', id, ''), env)).status, 401);
  assert.equal((await worker.fetch(request('PUT', id, token, room, { Origin: 'https://other.example' }), env)).status, 403);
});

test('limits active listings per IP and rejects oversized payloads', async () => {
  const env = { DB: new Database(), READ_RATE_LIMITER: { limit: async () => ({ success: true }) } };
  for (const key of ['a', 'b', 'c']) assert.equal((await worker.fetch(request('PUT', key.repeat(32)), env)).status, 200);
  assert.equal((await worker.fetch(request('PUT', 'd'.repeat(32)), env)).status, 429);
  assert.equal((await worker.fetch(request('PUT', 'e'.repeat(32), token, { ...room, extra: 'x'.repeat(4096) }), env)).status, 400);
});

test('state changes bypass heartbeat delay; started rooms count without appearing in join list', async () => {
  const env = { DB: new Database(), READ_RATE_LIMITER: { limit: async () => ({ success: true }) } };
  assert.deepEqual(await (await worker.fetch(new Request('https://rooms.example/summary'), env)).json(), { publicRooms: 0, startedRooms: 0 });
  await worker.fetch(request('PUT'), env);
  await worker.fetch(request('PUT', 'c'.repeat(32)), env);
  await worker.fetch(request('PUT', id, token, { ...room, state: 'Started' }), env);
  const counts = await (await worker.fetch(new Request('https://rooms.example/summary'), env)).json();
  assert.deepEqual(counts, { publicRooms: 1, startedRooms: 1 });
  const list = await (await worker.fetch(new Request('https://rooms.example/rooms'), env)).json();
  assert.equal(list.rooms.length, 1);
  assert.notEqual(list.rooms[0].id, id);
  env.DB.rows.get(id).expires_at = 0;
  assert.deepEqual(await (await worker.fetch(new Request('https://rooms.example/summary'), env)).json(), { publicRooms: 1, startedRooms: 0 });
});

test('legacy payloads count as lobbies', async () => {
  const env = { DB: new Database(), READ_RATE_LIMITER: { limit: async () => ({ success: true }) } };
  await worker.fetch(request('PUT'), env);
  const legacy = { ...room };
  delete legacy.state;
  env.DB.rows.get(id).payload = JSON.stringify(legacy);
  assert.deepEqual(await (await worker.fetch(new Request('https://rooms.example/summary'), env)).json(), { publicRooms: 1, startedRooms: 0 });
});

test('read rate rejection returns 429 with retry hint before touching D1', async () => {
  const keys = [];
  const env = {
    DB: { prepare() { throw new Error('D1 must not run for rejected reads'); } },
    READ_RATE_LIMITER: { async limit({ key }) { keys.push(key); return { success: false }; } }
  };
  for (const path of ['/rooms', '/summary']) {
    const result = await worker.fetch(new Request('https://rooms.example' + path, { headers: { 'CF-Connecting-IP': '203.0.113.1' } }), env);
    assert.equal(result.status, 429);
    assert.equal(result.headers.get('Retry-After'), '60');
  }
  assert.equal(keys[0], keys[1]);
  assert.notEqual(keys[0], '203.0.113.1');
  await worker.fetch(new Request('https://rooms.example/rooms', { headers: { 'CF-Connecting-IP': '203.0.113.2' } }), env);
  assert.notEqual(keys[0], keys[2]);
});

test('health checks and listing writes do not consume the read allowance', async () => {
  const env = { DB: new Database(), READ_RATE_LIMITER: { async limit() { throw new Error('Unexpected rate check'); } } };
  assert.equal((await worker.fetch(new Request('https://rooms.example/health'), env)).status, 200);
  assert.equal((await worker.fetch(request('PUT'), env)).status, 200);
  assert.equal((await worker.fetch(request('DELETE'), env)).status, 200);
});
