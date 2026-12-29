// Екрани: емуляція пристроїв і перевірка сторінки на всіх одразу.
const DEVICES = [
  { group: 'Телефони', list: [
    ['iPhone SE', 375, 667, 2, 'ios'], ['iPhone 16', 393, 852, 3, 'ios'], ['iPhone 16 Pro Max', 440, 956, 3, 'ios'], ['Samsung Galaxy S24', 360, 780, 3, 'android'],
    ['Google Pixel 9', 412, 923, 2.625, 'android'], ['Xiaomi Redmi Note', 393, 873, 2.75, 'android'], ['Galaxy Z Fold, складений', 344, 882, 2.625, 'android'], ['Малий телефон', 320, 568, 2, 'android']] },
  { group: 'Планшети', list: [
    ['iPad mini', 744, 1133, 2, 'ipad'], ['iPad Air', 820, 1180, 2, 'ipad'], ['iPad Pro 13', 1032, 1376, 2, 'ipad'], ['Galaxy Tab S9', 800, 1280, 2, 'tablet'], ['Galaxy Z Fold, розкладений', 690, 829, 2.625, 'tablet']] },
  { group: "Комп'ютери й телевізори", list: [
    ['Ноутбук 1366 × 768', 1366, 768, 1, ''], ['MacBook Air 13', 1470, 956, 2, ''], ['Монітор Full HD', 1920, 1080, 1, ''], ['Монітор 2K', 2560, 1440, 1, ''], ['Телевізор 4K', 3840, 2160, 1, '']] },
].map(g => ({ group: g.group, list: g.list.map(([name, width, height, ratio, system]) => ({ name, width, height, ratio, system, mobile: !!system })) }));

const SCREEN_CHECK = `(()=>{
  const root=document.documentElement,width=root.clientWidth,all=[...document.body?.querySelectorAll('*')??[]].slice(0,8000);
  const path=e=>{const p=[];for(;e&&e!==root;e=e.parentElement)p.unshift(e.localName+':nth-child('+([...e.parentElement.children].indexOf(e)+1)+')');return 'html>'+p.join('>')};
  const label=e=>e.localName+(e.id?'#'+e.id:e.classList[0]?'.'+e.classList[0]:'');
  const seen=e=>{const r=e.getBoundingClientRect();return r.width>0&&r.height>0&&getComputedStyle(e).visibility==='visible'&&r};
  const clipped=e=>{for(let p=e.parentElement;p&&p!==document.body;p=p.parentElement)if(getComputedStyle(p).overflowX!=='visible')return true};
  const pack=l=>({count:l.length,first:l.slice(0,5).map(e=>({path:path(e),label:label(e)}))});
  const over=root.scrollWidth-width;
  const wide=over>1?all.filter(e=>{const r=seen(e);return r&&r.right+scrollX>width+1&&!clipped(e)}).filter((e,i,l)=>!l.includes(e.parentElement)):[];
  const small=all.filter(e=>[...e.childNodes].some(n=>n.nodeType===3&&n.data.trim())&&seen(e)&&parseFloat(getComputedStyle(e).fontSize)<12);
  const taps=all.filter(e=>e.matches('a[href],button,select,input:not([type=hidden]),[role=button]')&&getComputedStyle(e).display!=='inline').filter(e=>{const r=seen(e);return r&&(r.width<24||r.height<24)});
  return {over:over>1?over:0,viewport:!!document.querySelector('meta[name=viewport]'),wide:pack(wide),small:pack(small),taps:pack(taps)}})()`;

let device = null, theme = '', vision = 'none', scaleNow = 1, sweep = 0;
const chromeAgent = navigator.userAgent;

