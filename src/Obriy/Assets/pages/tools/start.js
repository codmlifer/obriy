// Запуск: спершу вмикаємо потрібні частини протоколу, тоді показуємо останню відкриту панель.
(async () => {
  setDock('bottom');
  send('ready');
  await cdp('Page.enable');
  await Promise.all([cdp('Runtime.enable'), cdp('Log.enable'), cdp('Network.enable', { maxPostDataSize: 65536 }), cdp('DOM.enable')]);
  await Promise.all([cdp('CSS.enable'), cdp('Overlay.enable')]);
  await loadDocument();
  if (!panel) { const last = localStorage.getItem('panel'); show(panels[last] || last === 'elements' ? last : 'elements'); }
})();
