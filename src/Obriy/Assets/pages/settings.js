const fields = document.querySelectorAll('[data-key]');
for (const field of fields)
  field.addEventListener('change', () =>
    send('set', { key: field.dataset.key, value: field.type === 'checkbox' ? String(field.checked) : field.value }));
for (const id of ['clearHistory', 'clearSiteData', 'clearPasswords'])
  confirmButton($(id), () => send(id));

onData((data, notice) => {
  for (const field of fields) {
    const value = data.settings[field.dataset.key];
    if (field.type === 'checkbox') field.checked = value; else field.value = value;
  }
  $('notice').textContent = notice || '';
  $('about').textContent = `Обрій ${data.version}, рушій Chromium ${data.engineVersion}`;
});
send('get');
