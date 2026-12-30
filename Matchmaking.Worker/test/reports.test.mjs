import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { DatabaseSync } from 'node:sqlite';
import worker from '../src/index.mjs';

test('private report inbox accepts an admin reply and tracks unread messages', async () => {
  const db = new DatabaseSync(':memory:');
  db.exec(readFileSync(new URL('../migrations/0002_reports.sql', import.meta.url), 'utf8'));
  db.exec(readFileSync(new URL('../migrations/0003_report_cooldowns.sql', import.meta.url), 'utf8'));
  db.exec(readFileSync(new URL('../migrations/0004_report_logs.sql', import.meta.url), 'utf8'));
  const limiter = { limit: async () => ({ success: true }) };
  const admin = 'a'.repeat(64), player = 'b'.repeat(64), other = 'c'.repeat(64);
  const env = {
    REPORT_ADMIN_TOKEN: admin,
    READ_RATE_LIMITER: limiter,
    REPORT_ADMIN_LIMITER: limiter,
    DB: {
      prepare(sql) {
        return {
          bind(...values) {
            const query = db.prepare(sql);
            return {
              run: () => ({ meta: query.run(...values) }),
              first: () => query.get(...values),
              all: () => ({ results: query.all(...values) })
            };
          }
        };
      },
      async batch(statements) {
        db.exec('BEGIN');
        try {
          statements.forEach(statement => statement.run());
          db.exec('COMMIT');
        } catch (error) {
          db.exec('ROLLBACK');
          throw error;
        }
      }
    }
  };
  const send = (path, token, body, { method = body ? 'POST' : 'GET', ip = '192.0.2.1', playerKey = 'd'.repeat(64) } = {}) => worker.fetch(new Request('https://example.test' + path, {
    headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json', 'CF-Connecting-IP': ip, 'X-SNR-Player-Key': playerKey },
    method,
    body: body && JSON.stringify(body)
  }), env);
  try {
    const payload = { title: 'Room issue', category: 'Bug', content: 'Meeting did not start.' };
    const diagnostic = '[Error] Meeting did not start.';
    const report = await send('/reports', player, { ...payload, diagnostic_log: diagnostic });
    assert.equal(report.status, 201);
    const { id } = await report.json();
    const logPath = '/reports/admin/threads/' + id + '/log';
    assert.equal((await send(logPath, player)).status, 401);
    assert.deepEqual(await (await send(logPath, admin)).json(), { log: diagnostic });
    assert.equal((await send('/reports', other, payload, { playerKey: 'e'.repeat(64) })).status, 429);
    assert.equal((await send('/reports', other, payload, { ip: '192.0.2.2' })).status, 429);
    const blocked = await send('/reports/' + id, player, { content: 'Polus' }, { ip: '192.0.2.2', playerKey: '' });
    assert.equal(blocked.status, 429);
    assert.equal(blocked.headers.get('Retry-After'), '5');
    assert.equal((await send('/reports/' + id, other)).status, 404);
    assert.equal((await send('/reports/admin/threads', player)).status, 401);
    const adminList = await (await send('/reports/admin/threads', admin)).json();
    assert.equal(adminList[0].id, id);
    assert.equal(adminList[0].has_log, 1);
    assert.equal(Object.hasOwn(adminList[0], 'diagnostic_log'), false);
    assert.equal(Object.hasOwn(adminList[0], 'owner'), false);
    assert.equal((await (await send('/reports/admin/threads?category=Request', admin)).json()).length, 0);
    assert.equal((await (await send('/reports/admin/threads?category=Bug&unread=1', admin)).json())[0].id, id);
    assert.equal((await send('/reports/admin/threads/' + id, admin, { content: 'Could you share the map?' })).status, 201);
    assert.equal((await (await send('/reports/admin/threads?category=Bug&unread=1', admin)).json()).length, 0);
    assert.equal((await (await send('/reports?unread=1', player)).json()).length, 1);
    const messages = await (await send('/reports/' + id, player)).json();
    assert.deepEqual(messages.map(m => m.author), ['player', 'support']);
    assert.equal((await (await send('/reports?unread=1', player)).json()).length, 0);
    db.exec('UPDATE report_cooldowns SET expires_at = 0');
    const results = await Promise.all([
      send('/reports/' + id, player, { content: 'Polus' }),
      send('/reports/' + id, player, { content: 'Polus' })
    ]);
    assert.deepEqual(results.map(result => result.status).sort(), [201, 429]);
    assert.equal((await (await send('/reports/admin/threads?unread=1', admin)).json())[0].id, id);
    assert.equal((await (await send('/reports/admin/threads/' + id, admin)).json()).at(-1).content, 'Polus');
    assert.equal((await send('/reports/admin/threads/' + id, player, undefined, { method: 'DELETE' })).status, 401);
    assert.equal((await send('/reports/admin/threads/' + id, admin, undefined, { method: 'DELETE' })).status, 200);
    assert.equal((await send('/reports/' + id, player)).status, 404);
    assert.equal((await send(logPath, admin)).status, 404);
    assert.equal(db.prepare('SELECT COUNT(*) AS count FROM report_messages').get().count, 0);
  } finally {
    db.close();
  }
});
