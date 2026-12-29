const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs'), path = require('node:path'), vm = require('node:vm');
const { bytes, duration, shortName, toCurl, styleText, overridden, highlight, breakpointsOf, deviceAgent } = require('../../src/Obriy/Assets/pages/tools/util.js');

test('розміри й тривалість', () => {
  assert.equal(bytes(0), '0 Б'); assert.equal(bytes(1536), '1,5 КБ'); assert.equal(bytes(1048576), '1 МБ'); assert.equal(bytes(undefined), '');
  assert.equal(duration(12.4), '12 мс'); assert.equal(duration(1500), '1,50 с'); assert.equal(duration(-1), '');
});
test('коротка назва ресурсу', () => {
  assert.equal(shortName('https://a.com/x/app.js?v=2'), 'app.js?v=2');
  assert.equal(shortName('https://a.com/'), 'a.com');
  assert.equal(shortName('щось'), 'щось');
});
test('cURL екранує лапки, тож команда не виконає чужого коду', () => {
  const text = toCurl({ url: "https://a.com/'$(id)", method: 'POST', headers: { ':path': '/', 'X-A': "b'c" }, postData: "it's" });
  assert.equal(text, "curl 'https://a.com/'\\''$(id)' \\\n  -X 'POST' \\\n  -H 'X-A: b'\\''c' \\\n  --data-raw 'it'\\''s'");
});
test('вимкнена властивість стає коментарем', () => {
  assert.equal(styleText([{ name: 'color', value: 'red', important: true }, { name: 'top', value: '0', disabled: true }, { name: ' ', value: 'x' }]),
    'color: red !important; /* top: 0; */');
});
test('перекриті властивості', () => {
  const a = { name: 'color', value: 'red' }, b = { name: 'color', value: 'blue', important: true }, c = { name: 'top', value: '1' }, off = { name: 'top', value: '2', disabled: true };
  assert.deepEqual([...overridden([[a, off], [b, c]])], [a]);
});
test('підсвічування не змінює тексту', () => {
  const line = "const a = 'б\\'в' + 12; // return";
  const parts = highlight(line);
  assert.equal(parts.map(p => p[1]).join(''), line);
  assert.deepEqual(parts.filter(p => p[0]).map(p => p[0]), ['k', 's', 'd', 'c']);
});
test('ширини з медіазапитів', () => {
  assert.deepEqual(breakpointsOf(['(max-width: 600px)', 'screen and (min-width:48em)', '(400px <= width <= 900px)', '(width > 1200px)', 'print', '(min-height: 500px)']), [400, 600, 768, 900, 1200]);
});
test('назва браузера відповідає пристрою', () => {
  const own = 'Mozilla/5.0 (Windows NT 10.0) Chrome/143.0.0.0 Safari/537.36';
  assert.match(deviceAgent({ system: 'ios' }, own).userAgent, /iPhone/);
  assert.match(deviceAgent({ system: 'android', name: 'x' }, own).userAgent, /Chrome\/143\.0\.0\.0 Mobile/);
  assert.doesNotMatch(deviceAgent({ system: 'tablet', name: 'x' }, own).userAgent, /Mobile/);
  assert.equal(deviceAgent({ system: '' }, own).userAgent, '');
  // Рушій відхиляє назву моделі з кирилицею
  assert.equal(deviceAgent({ system: 'android', name: 'Galaxy Z Fold, складений' }, own).userAgentMetadata.model, 'Galaxy Z Fold');
});
test('усі сторінки посилаються на наявні файли, а скрипти без синтаксичних помилок', () => {
  const root = path.join(__dirname, '../../src/Obriy/Assets/pages');
  for (const page of fs.readdirSync(root).filter(f => f.endsWith('.html'))) {
    const html = fs.readFileSync(path.join(root, page), 'utf8');
    // Скрипти однієї сторінки мають спільну область: разом виявимо й повторні оголошення
    const code = [...html.matchAll(/(?:src|href)="([^"]+\.(?:js|css))"/g)].map(m => [m[1], fs.readFileSync(path.join(root, m[1]), 'utf8')]).filter(([f]) => f.endsWith('.js')).map(([, t]) => t).join('\n');
    new vm.Script(code, { filename: page });
  }
});
