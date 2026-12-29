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

onData((data, notice) => {
  showUpdate(data.update);
  cards[data.settings.style].checked = true;
  for (const field of fields) {
    const value = data.settings[field.dataset.key];
    if (field.type === 'checkbox') field.checked = value; else field.value = value;
  }
  $('notice').textContent = notice || '';
  $('about').textContent = `Обрій ${data.version}, рушій Chromium ${data.engineVersion}`;
});
send('get');
