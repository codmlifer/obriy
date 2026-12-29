// Консоль: повідомлення сторінки, виконання команд, підказки.
const LEVEL = { error: 'error', assert: 'error', warning: 'warning', info: 'info', debug: 'info' };
const history_ = JSON.parse(localStorage.getItem('commands') ?? '[]');
let historyAt = history_.length, errorCount = 0, lastEntry = null;

function addEntry(kind, content, { level = '', source, key } = {}) {
  if (key && lastEntry?.key === key) { // однакові повідомлення поспіль лише рахуємо
    lastEntry.count.textContent = ++lastEntry.times; lastEntry.count.hidden = false;
    return;
  }
  const log = $('log'), atEnd = log.scrollHeight - log.scrollTop - log.clientHeight < 40;
  const count = el('span', { className: 'count', hidden: true });
  const row = el('div', { className: `entry ${kind}` }, count, el('div', {}, ...content));
  row.dataset.level = level;
  if (source?.url) {
    const a = el('a', { textContent: `${shortName(source.url)}:${source.line + 1}`, title: source.url });
    a.addEventListener('click', () => openSource(source.url, source.line));
    row.append(a);
  }
  if (kind === 'command' || kind === 'result') count.remove();
  lastEntry = { key, count, times: 1 };
  row.hidden = !visible(row);
  log.append(row);
  while (log.childElementCount > 1500) log.firstChild.remove();
  if (level === 'error') { $('errors').textContent = ++errorCount; $('errors').hidden = false; }
  if (atEnd || kind === 'command' || kind === 'result') log.scrollTop = log.scrollHeight;
}
const visible = row => (!$('logLevel').value || row.dataset.level === $('logLevel').value || /command|result/.test(row.className))
  && row.textContent.toLowerCase().includes($('logFilter').value.trim().toLowerCase());
const filterLog = () => { for (const row of $('log').children) row.hidden = !visible(row); };
$('logFilter').addEventListener('input', debounce(filterLog));
$('logLevel').addEventListener('change', filterLog);
function clearLog() { $('log').replaceChildren(); errorCount = 0; $('errors').hidden = true; lastEntry = null; }
$('clearLog').addEventListener('click', () => { clearLog(); quiet(cdp('Runtime.discardConsoleEntries')); });

/** Підстановки %s %d %o %c у першому аргументі, як у стандартній консолі; %c ігноруємо. */
function formatArgs(args) {
  const out = [], rest = [...args];
  if (rest[0]?.type === 'string' && /%[sdifoOc]/.test(rest[0].value) && rest.length > 1) {
    for (const part of rest.shift().value.split(/(%[sdifoOc%])/)) {
      if (part === '%%') out.push('%');
      else if (/^%[sdifoOc]$/.test(part) && rest.length) { const a = rest.shift(); if (part !== '%c') out.push(valueView(a, false)); }
      else out.push(part);
    }
    if (rest.length) out.push(' ');
  }
  rest.forEach((a, i) => { if (i) out.push(' '); out.push(valueView(a, false)); });
  return out;
}
const placeOf = trace => trace?.callFrames[0] ? { url: trace.callFrames[0].url, line: trace.callFrames[0].lineNumber } : undefined;
const stackView = trace => trace?.callFrames.length ? [document.createElement('br'), tree('Стек викликів', async body => {
  for (const f of trace.callFrames) {
    const a = el('button', { textContent: `${f.functionName || '(анонімна)'} — ${shortName(f.url)}:${f.lineNumber + 1}` });
    a.addEventListener('click', () => openSource(f.url, f.lineNumber));
    body.append(el('div', {}, a));
  }
})] : [];

on('Runtime.consoleAPICalled', ({ type, args, stackTrace }) => {
  if (type === 'clear') { clearLog(); return; }
  if (type === 'endGroup') return;
  const level = LEVEL[type] ?? 'info', simple = args.every(a => !a.objectId);
  if (type === 'table' && args[0]?.objectId) { tableEntry(args[0], placeOf(stackTrace)); return; }
  const content = formatArgs(args);
  if (type === 'assert') content.unshift('Умову не виконано: ');
  if (['error', 'assert', 'trace', 'warning'].includes(type)) content.push(...stackView(stackTrace));
  addEntry(level === 'info' ? 'message' : level, content, { level, source: placeOf(stackTrace),
    key: simple ? type + JSON.stringify(args.map(a => a.value ?? a.type)) + JSON.stringify(placeOf(stackTrace)) : null });
});
async function tableEntry(object, source) {
  const r = await cdp('Runtime.callFunctionOn', { objectId: object.objectId, returnByValue: true, functionDeclaration:
    `function(){return Object.entries(this).slice(0,200).map(([k,v])=>[k,v!==null&&typeof v==='object'?Object.fromEntries(Object.entries(v).map(([a,b])=>[a,String(b)])):{'Значення':String(v)}])}` });
  const rows = r.result.value ?? [], columns = [...new Set(rows.flatMap(([, v]) => Object.keys(v)))].slice(0, 20);
  addEntry('message', [el('table', {}, el('tr', {}, ...['№', ...columns].map(c => el('td', { className: 'c', textContent: c }))),
    ...rows.map(([k, v]) => el('tr', {}, el('td', { textContent: k }), ...columns.map(c => el('td', { textContent: v[c] ?? '' })))))], { level: 'info', source });
}
on('Runtime.exceptionThrown', ({ exceptionDetails: d }) => {
  const text = d.exception?.description ?? (d.exception && 'value' in d.exception ? `${d.text} ${d.exception.value}` : d.text);
  addEntry('error', [text], { level: 'error', key: 'x' + text + d.lineNumber, source: d.url ? { url: d.url, line: d.lineNumber } : placeOf(d.stackTrace) });
});
on('Log.entryAdded', ({ entry }) => {
  const level = LEVEL[entry.level] ?? 'info';
  addEntry(level === 'info' ? 'message' : level, [entry.text + (entry.source === 'network' && entry.url ? '\n' + entry.url : '')], { level, key: entry.text + entry.url,
    source: entry.source !== 'network' && entry.url ? { url: entry.url, line: entry.lineNumber ?? 0 } : undefined });
});
on('Runtime.executionContextsCleared', () => {
  if ($('keepLog').checked) addEntry('command', ['Сторінку оновлено або змінено']); else clearLog();
});

