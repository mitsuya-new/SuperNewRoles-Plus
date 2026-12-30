import { inboxPage } from './report-inbox.mjs';

const categories = ['Bug', 'Question', 'Request', 'Thanks', 'Other'];
const json = (data, status = 200) => Response.json(data, { status, headers: { 'Cache-Control': 'no-store' } });

async function acceptPlayerWrite(env, hash, ip, owner, playerKey) {
  const ipKey = await hash('report-ip:' + (env.REPORT_ADMIN_TOKEN ?? '') + ':' + ip);
  const keys = [ipKey, owner];
  if (/^[a-f0-9]{64}$/.test(playerKey ?? '')) keys.push('puid:' + playerKey);
  const now = Date.now();
  const values = keys.map(() => '(?)').join(', ');
  const result = await env.DB.prepare(`
    WITH incoming(key) AS (VALUES ${values})
    INSERT INTO report_cooldowns(key, expires_at)
    SELECT incoming.key, ? FROM incoming
    WHERE NOT EXISTS (
      SELECT 1 FROM report_cooldowns c JOIN incoming i ON i.key = c.key WHERE c.expires_at > ?
    )
    ON CONFLICT(key) DO UPDATE SET expires_at = excluded.expires_at
  `).bind(...keys, now + 5000, now).run();
  return result.meta.changes > 0;
}

async function input(request) {
  if (request.headers.get('Content-Type')?.split(';')[0] !== 'application/json') throw new SyntaxError();
  const reader = request.body?.getReader();
  if (!reader) throw new SyntaxError();
  const decoder = new TextDecoder('utf-8', { fatal: true });
  let size = 0;
  let text = '';
  try {
    while (true) {
      const { value, done } = await reader.read();
      if (done) break;
      size += value.byteLength;
      if (size > 128000) { await reader.cancel(); throw new SyntaxError(); }
      text += decoder.decode(value, { stream: true });
    }
    return JSON.parse(text + decoder.decode());
  } finally {
    reader.releaseLock();
  }
}