function buildScreens() {
  const number = (value, title) => el('input', { type: 'number', min: 50, max: 7680, value, title, ariaLabel: title });
  const list = el('div', { className: 'scroll' }), plain = el('button', { textContent: 'Без емуляції' });
  plain.addEventListener('click', () => useDevice(null));
  plain.device = null; list.append(plain);
  for (const { group: title, list: items } of DEVICES) {
    list.append(group(title));
    for (const d of items) {
      const b = el('button', { title: `${d.width} × ${d.height}, щільність ${d.ratio}` }, d.name, el('small', { textContent: `${d.width} × ${d.height}` }));
      b.device = d; b.addEventListener('click', () => useDevice(d)); list.append(b);
    }
  }
  const width = number('', 'Ширина'), height = number('', 'Висота'), ratio = el('input', { type: 'number', min: .5, max: 5, step: .125, title: 'Щільність пікселів', ariaLabel: 'Щільність пікселів' });
  const mobile = el('input', { type: 'checkbox' }), rotate = el('button', { textContent: 'Повернути' }), reload = el('button', { textContent: 'Оновити сторінку', title: 'Деякі сайти визначають пристрій лише під час завантаження' });
  const custom = () => {
    const w = Math.round(+width.value), h = Math.round(+height.value);
    if (!(w >= 50 && h >= 50 && w <= 7680 && h <= 7680)) { status('Ширина й висота мають бути від 50 до 7680.'); return; }
    useDevice({ name: 'Власний розмір', width: w, height: h, ratio: Math.min(5, Math.max(.5, +ratio.value || 1)), mobile: mobile.checked, system: mobile.checked ? device?.system || 'android' : '' });
  };
  for (const field of [width, height, ratio, mobile]) field.addEventListener('change', custom);
  rotate.addEventListener('click', () => device && useDevice({ ...device, width: device.height, height: device.width, turned: !device.turned }));
  reload.addEventListener('click', () => cdp('Page.reload'));
  const pick = (label, options, apply) => {
    const s = el('select', { ariaLabel: label }, ...Object.entries(options).map(([value, text]) => el('option', { value, textContent: text })));
    s.addEventListener('change', () => apply(s.value));
    return s;
  };
  const all = el('button', { id: 'sweep', className: 'on', textContent: 'Перевірити на всіх екранах' }), kind = el('select', { ariaLabel: 'Які екрани перевіряти' }, el('option', { value: '', textContent: 'Усі пристрої' }), ...DEVICES.map(g => el('option', { textContent: g.group })));
  all.addEventListener('click', () => sweep ? sweep = 0 : checkAll(kind.value));
  $('screens').append(
    el('div', { className: 'pane files' }, list),
    el('div', { className: 'pane' },
      el('div', { className: 'tools' }, width, '×', height, ratio, el('label', {}, mobile, 'Дотиковий екран'), rotate, reload),
      el('div', { className: 'tools' },
        pick('Тема', { '': 'Тема як у браузері', light: 'Світла тема', dark: 'Темна тема' }, v => { theme = v; return cdp('Emulation.setEmulatedMedia', { features: v ? [{ name: 'prefers-color-scheme', value: v }] : [] }); }),
        pick('Зір', { none: 'Звичайний зір', blurredVision: 'Розмитий зір', deuteranopia: 'Не розрізняє зелений', protanopia: 'Не розрізняє червоний', tritanopia: 'Не розрізняє синій', achromatopsia: 'Не розрізняє кольори' }, type => cdp('Emulation.setEmulatedVisionDeficiency', { type })),
        kind, all),
      el('div', { className: 'scroll', id: 'screenInfo' }, el('p', { id: 'screenState' }), el('div', { id: 'widths' }), el('div', { id: 'problems' }), el('div', { id: 'gallery' }))));
  buildScreens.sync = () => {
    for (const b of list.querySelectorAll('button')) b.classList.toggle('on', b.device?.name === device?.name);
    width.value = device?.width ?? ''; height.value = device?.height ?? ''; ratio.value = device?.ratio ?? ''; mobile.checked = !!device?.mobile;
    rotate.disabled = !device;
  };
}

/** Лише рушій: розмір, дотики й назва браузера. Вигляд вікна змінює setFrame. */
async function emulate(d, scale = 1) {
  if (!d) {
    await cdp('Emulation.clearDeviceMetricsOverride');
    await cdp('Emulation.setTouchEmulationEnabled', { enabled: false });
    await cdp('Emulation.setEmitTouchEventsForMouse', { enabled: false });
    await cdp('Emulation.setUserAgentOverride', { userAgent: '' });
    return;
  }
  const turned = d.width > d.height;
  await cdp('Emulation.setDeviceMetricsOverride', { width: d.width, height: d.height, deviceScaleFactor: d.ratio, mobile: d.mobile, scale, screenWidth: d.width, screenHeight: d.height,
    screenOrientation: { type: turned ? 'landscapePrimary' : 'portraitPrimary', angle: d.turned ? 90 : 0 } });
  await cdp('Emulation.setTouchEmulationEnabled', { enabled: d.mobile, maxTouchPoints: 5 });
  await cdp('Emulation.setEmitTouchEventsForMouse', { enabled: d.mobile, configuration: d.mobile ? 'mobile' : 'desktop' });
  await cdp('Emulation.setUserAgentOverride', deviceAgent(d, chromeAgent));
}

async function useDevice(d) {
  sweep = 0;
  device = d;
  buildScreens.sync();
  // Браузер підганяє розмір вікна сторінки й відповідає командою framed із масштабом
  send('frame', d ? { width: d.width, height: d.height } : { width: 0, height: 0 });
  if (!d) { scaleNow = 1; await emulate(null); }
  drawState();
  await new Promise(done => setTimeout(done, 450));
  await inspectScreen();
}
commands.framed = async ({ scale }) => {
  scaleNow = scale;
  if (device && !sweep) { await emulate(device, scale); drawState(); }
};
function drawState() {
  $('screenState').textContent = device ? `${device.name}: ${device.width} × ${device.height}, показано в масштабі ${Math.round(scaleNow * 100)}%.`
    + (scaleNow < .6 && dockSide === 'bottom' ? ' Щоб екран був більший, поставте панель праворуч.' : '') : 'Виберіть пристрій ліворуч або введіть власний розмір.';
}

