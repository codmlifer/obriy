// Огляд: швидкість, типові недоліки розмітки, перевірка вигляду на інших екранах.
const METRICS = `(async()=>{
  const nav=performance.getEntriesByType('navigation')[0],all=performance.getEntriesByType('resource');
  const seen=type=>new Promise(r=>{let v=[];try{const o=new PerformanceObserver(l=>v.push(...l.getEntries()));o.observe({type,buffered:true});setTimeout(()=>{v.push(...o.takeRecords());o.disconnect();r(v)},120)}catch{r([])}});
  const [paint,lcp,shift]=await Promise.all([seen('paint'),seen('largest-contentful-paint'),seen('layout-shift')]);
  return {title:document.title,url:location.href,ttfb:nav?.responseStart,ready:nav?.domContentLoadedEventEnd,load:nav?.loadEventEnd,
    fcp:paint.find(e=>e.name==='first-contentful-paint')?.startTime,lcp:lcp.at(-1)?.startTime,cls:shift.filter(e=>!e.hadRecentInput).reduce((s,e)=>s+e.value,0),
    resources:all.length,size:all.reduce((s,e)=>s+e.transferSize,nav?.transferSize??0),nodes:document.querySelectorAll('*').length,scripts:document.scripts.length}})()`;
const CHECKS = `(()=>{const q=s=>[...document.querySelectorAll(s)],named=e=>e.innerText?.trim()||e.getAttribute('aria-label')||e.getAttribute('aria-labelledby')||e.title||e.querySelector('img[alt]:not([alt=""]),svg title');
  const ids=new Map();for(const e of q('[id]'))ids.set(e.id,(ids.get(e.id)??0)+1);
  return [
    ['Сторінка має заголовок (title)',document.title.trim()?0:1],
    ['Мову сторінки вказано в <html lang>',document.documentElement.lang?0:1],
    ['Є опис для пошукових систем',document.querySelector('meta[name=description][content]')?0:1],
    ['Сторінка пристосована до телефонів (meta viewport)',document.querySelector('meta[name=viewport]')?0:1],
    ['Є рівно один заголовок h1',q('h1').length===1?0:1],
    ['Зображення мають опис (alt)',q('img:not([alt])').length,'img:not([alt])'],
    ['Поля форм мають підписи',q('input:not([type=hidden],[type=submit],[type=button],[type=reset],[type=image]),select,textarea').filter(e=>!e.labels?.length&&!e.getAttribute('aria-label')&&!e.getAttribute('aria-labelledby')&&!e.title).length],
    ['Кнопки й посилання мають назву',q('button,a[href]').filter(e=>!named(e)).length],
    ['Ідентифікатори (id) не повторюються',[...ids.values()].filter(n=>n>1).length],
    ['Зображення не більші, ніж потрібно',q('img').filter(i=>i.naturalWidth>i.clientWidth*devicePixelRatio*2.5&&i.clientWidth>0&&i.naturalWidth>400).length],
    ['Незахищених (http) ресурсів на https-сторінці немає',location.protocol==='https:'?q('img[src^="http:"],script[src^="http:"],iframe[src^="http:"]').length:0]]})()`;
const SCREENS = { '': null, 'Телефон, 390 × 844': [390, 844, true], 'Малий телефон, 360 × 640': [360, 640, true], 'Планшет, 820 × 1180': [820, 1180, true], 'Ноутбук, 1366 × 768': [1366, 768, false], 'Великий монітор, 1920 × 1080': [1920, 1080, false] };
const VISION = { none: 'Звичайний зір', blurredVision: 'Розмитий зір', deuteranopia: 'Не розрізняє зелений', protanopia: 'Не розрізняє червоний', tritanopia: 'Не розрізняє синій', achromatopsia: 'Не розрізняє кольори' };
const emulation = { screen: '', scheme: '', vision: 'none' };

function choice(label, options, key, apply) {
  const select = el('select', { ariaLabel: label }, ...Object.entries(options).map(([value, text]) => el('option', { value, textContent: text })));
  select.value = emulation[key];
  select.addEventListener('change', () => { emulation[key] = select.value; apply(select.value); });
  return select;
}
const good = (value, limit) => value === undefined ? '' : value <= limit ? ' — добре' : value <= limit * 2 ? ' — можна швидше' : ' — повільно';

