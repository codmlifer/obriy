onData(items => {
  const list = $('list');
  list.replaceChildren();
  if (!items.length) {
    list.append(el('p', { className: 'empty', textContent: 'Закладок ще немає. Натисніть зірочку в адресному рядку або Ctrl+D.' }));
    return;
  }
  for (const item of items) {
    const remove = el('button', { textContent: 'Видалити' });
    remove.addEventListener('click', () => send('removeBookmark', { url: item.url }));
    list.append(el('div', { className: 'row' }, link(item.url, item.title), remove));
  }
});
send('get');
