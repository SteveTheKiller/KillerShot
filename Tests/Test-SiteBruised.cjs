// Blood, Greed and Cyanotic are three colors of Bruised. Whoever has one of them saved on the site keeps exactly its colors, from
// the first paint on, and the saved word stays until they pick something. Hidden Edge and Firefox, no server, nothing from outside.
//   node Tests\Test-SiteBruised.cjs <folder with the playwright package> [folder for pictures]
const { chromium, firefox } = require(process.argv[2]);
const fs = require('fs');
const path = require('path');
const site = path.resolve(__dirname, '../shot-landing'), host = 'http://site.test/';
const pages = ['index', 'help', 'about', 'mcp', 'technical'];
const old = {
  blood: { color: 'red', bg: '#4c2328', surface: '#2c1012', panel: '#2c1012', sidebar: '#240c0d', canvas: '#4c2328', border: '#361619', 'pane-border': '#3a1a1d', dragline: '#3e1e21', accent: '#f8c99e', 'accent-text': '#2c1012', text: '#fffde8', text2: '#b09e9c', muted: '#f8c99e', 'footer-text': '#b09e9c', grain: '0.32', 'btn-text': '#2c1012', chrome: '#240c0d', modal: '#160607', 'sel-top': '#f8c99e', 'sel-foot': '#d0a884', 'sel-text': '#2c1012', 'sel-tint': '30%' },
  greed: { color: 'green', bg: '#00462d', surface: '#002e1c', panel: '#002e1c', sidebar: '#002115', canvas: '#00462d', border: '#07371f', 'pane-border': '#07371f', dragline: '#0b3b23', accent: '#e0d49a', 'accent-text': '#002e1c', text: '#fffde8', text2: '#b4b7aa', muted: '#e0d49a', 'footer-text': '#b4b7aa', grain: '0.26', 'btn-text': '#002e1c', chrome: '#002115', modal: '#00140c', 'sel-top': '#e0d49a', 'sel-foot': '#bcb281', 'sel-text': '#002e1c', 'sel-tint': '30%' },
  cyanotic: { color: 'blue', bg: '#003a5a', surface: '#00263a', panel: '#00263a', sidebar: '#001a28', canvas: '#003a5a', border: '#093250', 'pane-border': '#093250', dragline: '#0d3654', accent: '#e0d49a', 'accent-text': '#00263a', text: '#fffde8', text2: '#adb4bb', muted: '#e0d49a', 'footer-text': '#adb4bb', grain: '0.26', 'btn-text': '#00263a', chrome: '#001a28', modal: '#000f1a', 'sel-top': '#e0d49a', 'sel-foot': '#bcb281', 'sel-text': '#00263a', 'sel-tint': '30%' },
};
let failed = 0;
function say(what, wrong) { console.log((wrong ? 'FAIL: ' : 'PASS: ') + what + (wrong ? ': ' + wrong : '')); if (wrong) failed++; }

