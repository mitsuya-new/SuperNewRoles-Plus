import { validateRoom } from './validation.mjs';
import { reports } from './reports.mjs';

const response = (data, status = 200) => Response.json(data, { status, headers: { 'Cache-Control': 'no-store' } });
const hash = async text => [...new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text)))].map(x => x.toString(16).padStart(2, '0')).join('');
const summary = (env, now) => env.DB.prepare("SELECT COALESCE(SUM(CASE WHEN COALESCE(json_extract(payload, '$.state'), 'Lobby') = 'Lobby' THEN 1 ELSE 0 END), 0) AS publicRooms, COALESCE(SUM(CASE WHEN json_extract(payload, '$.state') = 'Started' THEN 1 ELSE 0 END), 0) AS startedRooms FROM rooms WHERE expires_at > ?").bind(now).first();

async function readBody(request) {
  if (!request.headers.get('Content-Type')?.startsWith('application/json')) throw new Error('Expected JSON');
  const reader = request.body?.getReader();
  if (!reader) throw new Error('Missing body');
  const chunks = [];
  let size = 0;
  while (true) {
    const { value, done } = await reader.read();
    if (done) break;
    size += value.length;
    if (size > 4096) { await reader.cancel(); throw new Error('Body too large'); }
    chunks.push(value);
  }
  const bytes = new Uint8Array(size);
  let offset = 0;
  for (const chunk of chunks) { bytes.set(chunk, offset); offset += chunk.length; }
  return JSON.parse(new TextDecoder().decode(bytes));
}

export default {
  async fetch(request, env) {
    try {
      const path = new URL(request.url).pathname;
      if (path === '/reports' || path.startsWith('/reports/')) return await reports(request, env, hash);
      const now = Math.floor(Date.now() / 1000);
      if (request.method === 'GET' && path === '/health') return response({ ok: true, protocol: 1 });
      if (request.method === 'GET' && ['/rooms', '/summary'].includes(path)) {
        const key = await hash(`${request.headers.get('CF-Connecting-IP') || 'local'}:${new Date().toISOString().slice(0, 10)}`);
        const { success } = await env.READ_RATE_LIMITER.limit({ key });
        if (!success) return Response.json({ error: 'Too many updates. Please wait.' }, {
          status: 429, headers: { 'Cache-Control': 'no-store', 'Retry-After': '60' }
        });
      }
      if (request.method === 'GET' && path === '/summary') {
        return response(await summary(env, now));
      }
      if (request.method === 'GET' && path === '/rooms') {
        const result = await env.DB.prepare("SELECT id, payload, expires_at FROM rooms WHERE expires_at > ? AND COALESCE(json_extract(payload, '$.state'), 'Lobby') = 'Lobby' ORDER BY updated_at DESC LIMIT 100").bind(now).all();
        return response({ rooms: result.results.map(row => ({ ...JSON.parse(row.payload), id: row.id, expiresAt: row.expires_at })), ...await summary(env, now), serverTime: now });
      }
      const match = /^\/rooms\/([a-f0-9]{32})$/.exec(path);
      if (!match || !['PUT', 'DELETE'].includes(request.method)) return response({ error: 'Not found' }, 404);
      if (request.headers.has('Origin')) return response({ error: 'Native client required' }, 403);
      const token = /^Bearer ([a-f0-9]{64})$/.exec(request.headers.get('Authorization') || '')?.[1];
      if (!token) return response({ error: 'Token required' }, 401);
      const tokenHash = await hash(token);
      const existing = await env.DB.prepare('SELECT token_hash, updated_at, payload FROM rooms WHERE id = ?').bind(match[1]).first();
      if (existing && existing.token_hash !== tokenHash) return response({ error: 'Wrong owner' }, 403);
      if (request.method === 'DELETE') {
        await env.DB.prepare('DELETE FROM rooms WHERE id = ? AND token_hash = ?').bind(match[1], tokenHash).run();
        return response({ ok: true });
      }
      const room = validateRoom(await readBody(request));
      if (existing && now - existing.updated_at < 30 && (JSON.parse(existing.payload).state ?? 'Lobby') === room.state) return response({ ok: true, expiresIn: 180 });
      const ipHash = await hash(`${request.headers.get('CF-Connecting-IP') || 'local'}:${new Date().toISOString().slice(0, 10)}`);
      if (!existing) {
        const count = await env.DB.prepare('SELECT COUNT(*) AS count FROM rooms WHERE ip_hash = ? AND expires_at > ?').bind(ipHash, now).first();
        if (count.count >= 3) return response({ error: 'Too many active rooms' }, 429);
      }
      const write = await env.DB.prepare('INSERT INTO rooms(id, token_hash, ip_hash, payload, updated_at, expires_at) VALUES(?, ?, ?, ?, ?, ?) ON CONFLICT(id) DO UPDATE SET payload=excluded.payload, updated_at=excluded.updated_at, expires_at=excluded.expires_at WHERE rooms.token_hash=excluded.token_hash')
        .bind(match[1], tokenHash, ipHash, JSON.stringify(room), now, now + 180).run();
      if (!write.meta.changes) return response({ error: 'Wrong owner' }, 403);
      return response({ ok: true, expiresIn: 180 });
    } catch (error) {
      if (error instanceof SyntaxError || /Invalid|Expected|Missing|too large/.test(error.message)) return response({ error: error.message }, 400);
      console.error('Room directory request failed');
      return response({ error: 'Service unavailable' }, 503);
    }
  },
  async scheduled(controller, env) {
    await env.DB.prepare('DELETE FROM rooms WHERE expires_at <= ?').bind(Math.floor(Date.now() / 1000)).run();
    await env.DB.prepare('DELETE FROM report_cooldowns WHERE expires_at <= ?').bind(Date.now()).run();
  }
};
