// Показує статтю, зібрану reader-extract.js. Дані прийшли із сайту, тому лише textContent і перевірені адреси.
const PAPERS = {
  own: ['Як у браузері', null], white: ['Біле', '#ffffff', '#1b1b1b', '#dcdcdc'], sepia: ['Папір', '#f3e7d0', '#3d2f1e', '#dbc9a6'],
  mist: ['Сірий туман', '#cfd6d8', '#1f2a2e', '#b2bcbf'], night: ['Ніч', '#000000', '#b9bdc2', '#2b2b2b'],
};
const view = { font: 'book', size: 20, width: '42', paper: 'own' };
try { Object.assign(view, JSON.parse(localStorage.getItem('reader'))); } catch { }

for (const [id, [title, color]] of Object.entries(PAPERS)) {
  const input = el('input', { type: 'radio', name: 'paper', value: id, title });
  input.setAttribute('aria-label', title);
  input.addEventListener('change', () => change({ paper: id }));
  const label = el('label', { title }, input);
  label.style.background = color || 'linear-gradient(135deg, var(--bg) 50%, var(--accent) 50%)';
  $('papers').append(label);
}
function change(values) {
  Object.assign(view, values);
  localStorage.setItem('reader', JSON.stringify(view));
  apply();
}
function apply() {
  const root = document.documentElement;
  const [, paper, ink, rule] = PAPERS[view.paper] || PAPERS.own;
  for (const [name, value] of Object.entries({ paper, ink, rule }))
    if (value) root.style.setProperty('--' + name, value); else root.style.removeProperty('--' + name);
  root.style.setProperty('--size', view.size + 'px');
  root.style.setProperty('--width', view.width);
  root.dataset.font = view.font;
  $('font').value = view.font;
  $('width').value = view.width;
  $('smaller').disabled = view.size <= 14;
  $('larger').disabled = view.size >= 36;
  const input = document.querySelector(`#papers input[value="${view.paper}"]`);
  if (input) input.checked = true;
}
$('font').addEventListener('change', e => change({ font: e.target.value }));
$('width').addEventListener('change', e => change({ width: e.target.value }));
$('smaller').addEventListener('click', () => change({ size: Math.max(14, view.size - 2) }));
$('larger').addEventListener('click', () => change({ size: Math.min(36, view.size + 2) }));
apply();

const source = new URLSearchParams(location.search).get('url') || '';
const isWeb = url => /^https?:\/\//i.test(url);
$('back').addEventListener('click', () => { if (isWeb(source)) send('open', { url: source }); });

const TAGS = { b: 'strong', i: 'em', c: 'code', u: 'sup', d: 'sub' };
function runs(list) {
  return list.map(([text, style, href]) => {
    let node = document.createTextNode(text);
    if (TAGS[style]) node = el(TAGS[style], {}, node);
    return isWeb(href) ? el('a', { href }, node) : node;
  });
}
function block(b) {
  switch (b.t) {
    case 'p': case 'h2': case 'h3': return el(b.t, {}, ...runs(b.runs));
    case 'quote': return el('blockquote', {}, ...runs(b.runs));
    case 'ul': case 'ol': return el(b.t, {}, ...b.items.map(i => el('li', {}, ...runs(i))));
    case 'pre': return el('pre', { textContent: b.text });
    case 'table': return el('div', { className: 'scroll' }, el('table', {}, ...b.rows.map((r, n) => el('tr', {}, ...r.map(c => el(b.head && n === 0 ? 'th' : 'td', { textContent: c }))))));
    case 'img': {
      if (!isWeb(b.src)) return '';
      const figure = el('figure', {}, el('img', { src: b.src, alt: b.alt, loading: 'lazy' }));
      if (b.caption) figure.append(el('figcaption', { textContent: b.caption }));
      return figure;
    }
  }
  return '';
}

onData(({ article }) => {
  const box = $('article');
  box.replaceChildren();
  if (!article) {
    box.append(el('h1', { textContent: 'Стаття вже не в пам’яті' }), el('p', { textContent: 'Поверніться до сторінки й увімкніть режим читання ще раз (F9).' }));
    return;
  }
  document.title = article.title;
  if (/^[a-z]{2,3}(-\w+)*$/i.test(article.lang)) box.lang = article.lang;
  const about = [article.site, article.author, `приблизно ${article.minutes} хв`].filter(Boolean).join(', ');
  box.append(el('h1', { textContent: article.title }), el('p', { className: 'about', textContent: about }), ...article.blocks.map(block));
});
send('get');
