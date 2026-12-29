// Дерево DOM, стилі, обчислені значення й розміри вибраного елемента.
const nodes = new Map(), opened = new Set(), sheets = new Map();
let root = null, selected = null, side = 'rules', picking = false;

function register(node, parent) {
  node.parent = parent;
  nodes.set(node.nodeId, node);
  for (const child of [...(node.shadowRoots ?? []), ...(node.contentDocument ? [node.contentDocument] : []), ...(node.children ?? [])]) register(child, node);
}
function forget(node) { nodes.delete(node.nodeId); for (const c of inner(node)) forget(c); }
const inner = n => [...(n.shadowRoots ?? []), ...(n.contentDocument ? [n.contentDocument] : []), ...(n.children ?? [])];
const attributes = n => { const out = []; for (let i = 0; i < (n.attributes?.length ?? 0); i += 2) out.push([n.attributes[i], n.attributes[i + 1]]); return out; };
const single = n => n.children?.length === 1 && n.children[0].nodeType === 3 && !n.shadowRoots && n.children[0].nodeValue.length < 120 ? n.children[0] : null;
const hasInner = n => (n.childNodeCount > 0 || inner(n).length > 0) && !single(n);

async function loadDocument() {
  nodes.clear(); opened.clear(); selected = null;
  root = (await cdp('DOM.getDocument', { depth: 3 })).root;
  register(root, null);
  for (const n of nodes.values()) if (n.nodeType === 9 || ['HTML', 'BODY'].includes(n.nodeName)) opened.add(n.nodeId);
  $('tree').replaceChildren(el('ul', {}, ...inner(root).map(renderNode)));
  const body = [...nodes.values()].find(n => n.nodeName === 'BODY') ?? inner(root)[0];
  if (body) { await expand(body); select(body, false); }
}

function renderNode(n) {
  const row = el('div', { className: 'row' }), li = el('li', {}, row);
  li.node = n; n.li = li;
  if (n === selected) row.classList.add('selected');
  const open = opened.has(n.nodeId);
  if (hasInner(n)) {
    const fold = el('span', { className: 'fold' + (open ? ' open' : '') });
    fold.addEventListener('click', e => { e.stopPropagation(); toggleNode(n); });
    row.append(fold);
  }
  if (n.nodeType === 1) {
    row.append(span('t', '<' + n.localName));
    for (const [name, value] of attributes(n)) {
      const val = span('s', value.length > 200 ? value.slice(0, 200) + '…' : value);
      val.addEventListener('dblclick', e => { e.stopPropagation(); editInline(val, value, v => cdp('DOM.setAttributeValue', { nodeId: n.nodeId, name, value: v })); });
      row.append(' ', span('n', name)); if (value) row.append('="', val, '"');
    }
    row.append(span('t', '>'));
    const text = single(n);
    if (text) row.append(textView(text));
    else if (hasInner(n) && !open) row.append(span('c', '…'));
    if (!open && (hasInner(n) || text)) row.append(span('t', `</${n.localName}>`));
  } else if (n.nodeType === 3) row.append(textView(n));
  else if (n.nodeType === 8) row.append(span('c', `<!--${n.nodeValue.slice(0, 400)}-->`));
  else if (n.nodeType === 10) row.append(span('c', `<!doctype ${n.nodeName}>`));
  else row.append(span('c', n.shadowRootType ? `#shadow-root (${n.shadowRootType})` : n.nodeName));
  row.addEventListener('click', () => { select(n); });
  row.addEventListener('dblclick', () => toggleNode(n));
  row.addEventListener('mouseenter', () => outline(n));
  if (open && hasInner(n)) {
    const list = inner(n), ul = el('ul', {}, ...list.slice(0, n.limit ?? 400).map(renderNode));
    if (list.length > (n.limit ?? 400)) {
      const more = el('button', { textContent: `Показати ще (${list.length - (n.limit ?? 400)})` });
      more.addEventListener('click', () => { n.limit = (n.limit ?? 400) + 1000; refresh(n); });
      ul.append(el('li', {}, more));
    }
    li.append(ul);
    if (n.nodeType === 1) li.append(el('div', { className: 'row' }, span('t', `</${n.localName}>`)));
  }
  return li;
}
function textView(n) {
  const view = document.createElement('span');
  view.textContent = n.nodeValue.length > 1000 ? n.nodeValue.slice(0, 1000) + '…' : n.nodeValue;
  view.addEventListener('dblclick', e => { e.stopPropagation(); editInline(view, n.nodeValue, value => cdp('DOM.setNodeValue', { nodeId: n.nodeId, value })); });
  return view;
}

