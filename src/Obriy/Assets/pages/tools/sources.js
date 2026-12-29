// Файли сторінки, перегляд коду й налагоджувач.
const LINE = 18, files = new Map(), breakpoints = new Map(); // «url:рядок» → id точки зупину
let file = null, lines = [], hit = -1, paused = null, frameAt = 0, debugging = null;

/** Налагоджувач вмикаємо лише тоді, коли відкрито «Код», щоб не сповільнювати сторінку. */
function startDebugger() { return debugging ??= cdp('Debugger.enable').then(() => cdp('Debugger.setPauseOnExceptions', { state: 'none' })); }
panels.sources = async () => { await startDebugger(); drawFiles(); drawCode(); drawDebug(); };

on('Debugger.scriptParsed', s => { if (s.url && !s.url.startsWith('extensions::')) { files.set(s.url, { url: s.url, scriptId: s.scriptId }); drawFilesSoon(); } });
on('CSS.styleSheetAdded', ({ header }) => { if (header.sourceURL && !header.isInline) { files.set(header.sourceURL, { url: header.sourceURL, styleSheetId: header.styleSheetId }); drawFilesSoon(); } });
on('Page.frameNavigated', ({ frame }) => { if (!frame.parentId) { files.clear(); file = null; lines = []; $('fileName').textContent = 'Виберіть файл ліворуч'; drawCode(); drawFilesSoon(); } });

function drawFiles() {
  const text = $('fileFilter').value.trim().toLowerCase(), groups = new Map();
  for (const f of files.values()) {
    if (!f.url.toLowerCase().includes(text)) continue;
    let place = 'Інше'; try { place = new URL(f.url).host || 'Локальні'; } catch { }
    if (!groups.has(place)) groups.set(place, []);
    groups.get(place).push(f);
  }
  $('files').replaceChildren(...[...groups].flatMap(([place, list]) => [group(place), ...list.sort((a, b) => shortName(a.url).localeCompare(shortName(b.url))).map(f => {
    const b = el('button', { textContent: shortName(f.url), title: f.url, className: file?.url === f.url ? 'on' : '' });
    b.addEventListener('click', () => openFile(f));
    return b;
  })]));
  if (!groups.size) $('files').append(el('p', { className: 'empty', textContent: text ? 'Нічого не знайдено.' : 'На сторінці немає окремих файлів коду.' }));
}
const drawFilesSoon = debounce(() => { if (panel === 'sources') drawFiles(); });
$('fileFilter').addEventListener('input', drawFilesSoon);

async function openFile(f, line = 0) {
  if (file?.url !== f.url || file.scriptId !== f.scriptId) {
    const source = f.styleSheetId ? (await cdp('CSS.getStyleSheetText', { styleSheetId: f.styleSheetId })).text
      : f.text ?? (await cdp('Debugger.getScriptSource', { scriptId: f.scriptId })).scriptSource;
    file = f; lines = source.split(/\r\n|\r|\n/);
  }
  hit = line;
  $('fileName').textContent = shortName(f.url); $('fileName').title = f.url;
  const code = $('code');
  code.scrollTop = Math.max(0, line * LINE - code.clientHeight / 3);
  drawFiles(); drawCode();
}
/** Відкриває рядок файла з консолі, мережі чи стеку викликів. */
async function openSource(url, line = 0) {
  if (!url) return;
  show('sources'); await startDebugger();
  let f = files.get(url);
  if (!f) { // код усередині самого документа
    const { frameTree } = await cdp('Page.getResourceTree');
    const r = await quiet(cdp('Page.getResourceContent', { frameId: frameTree.frame.id, url }));
    if (!r) { status('Цей файл недоступний.'); return; }
    f = { url, text: r.base64Encoded ? atob(r.content) : r.content };
  }
  await openFile(f, line);
}

// Малюємо лише видимі рядки, тому великі файли не гальмують
const inside = el('div', { className: 'lines' }), space = el('div');
$('code').append(space, inside);
$('code').addEventListener('scroll', () => requestAnimationFrame(drawCode));
addEventListener('resize', () => requestAnimationFrame(drawCode));
function drawCode() {
  const code = $('code'), first = Math.max(0, Math.floor(code.scrollTop / LINE) - 10), last = Math.min(lines.length, first + Math.ceil(code.clientHeight / LINE) + 20);
  space.style.height = lines.length * LINE + 'px';
  inside.style.transform = `translateY(${first * LINE}px)`;
  const now = paused && fileOfFrame()?.url === file?.url ? paused.callFrames[frameAt].location.lineNumber : -1;
  const rows = [];
  for (let i = first; i < last; i++) {
    const number = el('i', { textContent: i + 1 }), text = el('span'), row = el('div', { className: 'line' }, number, text);
    if (breakpoints.has(`${file.url}:${i}`)) row.classList.add('stop');
    if (i === now) row.classList.add('now'); else if (i === hit && hit > 0) row.classList.add('hit');
    if (file.scriptId) { number.title = 'Поставити або прибрати точку зупину'; number.addEventListener('click', () => toggleBreakpoint(i)); }
    for (const [kind, part] of highlight(lines[i].slice(0, 3000))) text.append(kind ? span(kind, part) : part);
    if (lines[i].length > 3000) text.append(span('c', ` … ще ${lines[i].length - 3000} символів`));
    rows.push(row);
  }
  inside.replaceChildren(...rows);
}
$('fileSearch').addEventListener('keydown', e => {
  const text = e.target.value.toLowerCase();
  if (e.key !== 'Enter' || !text || !lines.length) return;
  for (let k = 1; k <= lines.length; k++) {
    const i = (hit + (e.shiftKey ? -k : k) + lines.length * 2) % lines.length;
    if (lines[i].toLowerCase().includes(text)) { hit = i; $('code').scrollTop = Math.max(0, i * LINE - $('code').clientHeight / 3); drawCode(); return; }
  }
  status('У цьому файлі немає такого тексту.');
});