const input = $('input');
const fitInput = () => { input.style.height = 'auto'; input.style.height = input.scrollHeight + 2 + 'px'; };
async function run(code) {
  addEntry('command', [code]);
  history_.push(code); if (history_.length > 200) history_.shift();
  historyAt = history_.length; localStorage.setItem('commands', JSON.stringify(history_));
  const options = { expression: code, includeCommandLineAPI: true, generatePreview: true, objectGroup: 'console' };
  const frame = pausedFrame();
  const r = frame ? await cdp('Debugger.evaluateOnCallFrame', { ...options, callFrameId: frame }) : await cdp('Runtime.evaluate', { ...options, replMode: true, userGesture: true });
  if (r.exceptionDetails) addEntry('error', [r.exceptionDetails.exception?.description ?? r.exceptionDetails.text], { level: 'error' });
  else addEntry('result', [valueView(r.result)]);
}
input.addEventListener('keydown', e => {
  const hints = $('hints'), open = !hints.hidden;
  if (open && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
    e.preventDefault();
    const list = [...hints.children], at = list.findIndex(h => h.className === 'on');
    list[at].className = ''; const next = list[(at + (e.key === 'ArrowDown' ? 1 : -1) + list.length) % list.length];
    next.className = 'on'; next.scrollIntoView({ block: 'nearest' });
  } else if (open && e.key === 'Tab') { e.preventDefault(); takeHint(hints.querySelector('.on').textContent); }
  else if (open && e.key === 'Escape') hints.hidden = true;
  else if (e.key === 'Enter' && !e.shiftKey) {
    e.preventDefault(); hints.hidden = true; hintVersion++;
    const code = input.value.trim();
    input.value = ''; fitInput();
    if (code) run(code);
  } else if (e.key === 'ArrowUp' && !input.value.slice(0, input.selectionStart).includes('\n') && historyAt > 0) {
    e.preventDefault(); input.value = history_[--historyAt]; fitInput();
  } else if (e.key === 'ArrowDown' && !input.value.slice(input.selectionStart).includes('\n') && historyAt < history_.length) {
    e.preventDefault(); input.value = history_[++historyAt] ?? ''; fitInput();
  } else if (e.ctrlKey && e.code === 'KeyL') { e.preventDefault(); clearLog(); }
});
let hintVersion = 0, hintStart = 0;
function takeHint(name) {
  const end = input.selectionStart;
  input.setRangeText(name, hintStart, end, 'end');
  $('hints').hidden = true; input.focus();
}
const suggest = debounce(async () => {
  const version = ++hintVersion, before = input.value.slice(0, input.selectionStart);
  const m = before.match(/((?:[\w$]+\.)*)([\w$]*)$/);
  $('hints').hidden = true;
  if (!m[0] || (!m[1] && m[2].length < 2) || /^\d/.test(m[0])) return;
  // Лише читання: вирази з побічними діями рушій відхиляє
  const r = await quiet(cdp('Runtime.evaluate', { expression: m[1].slice(0, -1) || 'globalThis', throwOnSideEffect: true, includeCommandLineAPI: true, objectGroup: 'hints' }));
  if (!r || r.exceptionDetails) return;
  const target = r.result.objectId ? r.result : r.result.type === 'string' ? (await cdp('Runtime.evaluate', { expression: 'String.prototype', objectGroup: 'hints' })).result : null;
  if (!target?.objectId) return;
  const names = await quiet(cdp('Runtime.callFunctionOn', { objectId: target.objectId, returnByValue: true, arguments: [{ value: m[2].toLowerCase() }],
    functionDeclaration: 'function(p){const s=new Set();for(let o=this;o&&s.size<4000;o=Object.getPrototypeOf(o))for(const n of Object.getOwnPropertyNames(o))if(n.toLowerCase().startsWith(p)&&/^[A-Za-z_$][\\w$]*$/.test(n))s.add(n);return[...s].slice(0,60)}' }));
  quiet(cdp('Runtime.releaseObjectGroup', { objectGroup: 'hints' }));
  const list = names?.result.value?.filter(n => n !== m[2]);
  if (version !== hintVersion || !list?.length) return;
  hintStart = before.length - m[2].length;
  $('hints').replaceChildren(...list.map((name, i) => {
    const item = el('div', { textContent: name, className: i ? '' : 'on' });
    item.addEventListener('mousedown', e => { e.preventDefault(); takeHint(name); });
    return item;
  }));
  $('hints').hidden = false;
}, 90);
input.addEventListener('input', () => { fitInput(); hintVersion++; suggest(); });
input.addEventListener('blur', () => { $('hints').hidden = true; });
panels.console = () => input.focus();
