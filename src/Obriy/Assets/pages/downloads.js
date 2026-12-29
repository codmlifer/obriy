const size = bytes => {
  const units = ['Б', 'КБ', 'МБ', 'ГБ'];
  let i = 0;
  while (bytes >= 1024 && i < units.length - 1) { bytes /= 1024; i++; }
  return bytes.toLocaleString('uk', { maximumFractionDigits: i ? 1 : 0 }) + ' ' + units[i];
};
$('clear').addEventListener('click', () => send('clearDownloads'));

let timer;
onData(items => {
  clearTimeout(timer);
  const list = $('list');
  list.replaceChildren();
  if (!items.length) list.append(el('p', { className: 'empty', textContent: 'Завантажень ще немає.' }));
  for (const d of items) {
    const state = d.state === 'active' ? size(d.received) + (d.total ? ' з ' + size(d.total) : '')
      : d.state === 'failed' ? 'Не завантажено'
      : d.exists ? size(d.received) : 'Файл видалено або переміщено';
    const row = el('div', { className: 'row' },
      el('a', { title: d.url }, el('b', { textContent: d.name }), el('small', { textContent: state })));
    if (d.state === 'done' && d.exists) {
      const show = el('button', { className: 'always', textContent: 'Показати в папці' });
      show.addEventListener('click', () => send('showDownload', { id: d.id }));
      row.append(show);
    }
    list.append(row);
  }
  if (items.some(d => d.state === 'active')) timer = setTimeout(() => send('get'), 1000);
});
send('get');
