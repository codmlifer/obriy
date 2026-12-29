const query = $('query');
let timer;
query.addEventListener('input', () => {
  clearTimeout(timer);
  timer = setTimeout(() => send('get', { query: query.value }), 150);
});
confirmButton($('clear'), () => send('clearHistory'));

onData(items => {
  const list = $('list');
  list.replaceChildren();
  if (!items.length) {
    list.append(el('p', { className: 'empty', textContent: query.value ? 'Нічого не знайдено.' : 'Тут з\'являться сторінки, які ви відвідали.' }));
    return;
  }
  let day = '';
  for (const item of items) {
    const date = new Date(item.visitedAt);
    const label = date.toLocaleDateString('uk', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
    if (label !== day) list.append(el('h2', { textContent: day = label }));
    const remove = el('button', { textContent: 'Видалити' });
    remove.addEventListener('click', () => send('removeHistory', { id: item.id, query: query.value }));
    list.append(el('div', { className: 'row' },
      el('time', { textContent: date.toLocaleTimeString('uk', { hour: '2-digit', minute: '2-digit' }) }),
      link(item.url, item.title), remove));
  }
});
send('get');
