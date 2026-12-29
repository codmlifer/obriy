// Мережеві запити вкладки.
const requests = new Map(); // ключ → запит; переспрямування дають окремі рядки
let chosen = null, netFrame = 0, loadedAt = null;

const TYPE = { Document: 'документ', Stylesheet: 'стилі', Image: 'зображення', Media: 'медіа', Font: 'шрифт', Script: 'скрипт', XHR: 'xhr', Fetch: 'fetch', WebSocket: 'вебсокет', Ping: 'ping', Manifest: 'маніфест' };

on('Network.requestWillBeSent', e => {
  const previous = requests.get(e.requestId);
  if (e.redirectResponse && previous) {
    Object.assign(previous, { response: e.redirectResponse, status: e.redirectResponse.status, end: e.timestamp, redirected: true });
    requests.delete(e.requestId); requests.set(e.requestId + '#' + requests.size, previous);
  }
  requests.set(e.requestId, { id: e.requestId, request: e.request, type: e.type ?? 'Other', start: e.timestamp, wall: e.wallTime, initiator: e.initiator });
  drawNetSoon();
});
on('Network.responseReceived', e => {
  const r = requests.get(e.requestId);
  if (r) { r.response = e.response; r.status = e.response.status; r.type = e.type; r.first = e.timestamp; drawNetSoon(); }
});
on('Network.loadingFinished', e => {
  const r = requests.get(e.requestId);
  if (r) { r.end = e.timestamp; r.size = e.encodedDataLength; drawNetSoon(); }
});
on('Network.loadingFailed', e => {
  const r = requests.get(e.requestId);
  if (r) { r.end = e.timestamp; r.failed = e.canceled ? 'скасовано' : e.blockedReason ? 'заблоковано' : e.errorText; drawNetSoon(); }
});
on('Page.frameNavigated', ({ frame }) => {
  if (frame.parentId) return;
  loadedAt = null;
  if (!$('keepNet').checked) for (const [key, r] of requests) if (r.start < (mainStart(frame.loaderId) ?? 0)) requests.delete(key);
  if (chosen && ![...requests.values()].includes(chosen)) closeRequest();
  drawNetSoon();
});
// Запит самого документа має той самий ідентифікатор, що й завантажувач сторінки
const mainStart = loaderId => requests.get(loaderId)?.start;
on('Page.loadEventFired', ({ timestamp }) => { loadedAt = timestamp; drawNetSoon(); });

function drawNetSoon() { if (panel === 'network' && !netFrame) netFrame = requestAnimationFrame(() => { netFrame = 0; drawNet(); }); }
function drawNet() {
  const text = $('netFilter').value.trim().toLowerCase(), types = $('netType').value.split(',').filter(Boolean);
  const all = [...requests.values()], list = all.filter(r => r.request.url.toLowerCase().includes(text) && (!types.length || types.includes(r.type)));
  const start = Math.min(...all.map(r => r.start)), end = Math.max(...all.map(r => r.end ?? r.first ?? r.start), start + .001);
  for (const r of list.slice(0, 1500)) {
    if (!r.row) {
      r.cells = Array.from({ length: 6 }, () => el('td')); r.bar = el('i');
      r.row = el('tr', {}, ...r.cells, el('td', { className: 'wide' }, el('div', {}, r.bar)));
      r.row.addEventListener('click', () => openRequest(r));
      r.cells[0].textContent = shortName(r.request.url); r.cells[0].title = r.request.url;
      r.cells[2].textContent = r.request.method;
    }
    const cached = r.response?.fromDiskCache || r.response?.fromServiceWorker || (r.size === 0 && r.status === 200); // з пам'яті рушій віддає 0 байтів
    r.cells[1].textContent = r.failed ?? r.status ?? 'очікує';
    r.cells[3].textContent = TYPE[r.type] ?? 'інше';
    r.cells[4].textContent = cached ? 'з кешу' : bytes(r.size);
    r.cells[5].textContent = r.end ? duration((r.end - r.start) * 1000) : '';
    r.row.className = (r.failed || r.status >= 400 ? 'failed' : '') + (r === chosen ? ' selected' : '');
    r.bar.style.left = (r.start - start) / (end - start) * 100 + '%';
    r.bar.style.width = ((r.end ?? end) - r.start) / (end - start) * 100 + '%';
  }
  $('requests').tBodies[0].replaceChildren(...list.slice(0, 1500).map(r => r.row));
  $('requests').hidden = !list.length;
  $('netEmpty').textContent = list.length ? '' : all.length ? 'Немає запитів, що відповідають фільтру.' : 'Запити записуються, поки інструменти відкрито. Оновіть сторінку (Ctrl+R), щоб побачити все завантаження.';
  $('netTotal').textContent = all.length ? `Запитів: ${all.length}, передано ${bytes(all.reduce((s, r) => s + (r.size ?? 0), 0))}` + (loadedAt ? `, сторінка завантажилася за ${duration((loadedAt - start) * 1000)}` : '') : '';
}
panels.network = drawNet;
$('netFilter').addEventListener('input', debounce(drawNet)); $('netType').addEventListener('change', drawNet);
$('clearNet').addEventListener('click', () => { requests.clear(); closeRequest(); drawNet(); });
$('noCache').addEventListener('change', e => cdp('Network.setCacheDisabled', { cacheDisabled: e.target.checked }));
const SPEED = { '': [0, -1, -1], fast: [60, 1125000, 187500], slow: [400, 50000, 50000], off: [0, 0, 0] };
$('netSpeed').addEventListener('change', e => {
  const [latency, downloadThroughput, uploadThroughput] = SPEED[e.target.value];
  cdp('Network.emulateNetworkConditions', { offline: e.target.value === 'off', latency, downloadThroughput, uploadThroughput });
});