panels.overview = async () => {
  const [m, checks] = await Promise.all([evaluate(METRICS), evaluate(CHECKS)]);
  const shot = el('button', { textContent: 'Знімок видимої частини' }), full = el('button', { textContent: 'Знімок усієї сторінки' }), again = el('button', { textContent: 'Виміряти ще раз' });
  shot.addEventListener('click', () => capture(false)); full.addEventListener('click', () => capture(true)); again.addEventListener('click', panels.overview);
  const bad = checks.filter(([, n]) => n).length;
  $('overview').replaceChildren(
    el('h2', { textContent: 'Перевірити вигляд' }),
    el('div', { className: 'actions' },
      choice('Розмір екрана', Object.fromEntries(Object.keys(SCREENS).map(k => [k, k || 'Екран як є'])), 'screen', setScreen),
      choice('Тема', { '': 'Тема як у браузері', light: 'Світла тема', dark: 'Темна тема' }, 'scheme', value => cdp('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value }] })),
      choice('Зір', VISION, 'vision', type => cdp('Emulation.setEmulatedVisionDeficiency', { type })), shot, full),
    el('h2', { textContent: 'Швидкість завантаження' }),
    pairs({ 'Відповідь сервера': duration(m.ttfb) + good(m.ttfb, 800), 'Перший вміст': m.fcp ? duration(m.fcp) + good(m.fcp, 1800) : 'немає даних', 'Головний вміст (LCP)': m.lcp ? duration(m.lcp) + good(m.lcp, 2500) : 'немає даних',
      'Стрибки розмітки (CLS)': m.cls.toFixed(3).replace('.', ',') + (m.cls <= .1 ? ' — добре' : ' — помітні'), 'Готовність розмітки': duration(m.ready), 'Повне завантаження': m.load ? duration(m.load) : 'ще триває',
      'Ресурсів': m.resources, 'Передано': bytes(m.size), 'Елементів на сторінці': m.nodes }),
    el('div', { className: 'actions' }, again),
    el('h2', { textContent: bad ? `Що варто виправити: ${bad}` : 'Недоліків не знайдено' }),
    el('ul', {}, ...[...checks].sort((a, b) => !!b[1] - !!a[1]).map(([text, n, selector]) => {
      const li = el('li', { className: n ? 'bad' : '' }, el('span', { textContent: text }));
      if (n && selector) {
        const go = el('button', { textContent: `Показати (${n})` });
        go.addEventListener('click', async () => { const r = await cdp('Runtime.evaluate', { expression: `document.querySelector(${arg(selector)})` }); if (r.result.objectId) revealObject(r.result.objectId); });
        li.append(go);
      } else li.append(el('span', { textContent: n > 1 ? `ні (${n})` : n ? 'ні' : 'так' }));
      return li;
    })));
};
async function setScreen(name) {
  const s = SCREENS[name];
  if (!s) { await cdp('Emulation.clearDeviceMetricsOverride'); await cdp('Emulation.setTouchEmulationEnabled', { enabled: false }); return; }
  await cdp('Emulation.setDeviceMetricsOverride', { width: s[0], height: s[1], deviceScaleFactor: 0, mobile: s[2] });
  await cdp('Emulation.setTouchEmulationEnabled', { enabled: s[2] });
}
async function capture(whole) {
  await quiet(cdp('Overlay.hideHighlight'));
  const { data } = await cdp('Page.captureScreenshot', { format: 'png', captureBeyondViewport: whole, ...(whole ? { clip: await pageClip() } : {}) });
  const bytesOf = Uint8Array.from(atob(data), c => c.charCodeAt(0)), url = URL.createObjectURL(new Blob([bytesOf], { type: 'image/png' }));
  el('a', { href: url, download: `Знімок ${new Date().toLocaleString('sv').replaceAll(':', '-')}.png` }).click();
  setTimeout(() => URL.revokeObjectURL(url), 30000);
}
async function pageClip() {
  const { cssContentSize: s } = await cdp('Page.getLayoutMetrics');
  return { x: 0, y: 0, width: s.width, height: Math.min(s.height, 16000), scale: 1 };
}
on('Page.loadEventFired', () => { if (panel === 'overview') setTimeout(panels.overview, 300); });
