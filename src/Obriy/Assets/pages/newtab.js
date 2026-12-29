const canvas = $('scene'), g = canvas.getContext('2d');
const still = matchMedia('(prefers-reduced-motion: reduce)');
const started = performance.now();
let look = null, wind = 0, gust = 0, side = 0, aim = 0, lastX = null, lastFrame = 0, w = 0, h = 0;

function draw() {
  if (!look || !w || !h) return; // згорнуте вікно не має розміру
  const now = new Date();
  const clock = now.toLocaleTimeString('uk', { hour: '2-digit', minute: '2-digit' });
  if ($('clock').textContent !== clock) $('clock').textContent = clock;
  // Приватне вікно завжди нічне
  const date = look.isPrivate ? new Date(now.getFullYear(), 0, 10, 0, 30) : now;
  g.setTransform(canvas.width / w, 0, 0, canvas.height / h, 0, 0);
  drawScene(g, w, h, { place: look.style, date, clock, wind, look: side, time: moving() ? (performance.now() - started) / 1000 + 40 : 40 });
}
const moving = () => look?.animate && !still.matches;

function frame(at) {
  requestAnimationFrame(frame);
  if (!moving() || document.hidden || at - lastFrame < 31) return;
  lastFrame = at;
  gust *= .95; wind += (gust - wind) * .1; side += (aim - side) * .05;
  draw();
}

function fit() {
  const scale = Math.min(devicePixelRatio, 1.5);
  w = innerWidth; h = innerHeight;
  if (!w || !h) return;
  canvas.width = w * scale; canvas.height = h * scale;
  draw();
}
addEventListener('resize', fit);
addEventListener('pointermove', e => { // рух миші здіймає вітер
  if (lastX !== null) gust = clamp(gust + (e.clientX - lastX) / w * 2.2, -1, 1);
  lastX = e.clientX; aim = e.clientX / w * 2 - 1;
});
setInterval(() => { if (!moving()) draw(); }, 5000);

$('search').addEventListener('submit', e => {
  e.preventDefault();
  const query = $('query').value.trim();
  if (query) send('search', { query });
});

onLook(value => { look = value; draw(); });
onData(data => {
  $('query').placeholder = `Шукати в ${data.engine} або ввести адресу`;
  $('sites').replaceChildren(...data.sites.map(site => el('a', { href: site.url, title: site.title || site.host },
    el('i', { textContent: site.host[0].toUpperCase() }), el('span', { textContent: site.host }))));
  $('hint').textContent = data.isPrivate
    ? 'Історія, cookie й дані форм зникнуть, коли ви закриєте всі приватні вікна. Завантажені файли залишаться.'
    : data.sites.length ? '' : 'Тут з\'являться сайти, які ви відвідуєте найчастіше.';
});
fit();
requestAnimationFrame(frame);
send('get');