export async function reports(request, env, hash) {
  const { pathname, searchParams } = new URL(request.url);
  const admin = pathname.startsWith('/reports/admin');
  if (pathname === '/reports/admin' && request.method === 'GET') return inboxPage();
  if (admin && !env.REPORT_ADMIN_TOKEN) return json({ error: 'Unavailable' }, 503);
  const token = /^Bearer ([a-f0-9]{64})$/.exec(request.headers.get('Authorization') ?? '')?.[1];
  if (!token) return json({ error: 'Unauthorized' }, 401);

  try {
    const ip = request.headers.get('CF-Connecting-IP') ?? 'local';
    if (admin || request.method === 'GET') {
      const limiter = admin ? env.REPORT_ADMIN_LIMITER : env.READ_RATE_LIMITER;
      const { success } = await limiter.limit({ key: 'reports:' + ip });
      if (!success) return json({ error: 'Rate limit exceeded' }, 429);
    }
    if (admin && token !== env.REPORT_ADMIN_TOKEN) return json({ error: 'Unauthorized' }, 401);
    const owner = await hash('snr-plus-report:' + token);
    if (request.method === 'GET' && pathname === (admin ? '/reports/admin/threads' : '/reports')) {
      const unread = searchParams.get('unread') === '1';
      if (admin) {
        const before = searchParams.get('before') ?? String(Number.MAX_SAFE_INTEGER);
        const category = searchParams.get('category') ?? '';
        if (!/^[0-9]{1,16}$/.test(before) || (category && !categories.includes(category)))
          return json({ error: 'Invalid filter' }, 400);
        const { results } = await env.DB.prepare(`
          SELECT t.id, t.title, t.category, t.created_at,
                 m.id AS latest_id, m.author AS latest_author, m.content AS preview, m.created_at AS latest_at,
                 t.diagnostic_log IS NOT NULL AS has_log
          FROM report_threads t JOIN report_messages m ON m.id =
            (SELECT id FROM report_messages WHERE thread_id = t.id ORDER BY id DESC LIMIT 1)
          WHERE m.id < ? AND (? = '' OR t.category = ?) AND (? = 0 OR m.author = 'player')
          ORDER BY m.id DESC LIMIT 100
        `).bind(Number(before), category, category, unread ? 1 : 0).all();
        return json(results);
      }
      const query = `SELECT t.id, t.title, t.category, t.created_at,
        (SELECT content FROM report_messages WHERE thread_id = t.id ORDER BY id LIMIT 1) AS first_message,
        EXISTS(SELECT 1 FROM report_messages WHERE thread_id = t.id AND author = 'support' AND id > t.read_reply) AS unread
        FROM report_threads t WHERE t.owner = ?
        ${unread ? "AND EXISTS(SELECT 1 FROM report_messages WHERE thread_id = t.id AND author = 'support' AND id > t.read_reply)" : ''}
        ORDER BY unread DESC, (SELECT MAX(id) FROM report_messages WHERE thread_id = t.id) DESC LIMIT 100`;
      return json((await env.DB.prepare(query).bind(owner).all()).results);
    }

    const attachment = /^\/reports\/admin\/threads\/([a-f0-9-]{36})\/log$/.exec(pathname);
    if (attachment && request.method === 'GET') {
      const row = await env.DB.prepare('SELECT diagnostic_log FROM report_threads WHERE id = ?').bind(attachment[1]).first();
      if (!row?.diagnostic_log) return json({ error: 'Not found' }, 404);
      return json({ log: row.diagnostic_log });
    }

    const match = /^\/reports\/(?:admin\/threads\/)?([a-f0-9-]{36})$/.exec(pathname);
    if (match) {
      const thread = await env.DB.prepare('SELECT owner FROM report_threads WHERE id = ?').bind(match[1]).first();
      if (!thread || (!admin && thread.owner !== owner)) return json({ error: 'Not found' }, 404);
      if (admin && request.method === 'DELETE') {
        await env.DB.batch([
          env.DB.prepare('DELETE FROM report_messages WHERE thread_id = ?').bind(match[1]),
          env.DB.prepare('DELETE FROM report_threads WHERE id = ?').bind(match[1])
        ]);
        return json({ ok: true });
      }
      if (request.method === 'GET') {
        const { results } = await env.DB.prepare('SELECT id, author, content, created_at FROM report_messages WHERE thread_id = ? ORDER BY id').bind(match[1]).all();
        if (!admin && results.length) {
          await env.DB.prepare('UPDATE report_threads SET read_reply = MAX(read_reply, ?) WHERE id = ?').bind(results.at(-1).id, match[1]).run();
        }
        return json(results);
      }
    }

    if (request.method !== 'POST' || (!match && pathname !== '/reports')) return json({ error: 'Not found' }, 404);
    const data = await input(request);
    const content = typeof data?.content === 'string' ? data.content.trim() : '';
    if (!content || content.length > 4000) return json({ error: 'Invalid message' }, 400);
    const title = typeof data.title === 'string' ? data.title.trim() : '';
    if (!match && (title.length < 3 || title.length > 120 || content.length < 10 || !categories.includes(data.category))) {
      return json({ error: 'Invalid report' }, 400);
    }
    const log = data.diagnostic_log;
    if (log != null && (match || data.category !== 'Bug' || typeof log !== 'string' || log.length > 16000)) {
      return json({ error: 'Invalid diagnostic log' }, 400);
    }
    if (!admin && !await acceptPlayerWrite(env, hash, ip, owner, request.headers.get('X-SNR-Player-Key'))) {
      return Response.json({ error: 'Please wait before sending again' }, {
        status: 429, headers: { 'Cache-Control': 'no-store', 'Retry-After': '5' }
      });
    }
    const created = new Date().toISOString();
    if (match) {
      const write = await env.DB.prepare(`INSERT INTO report_messages(thread_id, author, content, created_at)
        SELECT ?, ?, ?, ? WHERE (SELECT COUNT(*) FROM report_messages WHERE thread_id = ?) < 100`)
        .bind(match[1], admin ? 'support' : 'player', content, created, match[1]).run();
      return write.meta.changes ? json({ ok: true }, 201) : json({ error: 'Thread is full' }, 409);
    }

    const id = crypto.randomUUID();
    await env.DB.batch([
      env.DB.prepare('INSERT INTO report_threads(id, owner, category, title, created_at, diagnostic_log) VALUES (?, ?, ?, ?, ?, ?)').bind(id, owner, data.category, title, created, log || null),
      env.DB.prepare("INSERT INTO report_messages(thread_id, author, content, created_at) VALUES (?, 'player', ?, ?)").bind(id, content, created)
    ]);
    return json({ id }, 201);
  } catch (error) {
    if (error instanceof SyntaxError || error instanceof TypeError && /encoded data/.test(error.message)) return json({ error: 'Invalid request' }, 400);
    console.error('Report service request failed');
    return json({ error: 'Service unavailable' }, 503);
  }
}
