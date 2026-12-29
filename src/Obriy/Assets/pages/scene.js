// Краєвиди нової вкладки. Освітлення залежить від справжньої висоти сонця над Україною.
const PLACES = {
  Steppe: { name: 'Степ',
    night: ['#070d24', '#2b3b63', '#24304e', '#141c2e'], glow: ['#3d4f8a', '#ff9d5c', '#a8683c', '#5a3517'], day: ['#2f86cf', '#cfe9f4', '#d6b65a', '#c08a1e'] },
  Carpathians: { name: 'Карпати',
    night: ['#080a20', '#343a70', '#2b3060', '#0b0f22'], glow: ['#3f3a80', '#ff9fb0', '#8d5f97', '#231a3d'], day: ['#4a8fd0', '#dcebf5', '#8fb2cc', '#1f4a48'] },
  Sea: { name: 'Чорне море',
    night: ['#030a1c', '#16405e', '#0f2f49', '#04101f'], glow: ['#27457f', '#ff8f6b', '#6b5476', '#142a4a'], day: ['#1f7fc8', '#c9eef2', '#2f9db5', '#075a7d'] },
  Polissia: { name: 'Полісся',
    night: ['#05120f', '#1f4a45', '#16332d', '#04100c'], glow: ['#31545e', '#f0b36a', '#6d6a45', '#16261b'], day: ['#6ba7b8', '#e6efd8', '#8caf7c', '#23482f'] },
  Kyiv: { name: 'Київ',
    night: ['#0d0716', '#5a2c4e', '#3a1f3c', '#120914'], glow: ['#4a3a78', '#ff8a4c', '#8c4a5c', '#2c1428'], day: ['#5b9bd0', '#f7e2cf', '#b79aa2', '#58404a'] },
};

const rgb = c => [1, 3, 5].map(i => parseInt(c.slice(i, i + 2), 16));
const mix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);
const css = (c, alpha = 1) => `rgba(${c.map(Math.round).join(',')},${alpha})`;
const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v));
const WHITE = [255, 255, 255];