const stale = new Set();
function refresh(n) { // зміни сторінки збираємо в один кадр
  if (!stale.size) requestAnimationFrame(() => {
    for (const node of stale) if (node.li?.isConnected && !node.li.querySelector('input,textarea')) node.li.replaceWith(renderNode(node));
    stale.clear();
  });
  stale.add(n);
}

async function expand(n) {
  if (!n.children && n.childNodeCount) await cdp('DOM.requestChildNodes', { nodeId: n.nodeId, depth: 1 });
  opened.add(n.nodeId);
  if (n.li?.isConnected) n.li.replaceWith(renderNode(n));
}
async function toggleNode(n) {
  if (!hasInner(n)) return;
  if (opened.delete(n.nodeId)) n.li.replaceWith(renderNode(n)); else await expand(n);
}

const outline = n => quiet(cdp('Overlay.highlightNode', { nodeId: n.nodeId, highlightConfig: HIGHLIGHT }));
const HIGHLIGHT = { showInfo: true, showRulers: false, showStyles: true, contentColor: { r: 90, g: 160, b: 230, a: .45 }, paddingColor: { r: 120, g: 200, b: 140, a: .45 },
  borderColor: { r: 255, g: 200, b: 74, a: .6 }, marginColor: { r: 240, g: 150, b: 90, a: .45 } };
$('tree').addEventListener('mouseleave', () => quiet(cdp('Overlay.hideHighlight')));

function select(n, scroll = true) {
  selected?.li?.firstChild.classList.remove('selected');
  selected = n;
  n.li?.firstChild.classList.add('selected');
  if (scroll) n.li?.firstChild.scrollIntoView({ block: 'nearest' });
  const path = [];
  for (let p = n; p; p = p.parent) if (p.nodeType === 1) path.unshift(p);
  $('crumbs').replaceChildren(...path.map(p => {
    const at = Object.fromEntries(attributes(p));
    const b = el('button', { textContent: p.localName + (at.id ? '#' + at.id : at.class ? '.' + at.class.trim().split(/\s+/)[0] : '') });
    b.addEventListener('click', () => select(p));
    return b;
  }));
  quiet(cdp('DOM.setInspectedNode', { nodeId: n.nodeId })); // у консолі доступний як $0
  renderSide();
}

/** Розкриває шлях до вузла й вибирає його. */
async function reveal(nodeId) {
  const n = nodes.get(nodeId);
  if (!n) return;
  show('elements');
  const path = [];
  for (let p = n.parent; p; p = p.parent) path.unshift(p);
  for (const p of path) if (!opened.has(p.nodeId) && p !== root) await expand(p);
  select(n);
}
async function revealObject(objectId) { reveal((await cdp('DOM.requestNode', { objectId })).nodeId); }

function setPicking(value) {
  picking = value;
  $('pick').setAttribute('aria-pressed', value);
  return cdp('Overlay.setInspectMode', { mode: value ? 'searchForNode' : 'none', highlightConfig: HIGHLIGHT });
}
$('pick').addEventListener('click', () => setPicking(!picking));
commands.pick = () => setPicking(true);
commands.inspect = async ({ x, y }) => {
  const r = await cdp('Runtime.evaluate', { expression: `document.elementFromPoint(${Number(x)},${Number(y)})` });
  if (r.result.objectId) await revealObject(r.result.objectId);
};
on('Overlay.inspectNodeRequested', async ({ backendNodeId }) => {
  await setPicking(false);
  const { nodeIds } = await cdp('DOM.pushNodesByBackendIdsToFrontend', { backendNodeIds: [backendNodeId] });
  await reveal(nodeIds[0]);
});
on('Overlay.inspectModeCanceled', () => { picking = false; $('pick').setAttribute('aria-pressed', false); });

