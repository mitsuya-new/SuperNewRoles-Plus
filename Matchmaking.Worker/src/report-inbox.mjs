export function inboxPage() {
  return new Response(`<!doctype html>
<html lang="ja">
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>SNR+ お問い合わせ管理</title>
<style>
*{box-sizing:border-box}
body{font:16px system-ui,sans-serif;max-width:78rem;margin:2rem auto;padding:0 1rem;color:#17292c;background:#f0f5f4}
h1{font-size:1.6rem}
input,button,textarea{font:inherit;padding:.55rem .8rem;border:1px solid #9cb3b2;border-radius:.45rem;background:white;color:inherit}
button{cursor:pointer}
button[aria-pressed=true],#send{background:#165c54;color:white;border-color:#165c54}
button:disabled{cursor:default;opacity:.6}
#remove{color:#962e26}
textarea{width:100%;min-height:7rem;resize:vertical}
#filters{display:flex;gap:.5rem;align-items:center;flex-wrap:wrap;margin:0 0 1rem}
#inbox[hidden]{display:none}
.inbox{display:grid;grid-template-columns:minmax(15rem,1fr) minmax(0,2fr);gap:1rem;align-items:start}
#threads{list-style:none;margin:0;padding:0;max-height:65vh;overflow:auto}
#threads li{margin:0 0 .45rem}
.report{display:grid;gap:.25rem;width:100%;text-align:left}
.report[aria-current=true]{border-color:#165c54;box-shadow:inset 3px 0 #165c54;background:#e3f3ef}
.report strong,.preview{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
small{color:#405d60}
.pending{color:#783b12;font-weight:bold}
#thread{background:white;border:1px solid #c8d2d8;border-radius:.65rem;padding:1rem}
#messages{max-height:48vh;overflow:auto}
article{background:#f0f5f4;border-radius:.45rem;padding:.8rem;margin:.6rem 0;overflow-wrap:anywhere}
article.support{background:#e3f3ef}
article p{white-space:pre-wrap;margin:.5rem 0 0}
@media(max-width:700px){.inbox{grid-template-columns:1fr}#threads{max-height:40vh}}
</style>
<h1>SNR+ お問い合わせ管理</h1>
<form id="login"><label>管理トークン <input id="token" type="password" required autocomplete="off"></label> <button>一覧を取得</button></form>
<p id="status" role="status"></p>
<main id="inbox" hidden>
  <nav id="filters" aria-label="問い合わせのカテゴリ">
    <button type="button" data-category="" aria-pressed="true">すべて</button>
    <button type="button" data-category="Bug" aria-pressed="false">バグ報告</button>
    <button type="button" data-category="Request" aria-pressed="false">要望</button>
    <button type="button" data-category="Question" aria-pressed="false">質問</button>
    <button type="button" data-category="Thanks" aria-pressed="false">感謝</button>
    <button type="button" data-category="Other" aria-pressed="false">その他</button>
    <label><input id="pending" type="checkbox"> 返信待ちのみ</label>
    <button id="refresh" type="button">更新</button>
  </nav>
  <div class="inbox">
    <section aria-label="報告一覧"><ol id="threads"></ol><button id="older" hidden>さらに表示</button></section>
    <section id="thread" hidden>
      <small id="category"></small><h2 id="title"></h2>
      <button id="remove" type="button">投稿を削除</button>
      <button id="download-log" type="button" hidden>添付ログを保存</button>
      <div id="messages"></div>
      <form id="reply"><label for="body">返信</label><textarea id="body" required maxlength="4000"></textarea><button id="send">返信を送る</button></form>
    </section>
  </div>
</main>
<script>
const el = id => document.getElementById(id);
let token, selected, before, category = '', listVersion = 0, threadVersion = 0;
const drafts = new Map();
const api = async (path, body, method = body ? 'POST' : 'GET') => {
  const headers = { Authorization: 'Bearer ' + token };
  if (body) headers['Content-Type'] = 'application/json';
  const response = await fetch('/reports/admin/threads' + path, { headers, method, body: body && JSON.stringify(body) });
  if (!response.ok) throw new Error('通信エラー (HTTP ' + response.status + ')');
  return response.json();
};
const categories = { Bug:'バグ報告', Question:'質問', Request:'要望', Thanks:'感謝', Other:'その他' };
const showError = error => el('status').textContent = error.message;
async function list(reset = true) {
  const version = ++listVersion;
  const params = new URLSearchParams({ category, unread: el('pending').checked ? '1' : '0' });
  if (!reset && before) params.set('before', before.latest_id);
  el('older').disabled = true;
  let rows;
  try { rows = await api('?' + params); }
  finally { if (version === listVersion) el('older').disabled = false; }
  if (version !== listVersion) return;
  if (reset) el('threads').replaceChildren();
  for (const row of rows) {
    const item = document.createElement('li');
    const button = document.createElement('button');
    button.className = 'report';
    button.dataset.id = row.id;
    button.setAttribute('aria-current', String(row.id === selected?.id));
    const title = document.createElement('strong');
    title.textContent = row.title;
    const meta = document.createElement('small');
    meta.textContent = categories[row.category] + ' · ' + new Date(row.latest_at).toLocaleString();
    const state = document.createElement('span');
    state.textContent = row.latest_author === 'player' ? '返信待ち' : '返信済み';
    if (row.latest_author === 'player') state.className = 'pending';
    const preview = document.createElement('small');
    preview.className = 'preview';
    preview.textContent = row.preview;
    button.append(title, meta, state, preview);
    button.addEventListener('click', () => open(row).catch(showError));
    item.append(button);
    el('threads').append(item);
  }
  el('older').hidden = rows.length < 100;
  before = rows.at(-1);
  el('status').textContent = el('threads').children.length ? '' : '表示する問い合わせはありません。';
}
async function open(row) {
  const version = ++threadVersion;
  const messages = await api('/' + row.id);
  if (version !== threadVersion) return;
  if (selected?.id !== row.id) el('body').value = drafts.get(row.id) ?? '';
  selected = row;
  for (const button of el('threads').querySelectorAll('button')) button.setAttribute('aria-current', String(button.dataset.id === row.id));
  el('category').textContent = categories[row.category];
  el('title').textContent = row.title;
  el('download-log').hidden = !row.has_log;
  el('messages').replaceChildren(...messages.map(message => {
    const card = document.createElement('article');
    card.className = message.author;
    const label = document.createElement('strong');
    label.textContent = (message.author === 'support' ? '管理者' : 'プレイヤー') + ' · ' + new Date(message.created_at).toLocaleString();
    const content = document.createElement('p');
    content.textContent = message.content;
    card.append(label, content);
    return card;
  }));
  el('thread').hidden = false;
  el('messages').scrollTop = el('messages').scrollHeight;
}
el('login').onsubmit = event => {
  event.preventDefault();
  token = el('token').value.trim();
  el('token').value = '';
  before = null;
  selected = null;
  threadVersion++;
  drafts.clear();
  el('thread').hidden = el('older').hidden = true;
  el('threads').replaceChildren();
  el('inbox').hidden = true;
  list().then(() => { el('inbox').hidden = false; }).catch(showError);
};
for (const button of el('filters').querySelectorAll('[data-category]')) {
  button.onclick = () => {
    category = button.dataset.category;
    for (const tab of el('filters').querySelectorAll('[data-category]')) tab.setAttribute('aria-pressed', String(tab === button));
    list().catch(showError);
  };
}
el('pending').onchange = () => list().catch(showError);
el('refresh').onclick = async () => {
  try { await list(); if (selected) await open(selected); }
  catch (error) { showError(error); }
};
el('older').onclick = () => list(false).catch(showError);
el('body').oninput = () => { if (selected) drafts.set(selected.id, el('body').value); };
el('download-log').onclick = async () => {
  const row = selected;
  if (!row?.has_log) return;
  el('download-log').disabled = true;
  try {
    const { log } = await api('/' + row.id + '/log');
    const url = URL.createObjectURL(new Blob([log], { type: 'text/plain;charset=utf-8' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = 'SNR-Plus-' + row.id + '.log';
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  } catch (error) { showError(error); }
  finally { el('download-log').disabled = false; }
};
el('remove').onclick = async () => {
  const row = selected;
  if (!row || !window.confirm('「' + row.title + '」とすべての返信を削除しますか？')) return;
  el('remove').disabled = true;
  try {
    await api('/' + row.id, undefined, 'DELETE');
    drafts.delete(row.id);
    if (selected === row) {
      selected = null;
      threadVersion++;
      el('thread').hidden = true;
      el('body').value = '';
    }
    await list();
    el('status').textContent = '投稿を削除しました。';
  } catch (error) { showError(error); }
  finally { el('remove').disabled = false; }
};
el('reply').onsubmit = async event => {
  event.preventDefault();
  if (!selected || !el('body').value.trim()) return;
  const row = selected;
  const sentText = el('body').value;
  el('send').disabled = true;
  try {
    await api('/' + row.id, { content: sentText });
    if (drafts.get(row.id) === sentText) {
      drafts.delete(row.id);
      if (selected === row) el('body').value = '';
    }
    if (selected === row) await open(row);
    await list();
    el('status').textContent = '返信を送信しました。';
  } catch (error) { showError(error); }
  finally { el('send').disabled = false; }
};
</script>
</html>`, { headers: {
    'Content-Type': 'text/html;charset=UTF-8',
    'Cache-Control': 'no-store',
    'Content-Security-Policy': "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'",
    'X-Content-Type-Options': 'nosniff'
  } });
}
