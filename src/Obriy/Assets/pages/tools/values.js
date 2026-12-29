// Показ значень JavaScript, отриманих від рушія.
function previewText(o) {
  const p = o.preview;
  if (!p) return o.description ?? o.type;
  const item = v => v.type === 'string' ? `"${v.value}"` : v.type === 'function' ? 'ƒ' : v.value ?? v.type;
  const props = p.properties.map(v => p.subtype === 'array' ? item(v) : `${v.name}: ${item(v)}`);
  for (const e of p.entries ?? []) props.push(e.key ? `${e.key.description} => ${e.value.description}` : e.value.description);
  if (p.overflow) props.push('…');
  const name = p.description && p.description !== 'Object' ? p.description + ' ' : '';
  return p.subtype === 'array' ? `${name}[${props.join(', ')}]` : `${name}{${props.join(', ')}}`;
}

function valueView(o, quoted = true) {
  if (o.type === 'string') return quoted ? span('s', JSON.stringify(o.value)) : document.createTextNode(o.value);
  if (o.type === 'number' || o.type === 'bigint') return span('d', o.unserializableValue ?? String(o.value));
  if (o.type === 'boolean') return span('k', String(o.value));
  if (o.type === 'undefined') return span('c', 'undefined');
  if (o.subtype === 'null') return span('c', 'null');
  if (o.type === 'symbol') return span('n', o.description);
  if (!o.objectId) return document.createTextNode(o.description ?? o.type);
  const label = o.type === 'function' ? 'ƒ ' + (o.description ?? '').split('\n')[0].slice(0, 120)
    : o.subtype === 'error' ? o.description : previewText(o);
  return tree(label, async body => {
    if (o.subtype === 'node') {
      const reveal = el('button', { textContent: 'Показати в елементах' });
      reveal.addEventListener('click', () => revealObject(o.objectId));
      body.append(reveal);
    }
    await properties(o.objectId, body);
  });
}

function tree(label, fill) {
  const head = el('span', { textContent: label, tabIndex: 0 }), body = el('div', { hidden: true });
  const box = el('span', { className: 'object' }, head, body);
  let filled = false;
  const toggle = async () => {
    body.hidden = !body.hidden;
    box.classList.toggle('open', !body.hidden);
    if (!filled) { filled = true; await fill(body); }
  };
  head.addEventListener('click', toggle);
  head.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); toggle(); } });
  return box;
}

async function properties(objectId, body) {
  const r = await cdp('Runtime.getProperties', { objectId, ownProperties: true, generatePreview: true });
  const rows = [...(r.internalProperties ?? []).map(p => ({ ...p, name: `[[${p.name}]]`, internal: true })), ...r.result];
  const list = [...rows.filter(p => !p.internal), ...rows.filter(p => p.internal)];
  let shown = 0;
  const more = () => {
    for (const p of list.slice(shown, shown + 200)) {
      const row = el('div', {}, span(p.enumerable === false || p.internal ? 'c' : 'n', p.name), ': ');
      if (p.value) row.append(valueView(p.value));
      else if (p.get?.objectId) {
        const run = el('button', { textContent: 'обчислити', title: 'Викликати getter' });
        run.addEventListener('click', async () => {
          const v = await cdp('Runtime.callFunctionOn', { objectId, functionDeclaration: 'function(n){return this[n]}', arguments: [{ value: p.name }], generatePreview: true });
          run.replaceWith(valueView(v.result));
        });
        row.append(run);
      } else row.append(span('c', 'undefined'));
      body.append(row);
    }
    shown += 200;
    if (shown < list.length) {
      const next = el('button', { textContent: `Показати ще (${list.length - shown})` });
      next.addEventListener('click', () => { next.remove(); more(); });
      body.append(next);
    }
  };
  more();
  if (!list.length) body.append(span('c', 'Немає властивостей'));
}