function random(seed) {
  return () => {
    seed = (seed + 0x6d2b79f5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Висота сонця в градусах і його шлях від сходу (0) до заходу (1), широта 49°. */
function sunAt(date) {
  const day = (date - new Date(date.getFullYear(), 0, 0)) / 864e5;
  const summer = date.getTimezoneOffset() < new Date(date.getFullYear(), 0, 1).getTimezoneOffset() ? 1 : 0;
  const hour = date.getHours() + date.getMinutes() / 60 - 12 - summer;
  const rad = Math.PI / 180, lat = 49 * rad;
  const tilt = -23.44 * rad * Math.cos(2 * Math.PI * (day + 10) / 365);
  const half = Math.acos(-Math.tan(lat) * Math.tan(tilt)) / rad / 15;
  const height = Math.asin(Math.sin(lat) * Math.sin(tilt) + Math.cos(lat) * Math.cos(tilt) * Math.cos(hour * 15 * rad)) / rad;
  return { height, path: (hour + half) / (2 * half) };
}

function light(place, height) {
  const p = PLACES[place];
  const at = (from, to, t) => p[from].map((c, i) => mix(rgb(c), rgb(p[to][i]), t));
  return height < 0 ? at('night', 'glow', clamp((height + 11) / 11)) : at('glow', 'day', clamp(height / 13));
}

const ridge = (x, seed, rough) =>
  Math.sin(x * 1.7 + seed) * .5 + Math.sin(x * 3.9 + seed * 2.3) * .28 + Math.sin(x * 9.1 + seed * 4.1) * .13 * rough + Math.sin(x * 21 + seed) * .06 * rough;

function hill(g, w, h, base, size, seed, rough, scale, shift = 0) {
  g.beginPath(); g.moveTo(0, h);
  for (let x = 0; x <= w + 6; x += 6) g.lineTo(x, base - size * (.5 + ridge((x + shift) / w * scale, seed, rough) * .6));
  g.lineTo(w + 6, h); g.closePath(); g.fill();
}

function fir(g, x, y, size) {
  g.beginPath();
  for (let i = 0; i < 4; i++) {
    const top = y - size + size * i * .2, half = size * (.09 + i * .055);
    g.moveTo(x, top); g.lineTo(x + half, top + size * .36); g.lineTo(x - half, top + size * .36);
  }
  g.rect(x - size * .02, y - size * .1, size * .04, size * .12);
  g.fill();
}

function dome(g, x, y, r) { // грушоподібна баня українського бароко: купол, ліхтарик, маківка, хрест
  const bulb = (cy, k) => {
    g.beginPath(); g.moveTo(x - k * .8, cy);
    g.bezierCurveTo(x - k * 1.5, cy - k * .75, x - k * .75, cy - k * 1.15, x - k * .26, cy - k * 1.45);
    g.lineTo(x + k * .26, cy - k * 1.45);
    g.bezierCurveTo(x + k * .75, cy - k * 1.15, x + k * 1.5, cy - k * .75, x + k * .8, cy); g.fill();
  };
  bulb(y, r);
  g.fillRect(x - r * .24, y - r * 1.8, r * .48, r * .45);
  bulb(y - r * 1.75, r * .38);
  g.fillRect(x - r * .05, y - r * 3.05, r * .1, r * .85);
  g.fillRect(x - r * .22, y - r * 2.85, r * .44, r * .1);
}

/**
 * Малює кадр. view: { place, date, time (с), wind (-1…1), look (-1…1), clock }.
 * clock — текст годинника: він стоїть у краєвиді, за переднім планом.
 */
function drawScene(g, w, h, view) {
  const { place, date, time = 0, wind = 0, look = 0, clock = '' } = view;
  const sun = sunAt(date);
  const [top, low, far, near] = light(place, sun.height);
  const night = clamp(-sun.height / 9);
  const horizon = h * .6;
  const rnd = random(PLACES[place].name.length * 97);
  const water = place === 'Sea' || place === 'Polissia' || place === 'Kyiv';

  let paint = g.createLinearGradient(0, 0, 0, horizon);
  paint.addColorStop(0, css(top)); paint.addColorStop(.55, css(mix(top, low, .5))); paint.addColorStop(1, css(low));
  g.fillStyle = paint; g.fillRect(0, 0, w, h);

  if (night > 0) {
    for (let i = 0; i < 150; i++) {
      const x = rnd() * w, y = rnd() ** 1.4 * horizon * .95, r = .4 + rnd() * 1.1, beat = rnd() * 6;
      g.fillStyle = css(WHITE, night * (.35 + .4 * rnd()) * (.75 + .25 * Math.sin(time * 1.3 + beat)));
      g.beginPath(); g.arc(x, y, r, 0, 7); g.fill();
    }
  }

  // Сонце вдень, місяць уночі
  const up = sun.height > -4;
  const orbX = up ? w * (.1 + .8 * clamp(sun.path)) : w * .78;
  const orbY = up ? horizon - sun.height / 65 * horizon * .84 : h * .17;
  const orbR = Math.min(w, h) * (up ? .055 : .036);
  const orb = up ? mix([255, 176, 92], [255, 248, 218], clamp(sun.height / 14)) : [232, 238, 250];
  const halo = g.createRadialGradient(orbX, orbY, orbR * .6, orbX, orbY, orbR * (up ? 9 : 5));
  halo.addColorStop(0, css(orb, up ? .55 : .25)); halo.addColorStop(1, css(orb, 0));
  g.fillStyle = halo; g.fillRect(0, 0, w, horizon + orbR * 4);
  g.fillStyle = css(orb);
  g.beginPath();
  if (up) g.arc(orbX, orbY, orbR, 0, 7);
  else { // серп молодика
    g.arc(orbX, orbY, orbR, -1.9, 1.5);
    g.quadraticCurveTo(orbX + orbR * .85, orbY + orbR * .1, orbX + orbR * Math.cos(-1.9), orbY + orbR * Math.sin(-1.9));
  }
  g.fill();

  // Хмари тонкими пасмами
  for (let i = 0; i < 6; i++) {
    const cw = w * (.16 + rnd() * .22), y = horizon * (.22 + rnd() * .5);
    const x = (rnd() * w * 1.5 + time * (3 + rnd() * 5)) % (w + cw * 2) - cw;
    const cloud = g.createRadialGradient(0, 0, 0, 0, 0, cw);
    cloud.addColorStop(0, css(mix(low, WHITE, .5 * (1 - night)), .34 * (1 - night * .6))); cloud.addColorStop(1, css(low, 0));
    g.save(); g.translate(x, y); g.scale(1, .075); g.fillStyle = cloud; g.beginPath(); g.arc(0, 0, cw, 0, 7); g.fill(); g.restore();
  }

  const sway = look * w * .012;
  const size = Math.min(h * .36, w * .2);

  // Далекий план
  if (place === 'Steppe') {
    g.fillStyle = css(mix(low, far, .55)); hill(g, w, h, horizon + 4, h * .05, 2, 0, 5, sway);
  } else if (place === 'Carpathians') {
    for (let i = 0; i < 3; i++) {
      g.fillStyle = css(mix(low, far, .35 + i * .3)); hill(g, w, h, horizon - h * (.1 - i * .05), h * (.3 - i * .06), 1.3 + i * 2.1, 1, 4 + i * 1.5, sway * (i + 1));
      const mist = g.createLinearGradient(0, horizon - h * (.16 - i * .06), 0, horizon + h * .08);
      mist.addColorStop(0, css(low, 0)); mist.addColorStop(1, css(low, .5));
      g.fillStyle = mist; g.fillRect(0, 0, w, h);
    }
  } else if (place === 'Polissia') {
    g.fillStyle = css(mix(low, far, .6)); hill(g, w, horizon, horizon, h * .1, 5, 1, 14, sway);
    g.fillStyle = css(mix(far, near, .45));
    for (let x = -20; x < w + 20; x += Math.max(9, w * .011)) fir(g, x + rnd() * 8 + sway * 2, horizon + 2, h * (.06 + rnd() * .09));
  } else if (place === 'Kyiv') {
    g.fillStyle = css(mix(low, far, .5)); hill(g, w, horizon, horizon, h * .13, 4, .3, 4, sway);
    city(g, w, h, horizon, mix(far, near, .45), night, rnd, sway * 2);
  }

  if (water) {
    paint = g.createLinearGradient(0, horizon, 0, h);
    paint.addColorStop(0, css(mix(low, far, .6))); paint.addColorStop(.35, css(far)); paint.addColorStop(1, css(near));
    g.fillStyle = paint; g.fillRect(0, horizon, w, h - horizon);
  }

  // Годинник стоїть на обрії
  if (clock) {
    const sky = mix(top, low, .6);
    const bright = (.299 * sky[0] + .587 * sky[1] + .114 * sky[2]) > 150;
    g.font = `600 ${size}px Bahnschrift, "Segoe UI", sans-serif`;
    g.textAlign = 'center'; g.textBaseline = 'alphabetic';
    const base = horizon + (water ? size * .02 : place === 'Steppe' ? size * .015 : -size * .04);
    g.fillStyle = bright ? css(mix(near, [0, 0, 0], .45)) : css(WHITE);
    g.fillText(clock, w / 2, base);
    if (water) {
      g.save(); g.globalAlpha = .2; g.beginPath();
      for (let y = 0, i = 0; y < size; y += 7, i++) g.rect(0, horizon + y + 2, w, 7 - Math.min(5, i * .32));
      g.clip(); g.translate(0, base * 2); g.scale(1, -1);
      g.fillText(clock, w / 2 + Math.sin(time * .9) * 3, base); g.restore();
    }
  }

  // Доріжка світла на воді
  if (water) {
    for (let i = 0; i < 90; i++) {
      const depth = rnd() ** 1.6, y = horizon + 3 + depth * (h - horizon), spread = orbR * (.7 + depth * 5);
      const len = (6 + depth * 46) * (.5 + rnd()), phase = rnd() * 7;
      const x = orbX + (rnd() - .5) * 2 * spread + Math.sin(time * .8 + phase) * 6;
      g.fillStyle = css(orb, (.5 + .4 * Math.sin(time * 1.7 + phase)) * (up ? .55 : .3) * (1 - depth * .5));
      g.fillRect(x - len / 2, y, len, 1 + depth * 2.4);
    }
    for (let i = 0; i < 70; i++) {
      const depth = rnd(), y = horizon + 6 + depth * (h - horizon), len = 14 + depth * 90;
      const x = (rnd() * (w + 200) + time * (4 + depth * 12)) % (w + 200) - 100;
      g.fillStyle = css(low, .13); g.fillRect(x, y, len, 1 + depth);
    }
  }

  // Передній план
  if (place === 'Steppe') wheat(g, w, h, horizon, far, near, low, time, wind);
  else if (place === 'Carpathians') {
    g.fillStyle = css(mix(far, near, .75)); hill(g, w, h, horizon + h * .06, h * .09, 6, .4, 5, sway * 5);
    for (let x = -30; x < w + 30; x += Math.max(12, w * .017)) fir(g, x + rnd() * 14 + sway * 5, horizon + h * (.05 + rnd() * .04), h * (.05 + rnd() * .07));
    g.fillStyle = css(near); hill(g, w, h, horizon + h * .2, h * .12, 9, .4, 4, sway * 9);
    for (let i = 0; i < 26; i++) {
      const side = i % 2 ? 1 : 0, x = side ? w * (1 - rnd() ** 1.5 * .3) : w * rnd() ** 1.5 * .3;
      fir(g, x + sway * 9, h * (.86 + rnd() * .18), h * (.2 + rnd() * .22));
    }
  } else if (place === 'Sea') boat(g, w * .13 + Math.sin(time * .05) * w * .04, horizon + h * .035 + Math.sin(time * 1.1) * 1.5, h * .11, near, mix(low, WHITE, .55), time);
  else if (place === 'Polissia') {
    g.strokeStyle = css(near); g.lineCap = 'round';
    for (let i = 0; i < 120; i++) { // очерет по краях
      const side = i % 2, x = side ? w * (1 - rnd() ** 1.7 * .26) : w * rnd() ** 1.7 * .26, tall = h * (.12 + rnd() * .24);
      const lean = Math.sin(time * .9 + x * .012) * 5 + wind * 22;
      g.lineWidth = 1.6; g.beginPath(); g.moveTo(x, h); g.quadraticCurveTo(x, h - tall * .6, x + lean, h - tall); g.stroke();
      if (i % 5 === 0) { g.lineWidth = 6; g.beginPath(); g.moveTo(x + lean * .82, h - tall * .9); g.lineTo(x + lean, h - tall); g.stroke(); }
    }
    for (let i = 0; i < 34; i++) { // світлячки
      const x = rnd() * w + Math.sin(time * .4 + i) * 26, y = horizon + (rnd() - .25) * h * .4 + Math.cos(time * .5 + i * 2) * 14;
      const glow = night * clamp(Math.sin(time * 1.1 + i * 1.7));
      if (glow <= 0) continue;
      const f = g.createRadialGradient(x, y, 0, x, y, 9);
      f.addColorStop(0, `rgba(226,255,140,${glow})`); f.addColorStop(1, 'rgba(226,255,140,0)');
      g.fillStyle = f; g.fillRect(x - 9, y - 9, 18, 18);
    }
  }
}

function wheat(g, w, h, horizon, far, near, low, time, wind) {
  const rnd = random(7);
  const field = g.createLinearGradient(0, horizon, 0, h);
  field.addColorStop(0, css(far)); field.addColorStop(1, css(near));
  g.fillStyle = field; g.fillRect(0, horizon + 2, w, h - horizon);
  g.lineCap = 'round';
  const rows = 9;
  for (let r = 0; r < rows; r++) {
    const d = r / (rows - 1), y = horizon + h * .02 + d * d * h * .42, tall = h * (.035 + d * .13), step = 5 + d * 9;
    const color = mix(mix(far, low, .3 * (1 - d)), near, d * .9);
    const stems = new Path2D(), ears = new Path2D();
    for (let x = -step * 4; x < w + step * 4; x += step) {
      const px = x + rnd() * step, k = .75 + rnd() * .5;
      const gust = Math.sin(px * .006 - time * 1.25 + d * 2) + .5 * Math.sin(px * .017 - time * 2.1);
      const lean = tall * (.1 + gust * .12 + wind * .55), tipX = px + lean, tipY = y - tall * k;
      stems.moveTo(px, y + tall * .5); stems.quadraticCurveTo(px, y - tall * .3 * k, tipX, tipY);
      ears.moveTo(tipX, tipY); ears.lineTo(tipX + lean * .22 + 1, tipY - tall * .2 * k);
    }
    g.strokeStyle = css(mix(color, [0, 0, 0], .16)); g.lineWidth = .8 + d; g.stroke(stems);
    g.strokeStyle = css(mix(color, low, .3)); g.lineWidth = 2 + d * 4; g.stroke(ears);
  }
}

function boat(g, x, y, s, hull, sail, time) {
  g.save(); g.translate(x, y); g.rotate(Math.sin(time * .9) * .035);
  g.fillStyle = css(sail);
  g.beginPath(); g.moveTo(s * .03, -s); g.quadraticCurveTo(s * .42, -s * .5, s * .44, -s * .14); g.lineTo(s * .03, -s * .14); g.fill();
  g.beginPath(); g.moveTo(-s * .03, -s * .86); g.quadraticCurveTo(-s * .2, -s * .4, -s * .33, -s * .14); g.lineTo(-s * .03, -s * .14); g.fill();
  g.fillStyle = css(hull);
  g.beginPath(); g.moveTo(-s * .44, -s * .08); g.lineTo(s * .52, -s * .08); g.quadraticCurveTo(s * .4, s * .1, s * .2, s * .1); g.lineTo(-s * .28, s * .1); g.fill();
  g.restore();
}

function city(g, w, h, horizon, color, night, rnd, shift) {
  const u = h * .01;
  const windows = [];
  const block = (x, bw, bh) => {
    g.fillRect(x, horizon - bh, bw, bh + 1);
    for (let wy = horizon - bh + u; wy < horizon - u * 1.5; wy += u * 1.7)
      for (let wx = x + u * .7; wx < x + bw - u; wx += u * 1.5) if (rnd() < .42) windows.push([wx, wy]);
  };
  g.fillStyle = css(color);
  for (let x = -20; x < w + 20;) {
    const bw = u * (5 + rnd() * 7), center = (x + bw / 2) / w;
    block(x + shift, bw, h * (center > .05 && center < .3 ? .035 : .06 + rnd() * .16));
    x += bw + rnd() * u * 2;
  }
  // Лавра на схилі: бані та дзвіниця
  const cx = w * .2 + shift, gold = mix([255, 196, 84], color, .25 + night * .25);
  g.fillRect(cx - u * 13, horizon - u * 7, u * 26, u * 8);
  for (const [dx, up, r] of [[-10, 9, 1.8], [-5, 11, 2.2], [0, 14, 3], [5, 11, 2.2], [10, 9, 1.8]]) {
    g.fillStyle = css(color); g.fillRect(cx + u * (dx - r * .75), horizon - u * up, u * r * 1.5, u * up);
    g.fillStyle = css(gold); dome(g, cx + u * dx, horizon - u * up, u * r);
  }
  g.fillStyle = css(color);
  for (const [half, bottom, up] of [[2.8, 0, 9], [2.2, 9, 16], [1.6, 16, 22]]) g.fillRect(cx - u * (19 + half), horizon - u * up, u * half * 2, u * (up - bottom) + 1);
  g.fillStyle = css(gold); dome(g, cx - u * 19, horizon - u * 22, u * 1.7);
  if (night > .05) {
    g.fillStyle = `rgba(255,214,140,${.85 * night})`;
    for (const [x, y] of windows) g.fillRect(x, y, u * .6, u * .75);
    for (const [x, y] of windows) if (y > horizon - u * 6) { g.fillStyle = `rgba(255,190,110,${.16 * night})`; g.fillRect(x, horizon + 2, u * .6, u * 6); }
  }
}
