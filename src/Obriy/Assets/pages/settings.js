const fields = document.querySelectorAll('[data-key]');
for (const field of fields)
  field.addEventListener('change', () =>
    send('set', { key: field.dataset.key, value: field.type === 'checkbox' ? String(field.checked) : field.value }));
for (const id of ['clearHistory', 'clearSiteData', 'clearPasswords'])
  confirmButton($(id), () => send(id));

// Мініатюри стилів: краєвиди перед заходом сонця
const cards = {};
for (const [id, place] of Object.entries(PLACES)) {
  const canvas = el('canvas', { width: 420, height: 262 });
  const input = el('input', { type: 'radio', name: 'style', value: id });
  input.addEventListener('change', () => send('set', { key: 'style', value: id }));
  $('places').append(el('label', {}, input, canvas, el('span', { textContent: place.name })));
  drawScene(canvas.getContext('2d'), 420, 262, { place: id, date: new Date(2026, 8, 20, 18, 10), time: 12 });
  cards[id] = input;
}

let ready = false;
$('update').addEventListener('click', () => send(ready ? 'installUpdate' : 'checkUpdate'));
function showUpdate(u) {
  ready = u.state === 'Ready';
  $('update').textContent = ready ? 'Перезапустити й оновити' : 'Перевірити оновлення';
  $('update').disabled = u.state === 'Checking' || u.state === 'Downloading';
  $('updateState').textContent = {
    Idle: '', Checking: 'Шукаю нову версію…', Downloading: `Завантажую Обрій ${u.version}: ${u.percent}%`, Ready: `Обрій ${u.version} готовий до встановлення.`,
    Latest: 'У вас найновіша версія.', Failed: 'Не вдалося оновити. ' + u.error,
  }[u.state];
}
host.addEventListener('message', e => { if (e.data.update) showUpdate(e.data.update); });

let waiting;
function showAds(on, ads, allowed) {
  clearTimeout(waiting);
  if (on && !ads.rules && !ads.problem) waiting = setTimeout(() => send('get'), 2000);
  $('adsState').textContent = !on ? 'Вимкнено на всіх сайтах' : ads.problem && !ads.rules ? ads.problem : !ads.rules ? 'Завантажую списки фільтрів…'
    : `Списки EasyList та AdGuard Ukrainian від ${new Date(ads.updated).toLocaleDateString('uk')}, правил: ${ads.rules.toLocaleString('uk')}`;
  $('allowed').replaceChildren(...allowed.map(host => {
    const button = el('button', { textContent: 'Блокувати знову' });
    button.addEventListener('click', () => send('allowAds', { host }));
    return el('div', { className: 'found' }, el('span', { textContent: host }, el('small', { textContent: 'реклама дозволена' })), button);
  }));
}
function showImports(found) {
  $('imports').replaceChildren(...found.map(s => {
    const action = (title, what) => {
      const button = el('button', { textContent: title });
      button.addEventListener('click', () => { button.disabled = true; button.textContent = 'Переношу…'; send('import', { id: s.id, what }); });
      return button;
    };
    return el('div', { className: 'found' }, el('span', { textContent: s.browser }, el('small', { textContent: s.profile })), action('Перенести закладки', 'bookmarks'), action('Перенести історію', 'history'));
  }));
  if (!found.length) $('imports').append(el('p', { className: 'hint', textContent: 'Інших браузерів на цьому комп’ютері не знайдено.' }));
}

onData((data, notice) => {
  showAds(data.settings.blockAds, data.ads, data.settings.adsAllowedOn);
  showImports(data.imports);
  showUpdate(data.update);
  cards[data.settings.style].checked = true;
  for (const field of fields) {
    if (field === document.activeElement && field.type === 'text') continue; // не перебиваємо набране
    const value = data.settings[field.dataset.key];
    if (field.type === 'checkbox') field.checked = value; else field.value = value;
  }
  $('notice').textContent = notice || '';
  if (notice) $('notice').scrollIntoView({ block: 'center' });
  $('about').textContent = `Обрій ${data.version}, рушій Chromium ${data.engineVersion}`;
});
send('get');
