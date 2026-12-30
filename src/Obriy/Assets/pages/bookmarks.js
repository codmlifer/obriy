const ROOT = 'Панель закладок';
let items = [], folder = null, known = null, dragged = null;
const byId = id => items.find(i => i.id === id);
const inside = id => items.filter(i => (i.parent || null) === id);
const command = (cmd, args) => send(cmd, Object.fromEntries(Object.entries(args).filter(([, v]) => v)));

function pathTo(id) {
  const path = [];
  for (let f = byId(id); f; f = byId(f.parent)) path.unshift(f);
  return path;
}
function open(id) { folder = id; $('search').value = ''; render(); }

// Кладе перетягнуте в папку або перед указаним рядком
function dropTarget(node, accepts, drop) {
  node.addEventListener('dragover', e => { if (dragged && accepts()) { e.preventDefault(); node.classList.add('drop'); } });
  node.addEventListener('dragleave', () => node.classList.remove('drop'));
  node.addEventListener('drop', e => { e.preventDefault(); node.classList.remove('drop'); if (dragged && accepts()) drop(); });
}

function crumb(id, title) {
  const button = el('button', { textContent: title, disabled: id === folder });
  button.addEventListener('click', () => open(id));
  dropTarget(button, () => id !== folder, () => command('moveBookmark', { id: dragged, parent: id }));
  return button;
}

function rename(item, holder) {
  const input = el('input', { value: item.title, maxLength: 300 });
  input.setAttribute('aria-label', 'Назва');
  let done = false;
  const finish = save => {
    if (done) return;
    done = true;
    if (save && input.value.trim() && input.value.trim() !== item.title) command('renameBookmark', { id: item.id, title: input.value });
    else render();
  };
  input.addEventListener('keydown', e => { if (e.key === 'Enter') finish(true); if (e.key === 'Escape') finish(false); });
  input.addEventListener('blur', () => finish(true));
  holder.replaceWith(input);
  input.focus();
  input.select();
}

function moveList(item) {
  const select = el('select', {}, el('option', { textContent: 'Перемістити…', value: '-', selected: true, disabled: true }));
  select.setAttribute('aria-label', 'Перемістити в папку: ' + item.title);
  const add = (id, title, depth) => select.append(el('option', { value: id || '', textContent: '\u2003'.repeat(depth) + title, disabled: (item.parent || null) === id }));
  add(null, ROOT, 0);
  (function tree(parent, depth) {
    for (const f of inside(parent)) if (f.isFolder && f.id !== item.id) { add(f.id, f.title, depth); tree(f.id, depth + 1); }
  })(null, 1);
  select.addEventListener('change', () => command('moveBookmark', { id: item.id, parent: select.value }));
  return select;
}

function row(item, searching) {
  let main;
  if (item.isFolder) {
    const count = inside(item.id).length;
    main = el('a', { href: '#', className: 'folder' }, el('b', { textContent: item.title }), el('small', { textContent: count ? `елементів: ${count}` : 'порожня' }));
    main.addEventListener('click', e => { e.preventDefault(); open(item.id); });
  } else {
    main = link(item.url, item.title);
    if (searching && item.parent) main.append(el('small', { textContent: 'у папці «' + byId(item.parent)?.title + '»' }));
  }
  const edit = el('button', { textContent: 'Перейменувати' });
  edit.addEventListener('click', () => rename(item, main));
  const remove = el('button', { textContent: 'Видалити' });
  const act = () => command('deleteBookmark', { id: item.id });
  if (item.isFolder && inside(item.id).length) confirmButton(remove, act); // разом із папкою зникає і вміст
  else remove.addEventListener('click', act);
  const line = el('div', { className: 'row', draggable: !searching }, main, edit, moveList(item), remove);
  line.addEventListener('dragstart', e => { dragged = item.id; e.dataTransfer.effectAllowed = 'move'; line.classList.add('dragged'); });
  line.addEventListener('dragend', () => { dragged = null; line.classList.remove('dragged'); });
  if (!searching) dropTarget(line, () => dragged !== item.id, () => command('moveBookmark',
    item.isFolder && !byId(dragged)?.isFolder ? { id: dragged, parent: item.id } : { id: dragged, parent: folder, before: item.id }));
  return line;
}

function render() {
  if (folder && !byId(folder)) folder = null;
  const words = $('search').value.trim().toLowerCase().split(/\s+/).filter(Boolean);
  const searching = words.length > 0;
  $('bar').hidden = searching;
  $('path').replaceChildren(crumb(null, ROOT), ...pathTo(folder).map(f => crumb(f.id, f.title)));
  const shown = searching ? items.filter(i => !i.isFolder && words.every(w => (i.title + ' ' + i.url).toLowerCase().includes(w))) : inside(folder);
  const empty = searching ? 'Нічого не знайдено.' : folder ? 'Папка порожня. Перетягніть сюди закладку або виберіть цю папку в меню зірочки.'
    : 'Закладок ще немає. Натисніть зірочку в адресному рядку або Ctrl+D.';
  $('list').replaceChildren(...(shown.length ? shown.slice(0, 2000).map(i => row(i, searching)) : [el('p', { className: 'empty', textContent: empty })]));
}

$('search').addEventListener('input', render);
$('newFolder').addEventListener('click', () => {
  known = new Set(items.map(i => i.id));
  command('addFolder', { title: 'Нова папка', parent: folder });
});
onData(data => {
  items = data;
  render();
  // Щойно створеній папці одразу даємо назву
  const fresh = known && items.find(i => i.isFolder && !known.has(i.id));
  known = null;
  if (fresh) rename(fresh, $('list').children[inside(folder).indexOf(fresh)].firstChild);
});
send('get');