/** Перелік недоліків на поточному екрані; кожен елемент можна відкрити в дереві. */
function problemsOf(r, d) {
  const out = [];
  if (d?.mobile && !r.viewport) out.push({ text: 'Немає meta viewport, тому телефон показує зменшену настільну сторінку' });
  if (r.over) out.push({ text: `Сторінка ширша за екран на ${Math.round(r.over)} px, з'являється бічне прокручування`, items: r.wide });
  if (r.small.count) out.push({ text: `Текст, дрібніший за 12 px: ${r.small.count}`, items: r.small });
  if (d?.mobile && r.taps.count) out.push({ text: `Кнопки й поля, замалі для пальця (менші за 24 px): ${r.taps.count}`, items: r.taps });
  return out;
}
async function inspectScreen() {
  if (sweep) return;
  const [result, { medias }] = await Promise.all([evaluate(SCREEN_CHECK), cdp('CSS.getMediaQueries')]);
  const widths = breakpointsOf(medias.map(m => m.text));
  $('widths').replaceChildren(...widths.length ? [group('Ширини, на яких змінюється розмітка'), el('div', { className: 'chips' }, ...widths.map(w => {
    const b = el('button', { textContent: w + ' px' });
    b.addEventListener('click', () => useDevice({ name: 'Власний розмір', ratio: 1, mobile: false, system: '', ...device && { ratio: device.ratio, mobile: device.mobile, system: device.system }, width: w, height: device?.height ?? 800 }));
    return b;
  }))] : []);
  const list = problemsOf(result, device);
  $('problems').replaceChildren(group(list.length ? 'Що варто виправити на цьому екрані' : 'На цьому екрані недоліків не знайдено'), ...list.map(p => el('div', { className: 'problem' }, p.text, ...(p.items?.first ?? []).map(item => {
    const b = el('button', { textContent: item.label, title: 'Показати в елементах' });
    b.addEventListener('click', async () => { const r = await cdp('Runtime.evaluate', { expression: `document.querySelector(${arg(item.path)})` }); if (r.result.objectId) await revealObject(r.result.objectId); });
    return b;
  }))));
}

/** Послідовно показує сторінку на кожному пристрої, знімає її та шукає недоліки. */
async function checkAll(only) {
  const run = sweep = Date.now(), cards = $('gallery'), button = $('sweep');
  const list = DEVICES.filter(g => !only || g.group === only).flatMap(g => g.list);
  let done = 0, bad = 0;
  cards.replaceChildren(); button.textContent = 'Зупинити';
  try {
    for (const d of list) {
      $('screenState').textContent = `Перевіряю: ${d.name} (${done + 1} з ${list.length})`;
      await emulate(d);
      await new Promise(next => setTimeout(next, 350));
      if (sweep !== run) break;
      const result = await evaluate(SCREEN_CHECK), { cssVisualViewport: v } = await cdp('Page.getLayoutMetrics');
      const { data } = await cdp('Page.captureScreenshot', { format: 'jpeg', quality: 75, captureBeyondViewport: true,
        clip: { x: v.pageX, y: v.pageY, width: v.clientWidth, height: v.clientHeight, scale: Math.min(1, 440 / (v.clientWidth * d.ratio)) } });
      if (sweep !== run) break;
      const problems = problemsOf(result, d);
      done++; if (problems.length) bad++;
      const card = el('button', { className: 'shot', title: 'Відкрити цей екран' }, el('img', { src: 'data:image/jpeg;base64,' + data, alt: '' }), el('b', { textContent: d.name }), el('small', { textContent: `${d.width} × ${d.height}` }),
        ...problems.length ? problems.map(p => el('span', { className: 'bad', textContent: p.text })) : [el('span', { textContent: 'Без недоліків' })]);
      card.addEventListener('click', () => useDevice(d));
      cards.append(card);
    }
  } finally {
    button.textContent = 'Перевірити на всіх екранах';
    if (sweep === run || !sweep) {
      sweep = 0;
      await emulate(device, scaleNow);
      drawState();
      $('screenState').textContent = `Перевірено екранів: ${done}. ` + (bad ? `Недоліки є на ${bad}.` : 'Недоліків не знайдено.') + ' Натисніть знімок, щоб відкрити цей екран.';
    }
  }
}
buildScreens();
panels.screens = async () => { buildScreens.sync(); if (!sweep) { drawState(); await inspectScreen(); } };
on('Page.loadEventFired', () => { if (panel === 'screens') setTimeout(inspectScreen, 400); });
