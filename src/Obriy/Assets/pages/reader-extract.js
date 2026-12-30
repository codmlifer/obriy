// Виконується на сторінці сайту: знаходить статтю й повертає її як дані (без розмітки) або null.
(() => {
  const SKIP = new Set(['SCRIPT', 'STYLE', 'NOSCRIPT', 'TEMPLATE', 'NAV', 'ASIDE', 'FOOTER', 'FORM', 'BUTTON', 'INPUT', 'SELECT', 'TEXTAREA', 'IFRAME', 'SVG', 'CANVAS', 'VIDEO', 'AUDIO', 'OBJECT', 'DIALOG']);
  const NOISE = /(^|[-_ ])(comments?|share|sharing|social|related|recommend\w*|promo|advert\w*|ads?|banner|sidebar|subscribe|newsletter|cookies?|breadcrumbs?|navbox|infobox|toc|mw-editsection|catlinks|reflist|tags|pagination|popup|modal)([-_ ]|$)/i;
  const BLOCK = 'p,div,section,article,ul,ol,table,blockquote,pre,figure,h1,h2,h3,h4,h5,h6';
  const clean = s => s.replace(/\s+/g, ' ');
  const size = n => clean(n.textContent).trim().length;
  const names = n => (typeof n.className === 'string' ? n.className : '') + ' ' + n.id;

  function hidden(n) {
    if (n.getAttribute('aria-hidden') === 'true' && n.tagName !== 'IMG') return true;
    const style = getComputedStyle(n);
    return style.display === 'none' || style.visibility === 'hidden';
  }
  const useless = n => SKIP.has(n.tagName.toUpperCase()) || NOISE.test(names(n)) || hidden(n);
  function linkShare(n) {
    const all = size(n);
    let links = 0;
    for (const a of n.querySelectorAll('a')) links += size(a);
    return all ? links / all : 0;
  }

  // Де найбільше зв'язного тексту
  const scores = new Map();
  const add = (n, value) => { if (n && n !== document.documentElement) scores.set(n, (scores.get(n) || 0) + value); };
  for (const p of document.querySelectorAll('p,div,td,section')) {
    let length = 0;
    if (p.tagName === 'P') length = size(p);
    else for (const child of p.childNodes) if (child.nodeType === 3) length += child.data.trim().length;
    if (length < 60 || p.closest('nav,aside,footer,form') || linkShare(p) > .5) continue;
    if (p.tagName !== 'P') add(p, length);
    add(p.parentElement, length);
    add(p.parentElement?.parentElement, length / 2);
  }
  let root = null, best = 0;
  for (const [node, score] of scores) if (score > best && !NOISE.test(names(node)) && !hidden(node)) { best = score; root = node; }
  if (!root) return null;
  // Стаття може бути поділена на кілька частин: беремо спільний блок, якщо тексту в ньому помітно більше
  const own = root.closest('article,[itemprop=articleBody]');
  if (own && size(own) < size(root) * 3) root = own;
  else while (root.parentElement && root.parentElement !== document.body && (scores.get(root.parentElement) || 0) > best * .75) root = root.parentElement;

  const address = value => { try { const u = new URL(value, document.baseURI); return /^https?:$/.test(u.protocol) ? u.href : ''; } catch { return ''; } };

  // Рядок тексту: [текст, стиль, посилання]
  function inline(node, out = [], style = '', href = '') {
    for (const child of node.childNodes) {
      if (child.nodeType === 3) { const text = clean(child.data); if (text) out.push([text, style, href]); continue; }
      if (child.nodeType !== 1 || SKIP.has(child.tagName.toUpperCase()) || NOISE.test(names(child)) || hidden(child)) continue;
      const tag = child.tagName;
      if (tag === 'BR') { out.push(['\n', '', '']); continue; }
      if (tag === 'IMG') continue;
      const next = tag === 'B' || tag === 'STRONG' ? 'b' : tag === 'I' || tag === 'EM' ? 'i' : tag === 'CODE' || tag === 'KBD' ? 'c' : tag === 'SUP' ? 'u' : tag === 'SUB' ? 'd' : style;
      inline(child, out, next, tag === 'A' ? address(child.getAttribute('href') || '') : href);
    }
    return out;
  }
  const hasText = runs => runs.some(r => r[0].trim());

  const blocks = [], images = new Set();
  let length = 0;
  function push(t, runs) {
    if (!hasText(runs)) return;
    length += runs.reduce((n, r) => n + r[0].length, 0);
    blocks.push({ t, runs });
  }
  function image(img, caption) {
    const src = address(img.currentSrc || img.getAttribute('src') || img.dataset.src || '');
    if (!src || images.has(src) || (img.naturalWidth || img.width || 300) < 120 || (img.naturalHeight || img.height || 300) < 80) return;
    images.add(src);
    blocks.push({ t: 'img', src, alt: img.alt || '', caption: caption || '' });
  }
  function walk(node) {
    let loose = []; // текст просто всередині блоку, без абзацу
    const flush = () => { push('p', loose); loose = []; };
    for (const child of node.childNodes) {
      if (blocks.length > 4000) return;
      if (child.nodeType === 3) { if (child.data.trim() || loose.length) loose.push([clean(child.data), '', '']); continue; }
      if (child.nodeType !== 1 || useless(child)) continue;
      const tag = child.tagName;
      if (tag === 'BR') { if (loose.length) loose.push(['\n', '', '']); continue; }
      if (tag === 'IMG') { flush(); image(child); continue; }
      const block = /^(P|H[1-6]|UL|OL|DL|BLOCKQUOTE|PRE|FIGURE|TABLE)$/.test(tag);
      if (!block && getComputedStyle(child).display.startsWith('inline') && !child.querySelector(BLOCK + ',img')) {
        const style = /^(B|STRONG)$/.test(tag) ? 'b' : /^(I|EM)$/.test(tag) ? 'i' : tag === 'CODE' ? 'c' : '';
        inline(child, loose, style, tag === 'A' ? address(child.getAttribute('href') || '') : '');
        continue;
      }
      flush();
      if (tag === 'P') { for (const img of child.querySelectorAll('img')) image(img); push('p', inline(child)); }
      else if (/^H[1-6]$/.test(tag)) { if (tag !== 'H1') push(tag === 'H2' ? 'h2' : 'h3', inline(child)); }
      else if (tag === 'UL' || tag === 'OL') {
        if (linkShare(child) > .8 && child.children.length > 3) continue; // перелік посилань, а не текст
        const items = [...child.children].filter(li => li.tagName === 'LI' && !hidden(li)).map(li => inline(li)).filter(hasText);
        if (items.length) { length += size(child); blocks.push({ t: tag === 'UL' ? 'ul' : 'ol', items }); }
      }
      else if (tag === 'BLOCKQUOTE') push('quote', inline(child));
      else if (tag === 'PRE') { blocks.push({ t: 'pre', text: child.innerText }); length += child.innerText.length; }
      else if (tag === 'FIGURE') {
        const caption = child.querySelector('figcaption');
        for (const img of child.querySelectorAll('img')) image(img, caption ? clean(caption.textContent).trim() : '');
        if (!child.querySelector('img')) walk(child);
      }
      else if (tag === 'TABLE') {
        if (child.querySelector('table,p,ul,h2,h3')) { walk(child); continue; }
        const rows = [...child.rows].slice(0, 200).map(r => [...r.cells].map(c => clean(c.textContent).trim()));
        if (rows.length > 1) blocks.push({ t: 'table', rows, head: !!child.querySelector('th') });
      }
      else walk(child);
    }
    flush();
  }
  walk(root);
  if (length < 500) return null;

  const meta = name => document.querySelector(`meta[property="${name}"],meta[name="${name}"]`)?.content?.trim() || '';
  const headings = [...document.querySelectorAll('h1')].filter(h => !hidden(h) && size(h));
  const title = headings.length === 1 ? clean(headings[0].textContent).trim() : meta('og:title') || document.title;
  if (blocks[0]?.runs && blocks[0].runs.map(r => r[0]).join('').trim() === title) blocks.shift();
  const author = meta('author') || meta('article:author');
  return {
    title, author: /^https?:/.test(author) ? '' : author, site: meta('og:site_name') || location.hostname.replace(/^www\./, ''),
    lang: document.documentElement.lang || '', minutes: Math.max(1, Math.round(length / 1100)), blocks,
  };
})()