async function toggleBreakpoint(line) {
  const key = `${file.url}:${line}`, url = file.url;
  if (breakpoints.has(key)) { await cdp('Debugger.removeBreakpoint', { breakpointId: breakpoints.get(key) }); breakpoints.delete(key); }
  else {
    const r = await cdp('Debugger.setBreakpointByUrl', { url, lineNumber: line });
    breakpoints.set(`${url}:${r.locations[0]?.lineNumber ?? line}`, r.breakpointId); // рушій може зсунути точку до найближчого коду
  }
  drawCode(); drawDebug();
}

const urlOf = frame => frame.url || [...files.values()].find(f => f.scriptId === frame.location.scriptId)?.url || '';
const fileOfFrame = () => paused && { url: urlOf(paused.callFrames[frameAt]) };
const pausedFrame = () => paused?.callFrames[frameAt]?.callFrameId;
on('Debugger.paused', async p => {
  paused = p; frameAt = 0;
  quiet(cdp('Overlay.setPausedInDebuggerMessage', { message: 'Призупинено інструментами Обрію' }));
  show('sources'); await showFrame(0);
});
on('Debugger.resumed', () => { paused = null; quiet(cdp('Overlay.setPausedInDebuggerMessage')); drawDebug(); drawCode(); });
async function showFrame(i) {
  frameAt = i;
  const frame = paused.callFrames[i], url = urlOf(frame);
  drawDebug();
  await openFile(files.get(url)?.scriptId === frame.location.scriptId ? files.get(url) : { url: url || '(без назви)', scriptId: frame.location.scriptId }, frame.location.lineNumber);
}
$('steps').addEventListener('click', e => {
  const step = e.target.dataset.step;
  if (step) cdp(!paused && step === 'resume' ? 'Debugger.pause' : 'Debugger.' + step);
});
const SCOPE = { global: 'Глобальні', local: 'Локальні', closure: 'Замикання', block: 'Блок', script: 'Скрипт', catch: 'Помилка', module: 'Модуль', with: 'with', eval: 'eval' };
let onErrors = false;
function drawDebug() {
  for (const b of $('steps').children) b.disabled = !paused && b.dataset.step !== 'resume';
  $('steps').firstElementChild.textContent = paused ? 'Продовжити' : 'Призупинити';
  const check = el('input', { type: 'checkbox', checked: onErrors });
  check.addEventListener('change', () => { onErrors = check.checked; cdp('Debugger.setPauseOnExceptions', { state: onErrors ? 'uncaught' : 'none' }); });
  const out = [el('label', {}, check, 'Зупинятися на необроблених помилках')];
  if (paused) {
    const why = { exception: 'помилка', promiseRejection: 'відхилена обіцянка', debuggerStatement: 'інструкція debugger' }[paused.reason] ?? (paused.hitBreakpoints?.length ? 'точка зупину' : 'крок');
    out.push(group(`Призупинено: ${why}`));
    if (paused.data?.description) out.push(el('div', { className: 'scope d' }, paused.data.description.split('\n')[0]));
    out.push(group('Стек викликів'), ...paused.callFrames.map((f, i) => {
      const b = el('button', { className: 'frame' + (i === frameAt ? ' on' : '') }, f.functionName || '(анонімна)', el('small', { textContent: urlOf(f) ? `${shortName(urlOf(f))}:${f.location.lineNumber + 1}` : 'без файла' }));
      b.addEventListener('click', () => showFrame(i));
      return b;
    }), group('Змінні'));
    for (const s of paused.callFrames[frameAt].scopeChain) {
      const view = tree(SCOPE[s.type] ?? s.type, body => properties(s.object.objectId, body));
      if (s.type === 'local' || s.type === 'block') view.firstChild.click();
      out.push(el('div', { className: 'scope' }, view));
    }
  }
  out.push(group('Точки зупину'));
  for (const [key, id] of breakpoints) {
    const at = key.lastIndexOf(':'), url = key.slice(0, at), line = +key.slice(at + 1);
    const go = el('button', { textContent: `${shortName(url)}:${line + 1}` }), drop = el('button', { textContent: 'Прибрати' });
    go.addEventListener('click', () => openSource(url, line));
    drop.addEventListener('click', async () => { await cdp('Debugger.removeBreakpoint', { breakpointId: id }); breakpoints.delete(key); drawDebug(); drawCode(); });
    out.push(el('div', { className: 'scope' }, go, drop));
  }
  if (!breakpoints.size) out.push(el('p', { className: 'empty', textContent: 'Натисніть номер рядка, щоб зупинити скрипт на ньому.' }));
  $('debug').replaceChildren(...out);
}
addEventListener('keydown', e => {
  if (!paused) return;
  const step = { F8: 'resume', F10: 'stepOver', F11: e.shiftKey ? 'stepOut' : 'stepInto' }[e.key];
  if (step) { e.preventDefault(); cdp('Debugger.' + step); }
});
