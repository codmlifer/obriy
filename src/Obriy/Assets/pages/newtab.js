function tick() {
  const now = new Date();
  $('clock').textContent = now.toLocaleTimeString('uk', { hour: '2-digit', minute: '2-digit' });
  const h = now.getHours();
  document.body.dataset.sky = h < 5 || h >= 21 ? 'night' : h < 8 ? 'dawn' : h < 17 ? 'day' : 'dusk';
}
tick();
setInterval(tick, 5000);

$('search').addEventListener('submit', e => {
  e.preventDefault();
  const query = $('query').value.trim();
  if (query) send('search', { query });
});

onData(data => {
  document.body.classList.toggle('private', data.isPrivate);
  $('query').placeholder = `Шукати в ${data.engine} або ввести адресу`;
  $('sites').replaceChildren(...data.sites.map(site => {
    const a = el('a', { href: site.url, title: site.title || site.host },
      el('i', { textContent: site.host[0].toUpperCase() }), el('span', { textContent: site.host }));
    return a;
  }));
  $('hint').textContent = data.isPrivate
    ? 'Історія, cookie й дані форм цього вікна зникнуть, коли ви закриєте всі приватні вікна. Завантажені файли залишаться.'
    : data.sites.length ? '' : 'Тут з\'являться сайти, які ви відвідуєте найчастіше.';
});
send('get');
