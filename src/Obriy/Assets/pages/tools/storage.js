// Cookie, localStorage і sessionStorage поточної сторінки.
const STORES = { cookies: 'Cookie', localStorage: 'Локальне сховище', sessionStorage: 'Сховище сеансу' };
let store = 'cookies', rowsNow = [];
const arg = JSON.stringify;

for (const [key, title] of Object.entries(STORES)) {
  const b = el('button', { textContent: title });
  b.dataset.store = key;
  b.addEventListener('click', () => { store = key; loadStore(); });
  $('stores').append(b);
}
async function loadStore() {
  for (const b of $('stores').children) b.classList.toggle('on', b.dataset.store === store);
  const now = store;
  let rows;
  if (now === 'cookies') rows = (await cdp('Network.getCookies')).cookies.map(c => ({ name: c.name, value: c.value, cookie: c }));
  else rows = (await quiet(evaluate(`Object.entries(${now})`)) ?? []).map(([name, value]) => ({ name, value }));
  if (now !== store) return;
  rowsNow = rows.sort((a, b) => a.name.localeCompare(b.name));
  drawStore();
}
function drawStore() {
  const text = $('storeFilter').value.trim().toLowerCase(), cookies = store === 'cookies';
  const list = rowsNow.filter(r => (r.name + r.value).toLowerCase().includes(text));
  $('entries').tHead.replaceChildren(el('tr', {}, ...(cookies ? ['Назва', 'Значення', 'Домен', 'Шлях', 'Діє до', 'Захист', ''] : ['Ключ', 'Значення', 'Розмір', '']).map(t => el('th', { textContent: t }))));
  $('entries').tBodies[0].replaceChildren(...list.map(r => {
    const value = el('span', { textContent: r.value || '(порожньо)' }), cell = el('td', { title: r.value }, value), c = r.cookie;
    cell.addEventListener('dblclick', () => { if (value.isConnected) editInline(value, r.value, v => saveItem(r, v)); });
    const drop = el('button', { textContent: 'Видалити' });
    drop.addEventListener('click', () => removeItem(r));
    const rest = cookies ? [c.domain, c.path, c.session ? 'кінця сеансу' : new Date(c.expires * 1000).toLocaleString('uk', { dateStyle: 'short', timeStyle: 'short' }), [c.secure && 'Secure', c.httpOnly && 'HttpOnly', c.sameSite].filter(Boolean).join(', ')]
      : [bytes(new Blob([r.name, r.value]).size)];
    return el('tr', {}, el('td', { textContent: r.name, title: r.name }), cell, ...rest.map(t => el('td', { textContent: t })), el('td', {}, drop));
  }));
  $('entries').hidden = !list.length;
  $('storeEmpty').textContent = list.length ? '' : rowsNow.length ? 'Немає записів, що відповідають фільтру.' : 'Тут порожньо. Натисніть «Додати», щоб створити запис.';
}
async function saveItem(r, value) {
  if (r.cookie) {
    const c = r.cookie, p = { name: c.name, value, domain: c.domain, path: c.path, secure: c.secure, httpOnly: c.httpOnly };
    // cookie лише для одного хоста не має крапки на початку домену, тож задаємо її адресою
    if (!c.domain.startsWith('.')) { delete p.domain; p.url = `${c.secure ? 'https' : 'http'}://${c.domain}${c.path}`; }
    if (c.sameSite) p.sameSite = c.sameSite;
    if (!c.session) p.expires = c.expires;
    const { success } = await cdp('Network.setCookie', p);
    if (success === false) status('Рушій відхилив це значення cookie.');
  } else await evaluate(`${store}.setItem(${arg(r.name)},${arg(value)})`);
  await loadStore();
}
async function removeItem(r) {
  if (r.cookie) await cdp('Network.deleteCookies', { name: r.name, domain: r.cookie.domain, path: r.cookie.path });
  else await evaluate(`${store}.removeItem(${arg(r.name)})`);
  await loadStore();
}
$('storeAdd').addEventListener('click', () => {
  const name = el('input', { placeholder: store === 'cookies' ? 'Назва' : 'Ключ' }), value = el('input', { placeholder: 'Значення' }), save = el('button', { textContent: 'Зберегти' });
  const row = el('tr', {}, el('td', {}, name), el('td', {}, value), el('td', {}, save));
  const done = async () => {
    if (!name.value.trim()) { name.focus(); return; }
    if (store === 'cookies') {
      const { success } = await cdp('Network.setCookie', { name: name.value.trim(), value: value.value, url: await evaluate('location.href') });
      if (success === false) status('Рушій відхилив цей cookie.');
      await loadStore();
    } else await saveItem({ name: name.value }, value.value);
  };
  save.addEventListener('click', done);
  row.addEventListener('keydown', e => { if (e.key === 'Enter' && e.target !== save) done(); if (e.key === 'Escape') drawStore(); });
  $('entries').hidden = false; $('storeEmpty').textContent = '';
  $('entries').tBodies[0].prepend(row); name.focus();
});
confirmButton($('storeClear'), async () => {
  if (store === 'cookies') for (const r of rowsNow) await cdp('Network.deleteCookies', { name: r.name, domain: r.cookie.domain, path: r.cookie.path });
  else await evaluate(`${store}.clear()`);
  await loadStore();
});
$('storeReload').addEventListener('click', loadStore);
$('storeFilter').addEventListener('input', debounce(drawStore));
panels.storage = loadStore;
on('Page.loadEventFired', () => { if (panel === 'storage') loadStore(); });
