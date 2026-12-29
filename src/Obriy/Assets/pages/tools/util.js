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
/** Ширини з медіазапитів, на яких змінюється розмітка, за зростанням. */
function breakpointsOf(queries) {
  const found = new Set();
  for (const text of queries)
    for (const m of text.matchAll(/(?:(min|max)-width\s*:\s*|width\s*([<>])=?\s*)([\d.]+)(px|r?em)|([\d.]+)(px|r?em)(?=\s*[<>]=?\s*width)/g)) {
      const px = Math.floor((m[3] ?? m[5]) * ((m[4] ?? m[6]) === 'px' ? 1 : 16));
      if (px >= 50 && px <= 7680) found.add(px);
    }
  return [...found].sort((a, b) => a - b);
}

/** Як пристрій називає себе сайтам. Порожня назва повертає справжню. */
function deviceAgent(device, own) {
  const version = own.match(/Chrome\/(\d+)/)?.[1] ?? '140';
  if (device.system === 'ios') return { userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Mobile/15E148 Safari/604.1', platform: 'iPhone' };
  if (device.system === 'ipad') return { userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Safari/605.1.15', platform: 'MacIntel' };
  if (!device.system) return { userAgent: '' };
  const phone = device.system === 'android';
  return { userAgent: `Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/${version}.0.0.0 ${phone ? 'Mobile ' : ''}Safari/537.36`, platform: 'Linux armv81',
    userAgentMetadata: { brands: [{ brand: 'Chromium', version }], platform: 'Android', platformVersion: '15.0.0', architecture: '', model: device.name.match(/^[\x20-\x7e]*/)[0].replace(/[\s,]+$/, ''), mobile: phone } };
}
if (typeof module !== 'undefined') module.exports = { breakpointsOf, deviceAgent, bytes, duration, shortName, toCurl, styleText, overridden, highlight };