function closeRequest() { chosen?.row?.classList.remove('selected'); chosen = null; $('request').hidden = true; }
const pairs = object => el('dl', { className: 'pairs code' }, ...Object.entries(object).flatMap(([k, v]) => [el('dt', { textContent: k }), el('dd', { textContent: v })]));
const group = title => el('h3', { className: 'group', textContent: title });

function openRequest(r, view = 'headers') {
  chosen?.row?.classList.remove('selected'); chosen = r; r.row.classList.add('selected');
  const body = el('div', { className: 'scroll' }), bar = el('div', { className: 'tools' });
  const views = { headers: ['Заголовки', headersView], response: ['Відповідь', responseView], timing: ['Час', timingView] };
  for (const [key, [title]] of Object.entries(views)) {
    const b = el('button', { textContent: title, className: key === view ? 'on' : '' });
    b.addEventListener('click', () => openRequest(r, key)); bar.append(b);
  }
  const curl = el('button', { textContent: 'Копіювати як cURL' }), close = el('button', { textContent: '✕', title: 'Закрити' });
  curl.addEventListener('click', async () => { await copy(toCurl(r.request)); curl.textContent = 'Скопійовано'; setTimeout(() => { curl.textContent = 'Копіювати як cURL'; }, 1500); });
  close.addEventListener('click', closeRequest); bar.append(curl, close);
  $('request').replaceChildren(bar, body); $('request').hidden = false;
  views[view][1](r, body);
}
function headersView(r, body) {
  const main = { 'Адреса': r.request.url, 'Метод': r.request.method, 'Стан': r.failed ?? (r.status ? `${r.status} ${r.response.statusText}` : 'очікує') };
  if (r.response) Object.assign(main, { 'Сервер': r.response.remoteIPAddress ? `${r.response.remoteIPAddress}:${r.response.remotePort}` : '—', 'Протокол': r.response.protocol ?? '—', 'Тип вмісту': r.response.mimeType });
  body.append(group('Загальне'), pairs(main));
  if (r.response) body.append(group('Заголовки відповіді'), pairs(r.response.headers));
  body.append(group('Заголовки запиту'), pairs(r.request.headers));
  if (r.request.postData) body.append(group('Надіслані дані'), el('pre', { className: 'body', textContent: pretty(r.request.postData) }));
}
function pretty(text) { try { return JSON.stringify(JSON.parse(text), null, 2); } catch { return text; } }
async function responseView(r, body) {
  const data = r.redirected ? null : await quiet(cdp('Network.getResponseBody', { requestId: r.id }));
  if (chosen !== r) return;
  if (!data || (!data.body && !data.base64Encoded)) { body.append(el('p', { className: 'empty', textContent: r.end ? 'Відповідь порожня або вже недоступна.' : 'Відповідь ще завантажується.' })); return; }
  const mime = r.response.mimeType;
  if (data.base64Encoded && /^image\//.test(mime)) body.append(el('img', { src: `data:${mime};base64,${data.body}`, alt: '' }));
  else if (data.base64Encoded) body.append(el('p', { className: 'empty', textContent: `Двійкові дані, ${bytes(data.body.length * .75)}.` }));
  else {
    const text = pretty(data.body);
    body.append(el('pre', { className: 'body', textContent: text.slice(0, 400000) }));
    if (text.length > 400000) body.append(el('p', { className: 'empty', textContent: 'Показано перші 400 тисяч символів.' }));
  }
}
function timingView(r, body) {
  const t = r.response?.timing, rows = {};
  const add = (name, from, to) => { if (from >= 0 && to >= from) rows[name] = duration(to - from); };
  if (t) {
    add('Пошук адреси (DNS)', t.dnsStart, t.dnsEnd); add("З'єднання", t.connectStart, t.connectEnd); add('Захист (TLS)', t.sslStart, t.sslEnd);
    add('Надсилання', t.sendStart, t.sendEnd); add('Очікування відповіді', t.sendEnd, t.receiveHeadersEnd);
    if (r.end) add('Завантаження', t.requestTime * 1000 + t.receiveHeadersEnd, r.end * 1000);
  }
  if (r.end) rows['Усього'] = duration((r.end - r.start) * 1000);
  body.append(Object.keys(rows).length ? pairs(rows) : el('p', { className: 'empty', textContent: 'Для цього запиту немає даних про час.' }));
  const frame = r.initiator?.stack?.callFrames[0], url = frame?.url ?? r.initiator?.url;
  if (url) {
    const line = frame?.lineNumber ?? r.initiator.lineNumber ?? 0, a = el('button', { textContent: `${shortName(url)}:${line + 1}` });
    a.addEventListener('click', () => openSource(url, line)); body.append(group('Звідки надіслано'), a);
  }
}