on('DOM.documentUpdated', () => loadDocument());
on('DOM.setChildNodes', ({ parentId, nodes: list }) => {
  const parent = nodes.get(parentId);
  if (!parent) return;
  parent.children = list; parent.childNodeCount = list.length;
  for (const n of list) register(n, parent);
  refresh(parent);
});
on('DOM.childNodeInserted', ({ parentNodeId, previousNodeId, node }) => {
  const parent = nodes.get(parentNodeId);
  if (!parent) return;
  parent.children ??= [];
  parent.children.splice(parent.children.findIndex(c => c.nodeId === previousNodeId) + 1, 0, node);
  parent.childNodeCount = parent.children.length;
  register(node, parent); refresh(parent);
});
on('DOM.childNodeRemoved', ({ parentNodeId, nodeId }) => {
  const parent = nodes.get(parentNodeId), node = nodes.get(nodeId);
  if (!parent || !node) return;
  let lost = false;
  for (let p = selected; p; p = p.parent) if (p === node) lost = true;
  parent.children = parent.children?.filter(c => c !== node); parent.childNodeCount = parent.children?.length ?? 0;
  forget(node); refresh(parent);
  if (lost) select(parent, false);
});
on('DOM.childNodeCountUpdated', ({ nodeId, childNodeCount }) => { const n = nodes.get(nodeId); if (n) { n.childNodeCount = childNodeCount; refresh(n); } });
on('DOM.attributeModified', ({ nodeId, name, value }) => {
  const n = nodes.get(nodeId);
  if (!n) return;
  n.attributes ??= [];
  let i = 0;
  while (i < n.attributes.length && n.attributes[i] !== name) i += 2;
  n.attributes[i] = name; n.attributes[i + 1] = value;
  refresh(n); if (n === selected) renderSideSoon();
});
on('DOM.attributeRemoved', ({ nodeId, name }) => {
  const n = nodes.get(nodeId);
  if (!n) return;
  n.attributes = attributes(n).filter(([k]) => k !== name).flat();
  refresh(n); if (n === selected) renderSideSoon();
});
on('DOM.characterDataModified', ({ nodeId, characterData }) => {
  const n = nodes.get(nodeId);
  if (n) { n.nodeValue = characterData; refresh(n.parent && single(n.parent) ? n.parent : n); }
});

$('tree').addEventListener('keydown', async e => {
  if (e.target !== $('tree') || !selected) return;
  const rows = [...$('tree').querySelectorAll('li')], at = rows.indexOf(selected.li);
  const go = { ArrowDown: () => rows[at + 1]?.node && select(rows[at + 1].node), ArrowUp: () => rows[at - 1]?.node && select(rows[at - 1].node),
    ArrowRight: () => !opened.has(selected.nodeId) && hasInner(selected) && expand(selected),
    ArrowLeft: () => opened.has(selected.nodeId) && hasInner(selected) ? toggleNode(selected) : selected.parent?.li && select(selected.parent),
    Delete: () => cdp('DOM.removeNode', { nodeId: selected.nodeId }), F2: editHtml }[e.key];
  if (go) { e.preventDefault(); await go(); }
});

async function editHtml() {
  const n = selected;
  if (!n) return;
  const { outerHTML } = await cdp('DOM.getOuterHTML', { nodeId: n.nodeId });
  const area = el('textarea', { value: outerHTML, spellcheck: false }), old = n.li.firstChild;
  const save = el('button', { textContent: 'Зберегти зміни' }), cancel = el('button', { textContent: 'Скасувати' });
  const box = el('div', {}, area, save, cancel);
  save.addEventListener('click', async () => { box.replaceWith(old); await cdp('DOM.setOuterHTML', { nodeId: n.nodeId, outerHTML: area.value }); });
  cancel.addEventListener('click', () => box.replaceWith(old));
  old.replaceWith(box); area.focus();
}
$('editHtml').addEventListener('click', editHtml);

