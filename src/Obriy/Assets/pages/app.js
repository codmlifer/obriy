// Спільне для внутрішніх сторінок: зв'язок із браузером і побудова елементів без innerHTML.
const host = window.chrome.webview;
const send = (cmd, args = {}) => host.postMessage({ cmd, ...args });
const $ = id => document.getElementById(id);

function el(tag, props = {}, ...children) {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children);
  return node;
}

function link(url, title) {
  const a = el('a', { href: url, title: url }, el('b', { textContent: title || url }), el('small', { textContent: hostOf(url) }));
  a.addEventListener('click', e => {
    if (e.ctrlKey || e.shiftKey) return; // нова вкладка — звичайним шляхом
    e.preventDefault();
    send('open', { url });
  });
  if (!/^(https?|file):/i.test(url)) a.removeAttribute('href');
  return a;
}

function hostOf(url) {
  try { return new URL(url).hostname.replace(/^www\./, ''); } catch { return ''; }
}

// Небезпечна дія спрацьовує з другого натискання.
function confirmButton(button, action) {
  const label = button.textContent;
  let timer;
  button.addEventListener('click', () => {
    if (button.classList.contains('confirm')) {
      clearTimeout(timer);
      reset();
      action();
      return;
    }
    button.classList.add('confirm');
    button.textContent = 'Натисніть ще раз';
    timer = setTimeout(reset, 3500);
  });
  function reset() { button.classList.remove('confirm'); button.textContent = label; }
}

function onData(render) {
  host.addEventListener('message', e => { if ('data' in e.data) render(e.data.data, e.data.notice); });
}

// Стиль браузера. Останній запам'ятовуємо, щоб сторінка одразу відкривалася у своїх кольорах.
const lookHandlers = [];
let currentLook = null;
function applyLook(look) {
  currentLook = look;
  const p = look.palette, root = document.documentElement.style;
  const vars = { bg: p.surface, field: p.field, hover: p.hover, line: p.line, text: p.text, muted: p.muted, accent: p.accent, danger: p.danger, strip: p.strip };
  for (const [name, value] of Object.entries(vars)) root.setProperty('--' + name, value);
  root.colorScheme = parseInt(p.surface.slice(1, 3), 16) < 128 ? 'dark' : 'light';
  for (const handler of lookHandlers) handler(look);
}
function onLook(handler) {
  lookHandlers.push(handler);
  if (currentLook) handler(currentLook);
}
host.addEventListener('message', e => {
  if (!e.data.look) return;
  applyLook(e.data.look);
  localStorage.setItem('look', JSON.stringify(e.data.look));
});
try { const saved = JSON.parse(localStorage.getItem('look')); if (saved) applyLook(saved); } catch { }
