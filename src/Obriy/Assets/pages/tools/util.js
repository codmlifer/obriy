// Чисті функції без звертання до сторінки — їх перевіряють тести в tests/pages.
const bytes = n => {
  if (!(n >= 0)) return '';
  const units = ['Б', 'КБ', 'МБ', 'ГБ'];
  let i = 0;
  while (n >= 1024 && i < 3) { n /= 1024; i++; }
  return (i ? n.toFixed(1).replace('.', ',').replace(',0', '') : Math.round(n)) + ' ' + units[i];
};
const duration = ms => !(ms >= 0) ? '' : ms < 1000 ? Math.round(ms) + ' мс' : (ms / 1000).toFixed(2).replace('.', ',') + ' с';

/** Назва ресурсу для списків: останній відрізок шляху з параметрами. */
function shortName(url) {
  if (url.startsWith('data:')) return url.slice(0, 40);
  try {
    const u = new URL(url), last = u.pathname.split('/').filter(Boolean).pop();
    return (last ?? u.host) + u.search;
  } catch { return url; }
}

const shellQuote = text => "'" + String(text).replaceAll("'", "'\\''") + "'";

/** Команда curl для bash; усі значення екрановано, тож їх безпечно вставляти в термінал. */
function toCurl(request) {
  const parts = ['curl ' + shellQuote(request.url)];
  if (request.method !== 'GET') parts.push('-X ' + shellQuote(request.method));
  for (const [name, value] of Object.entries(request.headers))
    if (!name.startsWith(':')) parts.push('-H ' + shellQuote(name + ': ' + value));
  if (request.postData) parts.push('--data-raw ' + shellQuote(request.postData));
  return parts.join(' \\\n  ');
}

/** Текст блоку стилів із властивостей; вимкнені лишаються коментарями, щоб їх можна було повернути. */
const styleText = props => props.filter(p => p.name.trim()).map(p => {
  const text = `${p.name}: ${p.value}${p.important && !/!important/i.test(p.value) ? ' !important' : ''};`;
  return p.disabled ? `/* ${text} */` : text;
}).join(' ');

/** Властивості, які перекрито сильнішим правилом. Правила йдуть від найсильнішого до найслабшого. */
function overridden(rules) {
  const winners = new Map(), lost = new Set();
  for (const rule of rules) {
    for (const p of [...rule].reverse()) {
      if (p.disabled || p.parsedOk === false) continue;
      const winner = winners.get(p.name);
      if (!winner) winners.set(p.name, p);
      else if (p.important && !winner.important) { lost.add(winner); winners.set(p.name, p); }
      else lost.add(p);
    }
  }
  return lost;
}

const KEYWORDS = new Set(('async await break case catch class const continue debugger default delete do else export extends false finally for from '
  + 'function get if import in instanceof let new null of return set static super switch this throw true try typeof undefined var void while with yield').split(' '));
/** Розбиває рядок коду на частини [клас, текст] для підсвічування. */
function highlight(line) {
  const out = [], pattern = /(\/\/.*|\/\*.*?(?:\*\/|$))|("(?:[^"\\]|\\.)*"?|'(?:[^'\\]|\\.)*'?|`(?:[^`\\]|\\.)*`?)|(#[\da-f]{3,8}\b|\b\d[\w.]*)|([A-Za-z_$][\w$]*)/gi;
  let last = 0;
  for (const m of line.matchAll(pattern)) {
    const kind = m[1] ? 'c' : m[2] ? 's' : m[3] ? 'd' : KEYWORDS.has(m[4]) ? 'k' : '';
    if (!kind) continue;
    if (m.index > last) out.push(['', line.slice(last, m.index)]);
    out.push([kind, m[0]]);
    last = m.index + m[0].length;
  }
  if (last < line.length) out.push(['', line.slice(last)]);
  return out;
}
if (typeof module !== 'undefined') module.exports = { bytes, duration, shortName, toCurl, styleText, overridden, highlight };