let search = null;
$('domSearch').addEventListener('keydown', async e => {
  if (e.key !== 'Enter') return;
  const query = e.target.value.trim();
  if (!query) return;
  if (search?.query !== query) {
    if (search) quiet(cdp('DOM.discardSearchResults', { searchId: search.searchId }));
    search = { query, index: -1, ...await cdp('DOM.performSearch', { query, includeUserAgentShadowDOM: false }) };
  }
  if (!search.resultCount) { $('domFound').textContent = 'Нічого не знайдено'; return; }
  search.index = (search.index + (e.shiftKey ? -1 : 1) + search.resultCount) % search.resultCount;
  $('domFound').textContent = `${search.index + 1} з ${search.resultCount}`;
  const { nodeIds } = await cdp('DOM.getSearchResults', { searchId: search.searchId, fromIndex: search.index, toIndex: search.index + 1 });
  await reveal(nodeIds[0]); e.target.focus();
});
$('domSearch').addEventListener('input', () => { $('domFound').textContent = ''; });

// ---- Бічна частина ----
on('CSS.styleSheetAdded', ({ header }) => sheets.set(header.styleSheetId, header));
on('CSS.styleSheetRemoved', ({ styleSheetId }) => sheets.delete(styleSheetId));
document.querySelector('.side .tools').addEventListener('click', e => {
  if (!e.target.dataset.side) return;
  side = e.target.dataset.side;
  for (const b of e.currentTarget.children) b.classList.toggle('on', b === e.target);
  renderSide();
});

let sideVersion = 0;
async function renderSide() {
  const version = ++sideVersion, n = selected?.nodeType === 1 ? selected : selected?.parent;
  if (n?.nodeType !== 1) { $('side').replaceChildren(el('p', { className: 'empty', textContent: 'Виберіть елемент у дереві.' })); return; }
  const view = await quiet({ rules: rulesView, computed: computedView, box: boxView }[side](n));
  if (version === sideVersion && view) $('side').replaceChildren(...view);
}
const renderSideSoon = debounce(() => { if (!$('side').querySelector('input.edit')) renderSide(); }, 80);

async function rulesView(n) {
  const r = await cdp('CSS.getMatchedStylesForNode', { nodeId: n.nodeId });
  const own = [];
  own.push({ title: 'element.style', style: r.inlineStyle ?? { cssProperties: [] }, inline: true });
  for (const m of [...(r.matchedCSSRules ?? [])].reverse()) own.push(ruleOf(m.rule));
  const listed = own.map(x => propsOf(x)), lost = overridden(listed);
  const out = own.map((x, i) => ruleView(n, x, listed[i], lost));
  for (const [i, from] of (r.inherited ?? []).entries()) {
    const rules = [...from.matchedCSSRules].reverse().map(m => ruleOf(m.rule))
      .map(x => [x, propsOf(x).filter(p => INHERITED.test(p.name))]).filter(([, props]) => props.length);
    if (!rules.length) continue;
    let parent = n; for (let k = 0; k <= i; k++) parent = parent?.parent;
    out.push(el('h3', { className: 'group', textContent: 'Успадковано від ' + (parent?.localName ?? 'предка') }), ...rules.map(([x, props]) => ruleView(n, x, props, new Set(), true)));
  }
  return out;
}
const INHERITED = /^(--|color$|font|line-height|letter-spacing|text-(align|indent|transform)|white-space|word|visibility|cursor|list-style|direction|quotes)/;
const ruleOf = rule => ({ title: rule.selectorList.text, style: rule.style, origin: rule.origin, media: rule.media?.map(m => m.text).filter(Boolean).join(', ') });
const propsOf = x => x.style.cssProperties.filter(p => x.origin === 'user-agent' || p.range || p.disabled || (x.inline && !p.implicit && p.text));