(async () => {
  for (const [kind, start] of [['Edge', () => chromium.launch({ channel: 'msedge', headless: true })], ['Firefox', () => firefox.launch({ headless: true })]]) {
    const browser = await start();
    // A visitor with these things saved. early: the page's own script never comes, so what shows is the first paint.
    async function visit(saved, early) {
      const context = await browser.newContext({ viewport: { width: 1280, height: 800 } }), page = await context.newPage();
      await page.route('**/*', route => {
        const url = new URL(route.request().url()), file = path.join(site, decodeURIComponent(url.pathname));
        if (url.href === host + 'empty') return route.fulfill({ contentType: 'text/html', body: '<p>empty</p>' });
        if (url.origin + '/' !== host || early && /\/kst\.js$/.test(url.pathname) || !fs.existsSync(file)) return route.abort();
        return route.fulfill({ path: file });
      });
      await page.goto(host + 'empty');
      await page.evaluate(s => Object.entries(s).forEach(([k, v]) => localStorage.setItem(k, v)), saved);
      return { page, open: name => page.goto(host + name + '.html', { waitUntil: 'load' }), end: () => context.close() };
    }
    const colors = (page, names) => page.evaluate(names => { const s = getComputedStyle(document.documentElement); return Object.fromEntries(names.map(n => [n, s.getPropertyValue('--' + n).trim().toLowerCase().replace(/^\./, '0.')])); }, names);
    const store = page => page.evaluate(() => Object.fromEntries(Object.entries(localStorage)));
    const on = page => page.evaluate(() => document.documentElement.getAttribute('data-theme') + ' ' + document.documentElement.getAttribute('data-bruised'));
    async function off(page, name) {
      const { color, ...want } = old[name], got = await colors(page, Object.keys(want));
      const wrong = Object.keys(want).filter(n => got[n] !== want[n]).map(n => '--' + n + ' ' + got[n] + ', was ' + want[n]);
      return await on(page) !== 'bruised ' + color ? 'it is ' + await on(page) : wrong.slice(0, 3).join('; ');
    }
    const other = { 'kshot-av': '#E8962C|#F29A28', 'kshot-accent': 'orange' };

    for (const name of Object.keys(old)) {
      for (const early of [true, false]) {
        const wrong = [], v = await visit({ 'kshot-theme': name, ...other, 'kshot-br-accent': 'purple' }, early);
        for (const p of pages) { await v.open(p); const w = await off(v.page, name); if (w) wrong.push(p + ' ' + w); }
        say(`${kind}, ${name}: ${early ? 'the first paint' : 'the running site'} has its colors on all five pages`, wrong[0]);
        const s = await store(v.page);
        if (!early) say(`${kind}, ${name}: the saved word stays, and Dark's color too`, s['kshot-theme'] === name && s['kshot-accent'] === 'orange' ? '' : JSON.stringify(s));
        await v.end();
      }
      const v = await visit({ 'kshot-theme': name, ...other });
      const pick = (attribute, value) => v.page.evaluate(([a, n]) => document.querySelector((a === 'theme' ? '.swatch' : '.acc') + '[data-' + a + '="' + n + '"]').click(), [attribute, value]);
      await v.open('index');
      await pick('theme', 'dark');
      const dark = (await colors(v.page, ['accent'])).accent;
      await pick('theme', 'bruised');
      say(`${kind}, ${name}: Dark in orange and back to Bruised`, dark !== '#e8962c' ? 'Dark has ' + dark : await off(v.page, name));
      await v.end();
      const w = await visit({ 'kshot-theme': name, ...other });
      await w.open('index');
      await w.page.evaluate(() => document.querySelector('.acc[data-accent="purple"]').click());
      await w.open('help');
      say(`${kind}, ${name}: another color is still there on the next page`, await on(w.page) === 'bruised purple' ? '' : 'it is ' + await on(w.page));
      await w.end();
    }

    const v = await visit({ 'kshot-theme': 'bruised', ...other });
    await v.open('index');
    say(`${kind}: Bruised starts in red`, await off(v.page, 'blood'));
    const seen = { page: new Set(), dot: new Set(), piece: new Set() }, unread = [];
    for (const color of ['red', 'orange', 'yellow', 'green', 'teal', 'blue', 'purple', 'magenta']) {
      await v.page.evaluate(c => document.querySelector('.acc[data-accent="' + c + '"]').click(), color);
      seen.page.add((await colors(v.page, ['bg'])).bg);
      const [dot, piece] = await v.page.evaluate(c => [getComputedStyle(document.querySelector('.acc[data-accent="' + c + '"]')).backgroundColor, getComputedStyle(document.querySelector('.tgrp .sw-bruised') || document.body).backgroundColor], color);
      seen.dot.add(dot); seen.piece.add(piece);
      const got = await colors(v.page, ['bg', 'surface', 'sidebar', 'modal', 'text', 'text2', 'muted', 'accent', 'btn-text', 'accent-text']);
      const light = h => { const [r, g, b] = [1, 3, 5].map(i => { const x = parseInt(h.substr(i, 2), 16) / 255; return x <= .03928 ? x / 12.92 : Math.pow((x + .055) / 1.055, 2.4); }); return .2126 * r + .7152 * g + .0722 * b; };
      const contrast = (a, b) => { const [hi, lo] = [light(a), light(b)].sort((x, y) => y - x); return (hi + .05) / (lo + .05); };
      for (const [words, under] of [['text', 'bg'], ['text2', 'bg'], ['text2', 'surface'], ['muted', 'bg'], ['accent', 'bg'], ['accent', 'modal'], ['btn-text', 'accent']]) if (!(contrast(got[words], got[under]) >= 4.5)) unread.push(`${color} ${words} on ${under}`);
      if (process.argv[3] && kind === 'Firefox') { fs.mkdirSync(process.argv[3], { recursive: true }); await v.page.screenshot({ path: path.join(process.argv[3], color + '.png') }); }
    }
    say(`${kind}: eight pages, eight dots and eight pieces in the theme menu that differ`, seen.page.size === 8 && seen.dot.size === 8 && seen.piece.size === 8 ? '' : `${seen.page.size}, ${seen.dot.size} and ${seen.piece.size}`);
    say(`${kind}: words can be read in all eight`, unread.slice(0, 4).join('; '));
    await v.end();

    // Sepulchre had one color, teal, and has eight now.
    const sepulchre = { accent: '#8ccac8', bg: '#3a352f', sidebar: 'linear-gradient(90deg,#25282b 0%,#2c5458 100%)', 'sel-top': '#487074', 'sel-foot': '#204a4d' };
    for (const early of [true, false]) {
      const s = await visit({ 'kshot-theme': 'sepulchre', ...other }, early), wrong = [];
      for (const p of pages) {
        await s.open(p);
        const got = await colors(s.page, Object.keys(sepulchre)), mark = await s.page.evaluate(() => document.documentElement.getAttribute('data-sepulchre'));
        for (const n of Object.keys(sepulchre)) if (got[n].replace(/,\s+/g, ',') !== sepulchre[n]) wrong.push(`${p} --${n} ${got[n]}`);
        if (mark !== 'teal') wrong.push(p + ' is marked ' + mark);
      }
      say(`${kind}, Sepulchre: ${early ? 'the first paint' : 'the running site'} is teal as it was, whatever Dark has`, wrong[0]);
      if (!early) {
        const all = new Set(), windows = new Set();
        for (const color of ['red', 'orange', 'yellow', 'green', 'teal', 'blue', 'purple', 'magenta']) {
          await s.page.evaluate(c => document.querySelector('.acc[data-accent="' + c + '"]').click(), color);
          windows.add((await colors(s.page, ['sidebar'])).sidebar);
          all.add(await s.page.evaluate(c => getComputedStyle(document.querySelector('.acc[data-accent="' + c + '"]')).backgroundColor, color));
        }
        await s.open('help');
        say(`${kind}, Sepulchre: eight windows and eight dots that differ`, all.size === 8 && windows.size === 8 ? '' : `${windows.size} and ${all.size}`);
        say(`${kind}, Sepulchre: the last color is still there on the next page`, await s.page.evaluate(() => document.documentElement.getAttribute('data-sepulchre')) === 'magenta' ? '' : 'it is gone');
      }
      await s.end();
    }

    // Mourning starts in lavender. Seven of its colors have a light window around a dark page.
    const bars = { red: '209, 151, 161', orange: '219, 166, 130', yellow: '219, 205, 136', green: '156, 185, 153', teal: '153, 206, 194', blue: '158, 197, 225', purple: '105, 96, 124', magenta: '200, 158, 195' };
    for (const early of [true, false]) for (const color of [null, ...Object.keys(bars)]) {
      const s = await visit({ 'kshot-theme': 'mourning', ...other, ...(color ? { 'kshot-mo-accent': color } : {}) }, early), name = color || 'purple', wrong = [];
      for (const p of pages) {
        await s.open(p);
        const got = await s.page.evaluate(() => {
          const look = q => { const c = getComputedStyle(document.querySelector(q)); return Object.fromEntries(['bg', 'text', 'text2', 'muted', 'accent', 'modal', 'surface'].map(n => [n, c.getPropertyValue('--' + n).trim()])); };
          return { mark: document.documentElement.getAttribute('data-mourning'), bar: getComputedStyle(document.querySelector('.topbar')).backgroundColor, window: look('html'), page: look('.content'), image: document.querySelector('img.wm-logo').getAttribute('src'), dots: [...document.querySelectorAll('.acc')].map(d => getComputedStyle(d).backgroundColor) };
        });
        if (got.mark !== name) wrong.push(`${p} is marked ${got.mark}`);
        if (got.bar !== `rgb(${bars[name]})`) wrong.push(`${p} has a bar in ${got.bar}`);
        if (!/^#f/i.test(got.page.text) || (name === 'purple') !== (got.window.text === got.page.text)) wrong.push(`${p} has words in ${got.window.text} and ${got.page.text}`);
        for (const at of ['window', 'page']) for (const [words, under] of [['text', 'bg'], ['text2', 'bg'], ['muted', 'bg'], ['accent', 'bg'], ['text', 'modal'], ['text', 'surface']]) {
          const light = h => { const [r, g, b] = [1, 3, 5].map(i => { const x = parseInt(h.substr(i, 2), 16) / 255; return x <= .03928 ? x / 12.92 : Math.pow((x + .055) / 1.055, 2.4); }); return .2126 * r + .7152 * g + .0722 * b; };
          const [lo, hi] = [light(got[at][words]), light(got[at][under])].sort((x, y) => x - y);
          if (!((hi + .05) / (lo + .05) >= 4.5)) wrong.push(`${p} ${words} on ${under} in the ${at}`);
        }
        if (!early && (!new RegExp(`-mourning-${name}\\.svg$`).test(got.image) || !fs.existsSync(path.join(site, got.image)))) wrong.push(`${p} has the name ${got.image}`);
        if (!early && new Set(got.dots).size !== 8) wrong.push(`${p} has ${new Set(got.dots).size} dots`);
      }
      say(`${kind}, Mourning in ${color || 'no saved color'}: ${early ? 'the first paint' : 'the running site'}, all five pages`, wrong[0]);
      if (!early && !color) {
        await s.page.evaluate(() => document.querySelector('.acc[data-accent="teal"]').click());
        await s.open('help');
        const mark = await s.page.evaluate(() => document.documentElement.getAttribute('data-mourning')), kept = await store(s.page);
        say(`${kind}, Mourning: the last color is still there on the next page, and Dark's stays`, mark === 'teal' && kept['kshot-accent'] === 'orange' ? '' : mark + ' ' + JSON.stringify(kept));
      }
      await s.end();
    }
    await browser.close();
  }
  console.log(failed ? failed + ' failed' : 'PASS');
  process.exit(failed ? 1 : 0);
})();
