// Зв'язок із рушієм: cdp('Domain.method', {...}) повертає обіцянку, on('Domain.event', fn) підписує на подію.
const pending = new Map(), listeners = new Map();
let lastId = 0;

function cdp(method, params = {}) {
  return new Promise((resolve, reject) => {
    pending.set(++lastId, { resolve, reject, method });
    send('cdp', { id: lastId, method, params });
  });
}
const quiet = promise => promise.catch(() => null); // коли невдача очікувана: вузол зник, сторінка змінилася
function on(event, handler) {
  if (!listeners.has(event)) listeners.set(event, []);
  listeners.get(event).push(handler);
}
const commands = {};
host.addEventListener('message', ({ data }) => {
  if (data.id) {
    const waiter = pending.get(data.id);
    pending.delete(data.id);
    if (data.error) waiter?.reject(new Error(`${waiter.method}: ${data.error}`)); else waiter?.resolve(data.result);
  } else if (data.event) for (const handler of listeners.get(data.event) ?? []) handler(data.params);
  else if (data.cmd) commands[data.cmd]?.(data);
  if (data.dock) setDock(data.dock);
});

let statusTimer;
function status(text) {
  $('status').textContent = text; $('status').hidden = !text;
  clearTimeout(statusTimer);
  if (text) statusTimer = setTimeout(() => status(''), 7000);
}
addEventListener('unhandledrejection', e => { e.preventDefault(); status('Не вдалося виконати дію. ' + (e.reason?.message ?? e.reason)); });

// Панелі
const panels = {}; // назва → функція, що викликається під час відкриття
let panel = '';
function show(name) {
  panel = name;
  for (const section of document.querySelectorAll('main>section')) section.hidden = section.id !== name;
  for (const tab of $('tabs').children) tab.setAttribute('aria-selected', tab.dataset.panel === name);
  localStorage.setItem('panel', name);
  panels[name]?.();
}
$('tabs').addEventListener('click', e => { const tab = e.target.closest('[data-panel]'); if (tab) show(tab.dataset.panel); });
commands.show = data => show(data.panel);

let dockSide = 'bottom';
function setDock(side) {
  dockSide = side;
  $('dock').textContent = side === 'right' ? 'Униз' : 'Праворуч';
  $('dock').title = side === 'right' ? 'Поставити під сторінкою' : 'Поставити праворуч від сторінки';
}
$('dock').addEventListener('click', () => { setDock(dockSide === 'right' ? 'bottom' : 'right'); send('dock', { side: dockSide }); });
$('close').addEventListener('click', () => send('close'));
addEventListener('keydown', e => {
  if (e.ctrlKey && !e.shiftKey && e.code === 'KeyF') { // пошук усередині відкритої панелі
    const field = panel === 'sources' ? $('fileSearch') : document.querySelector(`#${panel} input[type=search]`);
    if (field) { e.preventDefault(); field.focus(); field.select(); }
  }
});

/** Виконує вираз на сторінці й повертає звичайне значення. */
async function evaluate(expression) {
  const r = await cdp('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
  if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text);
  return r.result.value;
}
const span = (kind, text) => el('span', { className: kind, textContent: text });
const debounce = (fn, ms = 120) => { let t; return () => { clearTimeout(t); t = setTimeout(fn, ms); }; };
async function copy(text) { await navigator.clipboard.writeText(text); }

/** Замінює елемент полем вводу; Enter або втрата фокуса зберігає, Esc скасовує. */
function editInline(node, value, save) {
  const input = el('input', { className: 'edit', value, spellcheck: false });
  input.style.width = Math.max(4, value.length + 2) + 'ch';
  input.addEventListener('input', () => { input.style.width = Math.max(4, input.value.length + 2) + 'ch'; });
  let done = false;
  const finish = keep => {
    if (done) return;
    done = true;
    input.replaceWith(node);
    if (keep && input.value !== value) save(input.value);
  };
  input.addEventListener('keydown', e => {
    e.stopPropagation();
    if (e.key === 'Enter' || e.key === 'Tab') { e.preventDefault(); finish(true); }
    if (e.key === 'Escape') finish(false);
  });
  input.addEventListener('blur', () => finish(true));
  node.replaceWith(input);
  input.focus(); input.select();
}