function ruleView(n, x, props, lost, inherited = false) {
  const editable = x.inline || (x.origin === 'regular' && x.style.styleSheetId && x.style.range);
  const sheet = sheets.get(x.style.styleSheetId);
  const where = x.inline ? '' : x.origin === 'user-agent' ? 'стилі браузера' : sheet?.sourceURL ? `${shortName(sheet.sourceURL)}:${(x.style.range?.startLine ?? 0) + 1}` : '<style>';
  const save = async list => {
    const text = styleText(list);
    if (x.inline) await cdp('DOM.setAttributeValue', { nodeId: n.nodeId, name: 'style', value: text });
    else await cdp('CSS.setStyleTexts', { edits: [{ styleSheetId: x.style.styleSheetId, range: x.style.range, text }] });
    await renderSide();
  };
  const all = propsOf(x);
  const box = el('div', { className: 'rule code' }, el('header', {}, span('t', x.title + ' {'), el('small', { textContent: where, title: sheet?.sourceURL ?? '' })));
  if (x.media) box.prepend(span('c', '@media ' + x.media));
  for (const p of props) {
    const name = span('n', p.name), value = el('span', { textContent: p.value.replace(/\s*!important/i, '') + (p.important ? ' !important' : '') });
    const row = el('div', { className: 'prop' });
    if (p.disabled || lost.has(p) || p.parsedOk === false) row.classList.add('off');
    if (editable) {
      const check = el('input', { type: 'checkbox', checked: !p.disabled, title: 'Увімкнути або вимкнути' });
      check.addEventListener('change', () => { p.disabled = !check.checked; save(all); });
      name.dataset.edit = value.dataset.edit = '';
      name.addEventListener('click', () => editInline(name, p.name, v => { p.name = v; save(all); }));
      value.addEventListener('click', () => editInline(value, value.textContent, v => { p.important = /!important/i.test(v); p.value = v.replace(/\s*!important/i, ''); save(all); }));
      row.append(check);
    }
    row.append(name, ': ');
    if (/^(#|rgb|hsl|oklch|lab|color\()/i.test(p.value) || (/color$/.test(p.name) && CSS.supports('color', p.value) && !/var\(/.test(p.value))) {
      const swatch = span('swatch', ''); swatch.style.background = p.value; row.append(swatch);
    }
    row.append(value, ';'); box.append(row);
  }
  if (editable && !inherited) {
    const add = el('button', { className: 'add', textContent: 'Додати властивість' });
    add.addEventListener('click', () => editInline(add, '', text => {
      const at = text.indexOf(':');
      if (at < 1) { status('Введіть властивість у вигляді «назва: значення»'); return; }
      save([...all, { name: text.slice(0, at).trim(), value: text.slice(at + 1).replace(/;\s*$/, '').trim() }]);
    }));
    box.append(add);
  }
  box.append(span('t', '}'));
  return box;
}

async function computedView(n) {
  const { computedStyle } = await cdp('CSS.getComputedStyleForNode', { nodeId: n.nodeId });
  const filter = el('input', { type: 'search', placeholder: 'Фільтр властивостей' }), list = el('dl', { className: 'pairs code' });
  const fill = () => list.replaceChildren(...computedStyle.filter(p => !p.name.startsWith('-webkit') && p.name.includes(filter.value.trim()))
    .flatMap(p => [el('dt', { textContent: p.name }), el('dd', { textContent: p.value })]));
  filter.addEventListener('input', fill); fill();
  return [el('div', { className: 'tools' }, filter), list];
}

async function boxView(n) {
  const [box, { computedStyle }] = await Promise.all([quiet(cdp('DOM.getBoxModel', { nodeId: n.nodeId })), cdp('CSS.getComputedStyleForNode', { nodeId: n.nodeId })]);
  if (!box) return [el('p', { className: 'empty', textContent: 'Елемент не показано на сторінці, тому він не має розмірів.' })];
  const c = Object.fromEntries(computedStyle.map(p => [p.name, p.value])), num = v => String(Math.round(parseFloat(v) * 100) / 100 || 0);
  const sides = (name, tail = '') => ['top', 'right', 'bottom', 'left'].map(s => num(c[`${name}-${s}${tail}`])).join('  ');
  const layer = (kind, title, text, child) => el('div', { className: 'box ' + kind }, el('small', { textContent: `${title}: ${text}` }), child);
  const content = el('div', { className: 'box content', textContent: `${num(c.width)} × ${num(c.height)}` });
  return [layer('margin', 'Зовнішні відступи', sides('margin'), layer('border', 'Рамка', sides('border', '-width'), layer('padding', 'Внутрішні відступи', sides('padding'), content))),
    el('p', { className: 'group', textContent: 'Порядок значень: згори, праворуч, знизу, ліворуч.' }),
    el('dl', { className: 'pairs' }, ...[['Повний розмір', `${box.model.width} × ${box.model.height}`], ['display', c.display], ['position', c.position], ['box-sizing', c['box-sizing']], ['z-index', c['z-index']]]
      .flatMap(([k, v]) => [el('dt', { textContent: k }), el('dd', { textContent: v })]))];
}
