// One paused GSAP timeline. render.mjs calls seek(t) for every frame. A bar is 2 s, so cuts land on the beat.
// index.html?cut=store selects the Microsoft Store trailer. It reuses some launch blocks at other times and adds its own.
const STORE = new URLSearchParams(location.search).get('cut') === 'store';
const BAR = 2, BEAT = .5, END = STORE ? 48 : 66;
// Launch time of a block -> trailer time. The trailer omits a block that is not in this list.
const PLACE = { 0: 5, 15: 11, 23: 21, 27: 25, 34: 32, 41: 39 };
const film = document.getElementById('film'), wipe = document.getElementById('wipe');
const root = gsap.timeline({ paused: true });
// Each scene is written on its own clock. block() places it in the film: scene time `from` lands on film time `to`.
let R = t => t, S = t => t, speed = 1;
function block(from, to, rate, build, storeOnly = false) {
  if (storeOnly !== STORE) { if (storeOnly || !(to in PLACE)) return; to = PLACE[to]; }
  R = t => to + (t - from) / rate; S = t => from + (t - to) * rate; speed = rate; build(); R = S = t => t; speed = 1;
}
const vars = v => ({ ...v, duration: (v.duration ?? .5) / speed, ...(v.stagger ? { stagger: v.stagger / speed } : {}) });
const tl = {
  set(e, v, at) { root.set(e, v, R(at)); return tl; }, to(e, v, at) { root.to(e, vars(v), R(at)); return tl; },
  from(e, v, at) { root.from(e, vars(v), R(at)); return tl; }, fromTo(e, a, b, at) { root.fromTo(e, a, vars(b), R(at)); return tl; } };
const shots = [], allHooks = [];
const hooks = { push(fn) { const s = S; allHooks.push(t => fn(s(t))); } };
const el = (parent, cls, html = '', style = {}) => {
  const e = document.createElement('div'); e.className = cls; e.innerHTML = html;
  Object.assign(e.style, style); parent.append(e); return e; };
const px = (left, top, extra = {}) => ({ left: left + 'px', top: top + 'px', ...extra });
const mark = (clip, label, n = 0) => MARKS[clip].filter(m => m.label === label)[n];
const ed = clip => { const m = mark(clip, 'editor'); return { x: m.x, y: m.y, w: m.w, h: m.h }; };

function scene(start, end, color) {
  const s = el(film, 'scene'); s.style.setProperty('--c', `var(--${color})`); s.style.zIndex = Math.round(R(start) * 10);
  tl.set(s, { visibility: 'visible' }, start).set(s, { visibility: 'hidden' }, end);
  return s;
}
// A shot shows source rectangle `cam` of a recorded clip. Animating cam moves the camera at full source resolution.
function shot(parent, clip, box, cam, map, from, to) {
  const d = el(parent, 'shot', '', { ...px(box.x, box.y), width: box.w + 'px', height: box.h + 'px' });
  const img = new Image(); d.append(img);
  const local = S, o = { d, img, clip, box, cam: { ...cam }, map: t => map(local(t)), from: R(from), to: R(to) }; shots.push(o); return o;
}
const camFor = (r, w, h, pad = 0) => { const z = r.w + pad * 2; return { x: r.x - pad, y: r.y - pad, w: z }; };
const lines = (parent, list, x, y, size, at, out, extra = {}) => {
  const b = el(parent, 'big', list.map(l => `<span class="line"><span>${l}</span></span>`).join(''), px(x, y, { fontSize: size + 'px', ...extra }));
  tl.from(b.querySelectorAll('.line>span'), { yPercent: 135, duration: .55, ease: 'power4.out', stagger: .09 }, at);
  if (out) tl.to(b, { opacity: 0, y: -24, duration: .22, ease: 'power2.in' }, out);
  return b;
};
const fadeUp = (e, at, out) => { tl.from(e, { opacity: 0, y: 26, duration: .45, ease: 'power3.out' }, at); if (out) tl.to(e, { opacity: 0, duration: .2 }, out); return e; };
// Signature cut: a caret crosses the screen and uncovers the next scene.
function caretCut(next, t, color, dir = 1) {
  const d = .5, a = t - d / 2, w = { p: 0 };
  tl.set(next, { visibility: 'visible' }, a);
  hooks.push(now => {
    if (now < a || now > a + d) return false;
    const u = gsap.parseEase('power3.inOut')((now - a) / d), x = dir > 0 ? u * 1942 - 22 : 1920 - u * 1942;
    wipe.style.cssText = `visibility:visible;background:var(--${color});transform:translateX(${x}px);box-shadow:0 0 90px 12px var(--${color})`;
    next.style.clipPath = dir > 0 ? `inset(0 ${1920 - Math.max(0, x)}px 0 0)` : `inset(0 0 0 ${Math.min(1920, x + 22)}px)`;
    return true;
  });
  hooks.push(now => { if (now > a + d) next.style.clipPath = 'none'; return false; });
}

// ---- 47 s: one tag ----
block(0, 47, 1.000000, () => {
  const s = scene(0, 4.3, 'blue'); s.style.setProperty('--c', 'transparent');
  const parts = [['<', 'dim'], ['code:CodeEditorControl', 'teal'], [' x:Name', 'blue'], ['=', 'dim'], ['"Editor"', 'rust'], [' />', 'dim']];
  const tag = el(s, '', parts.map(([t, c]) => [...t].map(ch => `<i style="color:var(--${c})">${ch.replace('<', '&lt;')}</i>`).join('')).join('')); tag.id = 'tag';
  const chars = [...tag.querySelectorAll('i')], caret = el(s, 'caret', '', { top: '482px', height: '80px', left: 0 });
  window.KEYS = chars.map((_, i) => +(0.8 + i * 1.75 / chars.length + (i % 5 === 0 ? .02 : 0)).toFixed(3));
  hooks.push(now => {
    if (now > 4.3) return false;
    let n = 0; chars.forEach((c, i) => { const on = now >= KEYS[i]; c.style.visibility = on ? 'visible' : 'hidden'; if (on) n++; });
    const at = n ? chars[n - 1].getBoundingClientRect().right : chars[0].getBoundingClientRect().left;
    const typing = now > KEYS[0] && now < KEYS.at(-1) + .3;
    caret.style.left = at + 4 + 'px';
    caret.style.opacity = typing || (now * 1.9 % 1) < .55 || now > 3.4 ? 1 : 0;
    return false;
  });
  tl.to(tag, { opacity: 0, duration: .3, ease: 'power2.in' }, 3.55)
    .to(caret, { scaleY: 16, duration: .4, ease: 'power4.in' }, 3.5);
  tl.to(caret, { x: 0, scaleX: 700, duration: .22, ease: 'power3.in' }, 3.88);
});

// ---- 51 s: the payoff, then the Playground app ----
block(51, 51, 1, () => {
  const s = scene(51, 56.3, 'blue'); s.style.setProperty('--gx', '50%'); s.style.setProperty('--gy', '60%');
  const flash = el(s, '', '', { position: 'absolute', inset: 0, background: 'var(--ink)', zIndex: 9 });
  tl.to(flash, { opacity: 0, duration: .45, ease: 'power2.out' }, 51);
  lines(s, ['One line of XAML.'], 0, 80, 92, 51.1, 52.7, { width: '1920px', textAlign: 'center' });
  lines(s, ['Every feature, live, with its code.'], 0, 80, 92, 52.95, 0, { width: '1920px', textAlign: 'center' });
  const src = mark('home', 'source').t, open = mark('home', 'open').t;
  const w = shot(s, 'home', { x: 210, y: 236, w: 1500, h: 844 }, { x: 0, y: 0, w: 2218 },
    t => t < 52.9 ? .65 + (t - 51) * .95 : t < 53.25 ? open + .12 + (t - 52.9) : src - .1 + (t - 53.25) * 1.05, 51, 56.3);
  tl.fromTo(w.d, { rotationX: 48, y: 420, scale: .86 }, { rotationX: 6, y: 0, scale: 1, duration: 1.2, ease: 'expo.out' }, 51)
    .to(w.d, { rotationX: 0, duration: .8, ease: 'power2.inOut' }, 52.6)
    .to(w.cam, { x: 430, y: 235, w: 1760, duration: .8, ease: 'power3.inOut' }, 52.9);
});

// ---- 10 s: native ----
block(8, 10, 1.200000, () => {
  const s = scene(8, 14.3, 'teal'); caretCut(s, 8, 'teal'); s.style.setProperty('--gx', '10%');
  const e = ed('typing'), k0 = mark('typing', 'type').t, k1 = mark('typing', 'typed').t;
  const w = shot(s, 'typing', { x: 700, y: 120, w: 1310, h: 840 }, { x: e.x, y: e.y, w: 1160 }, t => k0 - .1 + (t - 8.2) * (k1 - k0 + .5) / 5.5, 7.7, 14.3);
  tl.from(w.d, { x: 160, rotationY: -16, duration: 1.3, ease: 'expo.out' }, 7.9)
    .to(w.cam, { w: 1230, duration: 5, ease: 'sine.inOut' }, 9);
  lines(s, ['Native.'], 100, 330, 156, 8.15);
  [['Drawn with Win2D', 9.5], ['Compiled with Native AOT', 10.5], ['No WebView2 inside', 11.5]].forEach(([t, at], i) =>
    fadeUp(el(s, 'sub', t, px(108, 530 + i * 58, { fontSize: '37px' })), at));
});

// ---- 15 s: languages ----
block(14, 15, 1.000000, () => {
  const s = scene(14, 19.3, 'pink'); caretCut(s, 14, 'pink', -1);
  const L = MARKS.languages.filter(m => m.label.startsWith('lang:')), e = ed('languages'), t0 = 14.2, step = .22, last = t0 + (L.length - 1) * step;
  const at = t => Math.max(0, Math.min(L.length - 1, Math.floor((t - t0) / step)));
  const w = shot(s, 'languages', { x: 800, y: 150, w: 1210, h: 780 }, { x: e.x, y: e.y, w: 1130 }, t => t < last ? L[at(t)].t + .2 : L.at(-1).t + .1 + (t - last), 13.7, 19.3);
  tl.fromTo(w.d, { rotationY: -11 }, { rotationY: -5, duration: 5, ease: 'none' }, 14)
    // Blood is the last language. Pull back to show the splat.
    .to(w.cam, { x: 440, y: 88, w: 1800, duration: .7, ease: 'power3.inOut' }, last + .1).to(w.d, { x: -150, duration: .7, ease: 'power3.inOut' }, last + .1);
  const name = el(s, 'big', '', px(100, 420, { fontSize: '124px' })), count = el(s, 'sub mono', '', px(108, 350, { color: 'var(--c)' }));
  fadeUp(el(s, 'sub', 'Highlighted out of the box.<br>Bring your own lexer for the rest.', px(108, 590)), 14.4);
  hooks.push(t => { const i = at(t), u = Math.min(1, Math.max(0, (t - t0 - i * step) / .16));
    name.textContent = L[i].label.slice(5); name.style.color = i === L.length - 1 ? '#f0525c' : ''; name.style.transform = `translateY(${(1 - u) ** 3 * 34}px)`;
    count.textContent = `${String(i + 1).padStart(2, '0')} / ${L.length}`; return false; });
});

// ---- 0-8 s: interrupt, hook, proof, open loop. One unbroken take of 50,000 lines at real speed. ----
const scrollShot = (s, map, from, to) => { const e = ed('scroll');
  const w = shot(s, 'scroll', { x: -40, y: -40, w: 2000, h: 1160 }, { x: e.x, y: e.y + 20, w: 1240 }, map, from, to);
  w.d.style.borderRadius = 0; w.d.style.transform = 'scale(1.02)'; return w; };
const SCROLL = mark('scroll', 'scroll').t, BOTTOM = mark('scroll', 'bottom').t, LEAD = 2.6;
block(0, 0, 1, () => {
  const s = scene(0, STORE ? 6.3 : 8.3, 'sand'), w = scrollShot(s, t => SCROLL + LEAD + t, STORE ? -.3 : 0, 8.3);
  if (STORE) caretCut(s, 0, 'sand');
  tl.fromTo(w.d, { rotationZ: 0, scale: 1.02 }, { rotationZ: -2.2, scale: 1.12, duration: 2.6, ease: 'sine.inOut' }, .2)
    .to(w.d, { rotationZ: 0, scale: 1.02, duration: 1.1, ease: 'sine.inOut' }, 2.8);
  const scrim = el(s, '', '', { position: 'absolute', inset: 0, background: 'linear-gradient(90deg,transparent 14%,#101114f7 47%)' });
  tl.from(scrim, { opacity: 0, duration: .25 }, .9).to(scrim, { opacity: 0, duration: .3 }, 3.85);
  // The scroll lands, the camera pushes in on the last line and the typing.
  const e = ed('scroll'); tl.to(w.cam, { x: 880, y: e.y + e.h - (STORE ? 475 : 535), w: 1000, duration: .75, ease: 'power3.inOut' }, 3.75);
  lines(s, ['50,000 lines.'], 930, 330, 150, 1, 3.8);
  lines(s, ['Open in <span style="color:var(--c)">9 ms.</span>'], 930, 490, 150, 1.5, 3.8);
  const n = fadeUp(el(s, 'sub mono', '', px(938, 690, { fontSize: '44px', color: 'var(--c)' })), 2.2, 3.8);
  hooks.push(t => { const c = Math.min(1, (LEAD + t) / (BOTTOM - SCROLL)), f = c ** 3.2 / (c ** 3.2 + (1 - c) ** 2.2);
    n.textContent = 'line ' + Math.round(1 + f * 49999).toLocaleString('en-US'); return false; });
  fadeUp(el(s, 'note', 'Median of five opens. Release Native AOT, Ryzen 7 7840U laptop.', { left: '938px', bottom: '90px' }), 1.7, 3.8);
  if (STORE) {
    // The Store can crop the bottom edge, so the trailer keeps the last line higher. Cover the status bar below the editor.
    const cover = el(w.d, '', '', { position: 'absolute', left: 0, right: 0, bottom: 0, background: 'var(--bg)' });
    hooks.push(() => { cover.style.top = (e.y + e.h - w.cam.y) * w.box.w / w.cam.w + 'px'; return false; });
    return;
  }
  const dark = el(s, '', '', { position: 'absolute', inset: 0, background: 'var(--bg)', opacity: 0 });
  tl.to(dark, { opacity: .93, duration: .3 }, 5.9);
  lines(s, ['Adding it to your app', 'takes one line.'], 0, 390, 136, 6.1, 0, { width: '1920px', textAlign: 'center' });
});

// ---- 8-10 s: stakes ----
block(8, 8, 1, () => {
  const s = scene(8, 10.3, 'rust'); caretCut(s, 8, 'rust'); s.style.setProperty('--gx', '50%'); s.style.setProperty('--gy', '50%');
  lines(s, ['Embedding an editor usually', 'means embedding a browser.'], 0, 400, 124, 8.15, 0, { width: '1920px', textAlign: 'center' });
});

// ---- 65-66 s: loop. Ends exactly where the first frame starts. ----
block(65, 65, 1, () => { const s = scene(64.7, 66.1, 'sand'); caretCut(s, 65, 'sand'); scrollShot(s, t => SCROLL + LEAD + t - 66, 64.7, 66.1); });

// ---- 56 s: numbers ----
block(24, 56, 1.333333, () => {
  const s = scene(24, 28.3, 'sand'); caretCut(s, 24, 'sand', -1); s.style.setProperty('--gx', '50%'); s.style.setProperty('--gy', '45%');
  lines(s, ['The numbers'], 120, 170, 84, 24.2);
  [[8.9, 1, 'to open a file of 50,000 lines'], [0.68, 2, 'to draw a scrolled frame, 99th percentile'], [0.10, 2, 'to apply a keystroke, 99th percentile']].forEach(([v, dp, text], i) => {
    const at = 24.5 + i * BEAT, b = el(s, 'stat', `<b><i style="font-style:normal"></i><small>ms</small></b><span>${text}</span>`, { left: 120 + i * 590 + 'px' });
    fadeUp(b, at); const o = b.querySelector('i');
    hooks.push(t => { const u = 1 - (1 - Math.min(1, Math.max(0, (t - at) / .8))) ** 4; o.textContent = (v * u).toFixed(dp); return false; });
  });
  fadeUp(el(s, 'note', 'Release Native AOT build on a Ryzen 7 7840U laptop. CPU time, up to the end of the draw call.'), 26);
});

// ---- 20 s: word wrap ----
block(28, 20, 1.333333, () => {
  const s = scene(28, 32.3, 'blue'); caretCut(s, 28, 'blue'); s.style.setProperty('--gx', '80%');
  const e = ed('wrap'), a = mark('wrap', 'narrow').t;
  const w = shot(s, 'wrap', { x: 120, y: 300, w: 1680, h: 850 }, { x: e.x - 14, y: e.y - 14, w: e.w + 28 }, t => a - .3 + (t - 28), 27.7, 32.3);
  tl.from(w.d, { y: 240, rotationX: 24, duration: 1.1, ease: 'expo.out' }, 27.9);
  lines(s, ['Reflows as you resize'], 120, 110, 104, 28.15);
});

// ---- 23 s: find ----
block(23, 23, 1, () => {
  const s = scene(23, 27.3, 'sand'); caretCut(s, 23, 'sand', 1); s.style.setProperty('--gx', '15%');
  const b = mark('find', 'bar'), hits = MARKS.find.filter(m => m.label === 'next').map(m => m.t), rate = .95, from = .35;
  const w = shot(s, 'find', { x: 640, y: 110, w: 1400, h: 860 }, { x: b.x - 6, y: b.y - 10, w: 1000 }, t => from + (t - 23) * rate, 22.7, 27.3);
  tl.from(w.d, { x: 200, rotationY: -18, duration: 1.2, ease: 'expo.out' }, 22.9).to(w.cam, { w: 1310, duration: 3, ease: 'sine.inOut' }, 23.8);
  lines(s, ['Find', 'anything.'], 100, 190, 118, 23.15);
  fadeUp(el(s, 'sub', 'Matches light up<br>as you type<div class="api" style="margin-top:22px">FindAll</div>', px(108, 480, { fontSize: '40px' })), 23.4);
  // The same count that the find bar shows, but large. The capture leads the marks by 0.1 s.
  const n = fadeUp(el(s, 'sub mono', '', px(108, 720, { fontSize: '40px', color: 'var(--c)' })), 24.2);
  hooks.push(t => { const c = from + (t - 23) * rate + .1; n.textContent = `${1 + hits.filter(h => h <= c).length} of 7,142`; return false; });
});

// ---- 27 s: extension seams ----
block(32, 27, 1.142857, () => {
  const s = scene(32, 40.3, 'teal'); caretCut(s, 32, 'teal', -1); s.style.setProperty('--gx', '15%');
  const e = ed('ide'), st = mark('ide', 'step').t, h = mark('ide', 'hover'), pk = mark('ide', 'peek').t, ai = mark('ide', 'ai').t, ap = mark('ide', 'apply').t;
  const map = t => t < 34 ? st - .25 + (t - 32) : t < 36 ? h.t - .1 + (t - 34) : t < 38 ? pk - .15 + (t - 36) * .95 : t < 38.9 ? ai - .1 + (t - 38) : ap - .1 + (t - 38.9) * 1.05;
  const w = shot(s, 'ide', { x: 640, y: 110, w: 1400, h: 860 }, { x: e.x, y: e.y, w: 1224 }, map, 31.7, 40.3);
  tl.from(w.d, { x: 200, rotationY: -18, duration: 1.2, ease: 'expo.out' }, 31.9)
    .to(w.cam, { x: h.x - 200, y: h.y - 270, w: 900, duration: .7, ease: 'power3.inOut' }, 33.75)
    .to(w.cam, { x: e.x, y: e.y + 130, w: 1000, duration: .7, ease: 'power3.inOut' }, 35.75)
    .to(w.cam, { x: e.x, y: e.y, w: 1160, duration: .7, ease: 'power3.inOut' }, 37.75);
  lines(s, ['Yours to', 'extend.'], 100, 190, 118, 32.15);
  [['Tint lines, squiggle<br>ranges, mark the gutter', 'SetRangeDecorations'], ['Show a card for<br>any symbol', 'HoverRequested'], ['Put live XAML<br>between the lines', 'AddViewZone'], ['Stream an edit,<br>undo it in one step', 'BeginEditTransaction']].forEach(([t, api], i) => {
    const at = 32.35 + i * 2 - (i ? .3 : 0);
    fadeUp(el(s, 'sub', `${t}<div class="api" style="margin-top:22px">${api}</div>`, px(108, 520, { fontSize: '40px' })), at, i < 3 ? 33.85 + i * 2 - .1 : 0);
  });
});

// ---- 34 s: two recipes ----
block(40, 34, 1.142857, () => {
  const s = scene(40, 44.3, 'pink'); caretCut(s, 40, 'pink');
  const e = ed('review'), c = mark('review', 'cursor').t, wr = mark('review', 'write').t;
  const w = shot(s, 'review', { x: -90, y: 110, w: 1400, h: 860 }, { x: e.x, y: e.y, w: 1290 }, t => t < 41.4 ? c - .2 + (t - 40) : wr - .35 + (t - 41.4) * 1.12, 39.7, 44.3);
  tl.from(w.d, { x: -200, rotationY: 18, duration: 1.2, ease: 'expo.out' }, 39.9).to(w.cam, { w: 1180, duration: 3.4, ease: 'sine.inOut' }, 40.6);
  lines(s, ['Build a', 'code review'], 1370, 340, 88, 40.2);
  fadeUp(el(s, 'sub', 'Threads and composers<br>live inside the text', px(1374, 560)), 40.6);
  const s2 = scene(44, 48.3, 'rust'); caretCut(s2, 44, 'rust', -1);
  const e2 = ed('http'), r = mark('http', 'run').t;
  const w2 = shot(s2, 'http', { x: 640, y: 110, w: 1400, h: 860 }, { x: e2.x, y: e2.y + 122, w: 1080 }, t => r - .3 + (t - 44) * .62, 43.7, 48.3);
  tl.from(w2.d, { x: 200, rotationY: -18, duration: 1.2, ease: 'expo.out' }, 43.9).to(w2.cam, { w: 980, duration: 3.4, ease: 'sine.inOut' }, 44.6);
  lines(s2, ['Or an', 'API client'], 100, 340, 104, 44.2);
  fadeUp(el(s2, 'sub', 'Real buttons in the gutter,<br>your own syntax colors', px(108, 590)), 44.6);
});

// ---- 41 s: themes ----
block(48, 41, 1.333333, () => {
  const s = scene(48, 52.3, 'blue'); caretCut(s, 48, 'blue');
  const lt = mark('themes', 'light').t, dk = mark('themes', 'dark').t, box = { x: 0, y: 0, w: 1920, h: 1080 }, cam = { x: 0, y: 0, w: 2218 };
  const a = shot(s, 'themes', box, cam, () => lt - .3, 47.7, 52.3), b = shot(s, 'themes', box, cam, () => dk - .2, 47.7, 52.3);
  a.d.style.borderRadius = b.d.style.borderRadius = 0;
  const bar = el(s, '', '', { position: 'absolute', top: 0, width: '10px', height: '1080px', background: 'var(--c)' }), o = { x: 1960 };
  [a, b].forEach(q => tl.fromTo(q.cam, { x: 0, y: 0, w: 2218 }, { x: 330, y: 190, w: 1840, duration: 4.2, ease: 'sine.inOut' }, 48));
  tl.to(o, { x: 420, duration: 1, ease: 'power3.inOut' }, 48.6).to(o, { x: 1440, duration: 1, ease: 'power3.inOut' }, 49.75).to(o, { x: 960, duration: .8, ease: 'power3.inOut' }, 50.9);
  hooks.push(() => { b.d.style.clipPath = `inset(0 0 0 ${Math.max(0, Math.min(1920, o.x))}px)`; bar.style.transform = `translateX(${o.x - 5}px)`; return false; });
  const cap = el(s, 'big', 'Follows the Windows theme', px(0, 0, { top: 'auto', bottom: STORE ? '140px' : '70px', left: '50%', transform: 'translateX(-50%)', fontSize: '60px', whiteSpace: 'nowrap', background: '#101114', padding: '22px 40px 28px', borderRadius: '14px' }));
  tl.from(cap, { opacity: 0, yPercent: 60, duration: .5, ease: 'power3.out' }, 48.5);
});

// ---- 44 s: stable ----
block(52, 44, 1.333333, () => {
  const s = scene(52, 56.3, 'teal'); caretCut(s, 52, 'teal', -1); s.style.setProperty('--gx', '20%'); s.style.setProperty('--gy', '50%');
  lines(s, ['Stable.'], 110, 400, 190, 52.15);
  [['125', 'tests, all passing'], ['1,000', 'edits, then 500 undos and redos'], ['50', 'tab switches that load and unload'], ['3', 'platforms: x64, x86, ARM64'], ['UIA', 'text and caret for screen readers']].forEach(([n, t], i) =>
    fadeUp(el(s, 'row', `<b>${n}</b>${t}`, { top: 250 + i * 116 + 'px' }), 52.5 + i * BEAT / 1));
});

// ---- 59 s: end card ----
block(56, 59, 1, () => {
  const s = scene(56, 62.4, 'blue'); caretCut(s, 56, 'blue'); s.style.setProperty('--gx', '50%'); s.style.setProperty('--gy', '45%');
  const n = el(s, 'mono', 'Xakpc.WinUI.<span style="color:var(--teal)">CodeEditor</span>', px(0, 190, { position: 'absolute', width: '1920px', textAlign: 'center', fontSize: '96px', fontWeight: 700, letterSpacing: '-.05em' }));
  const c = el(s, 'caret', '', { top: '188px', height: '116px', width: '8px' });
  tl.from(n, { opacity: 0, scale: 1.12, duration: .9, ease: 'expo.out' }, 56.1);
  fadeUp(el(s, 'big', 'Out now. Free and open source.', px(0, 355, { width: '1920px', textAlign: 'center', fontSize: '62px', fontWeight: 500, letterSpacing: '-.02em' })), 56.6);
  [['Get the library', '<span class="cmd">dotnet add package<br>Xakpc.WinUI.CodeEditor</span>', 'NuGet', 'teal', '../../src/Xakpc.WinUI.CodeEditor/Assets/icon.png'],
   ['Try the app', 'Code Editor<br>Playground', 'Microsoft Store', 'blue', '../../StoreAssets/AppTileIcon.png']].forEach(([head, body, where, color, icon], i) =>
    fadeUp(el(s, 'card', `${i ? `<img src="${icon}">` : ''}<div><small style="color:var(--${color})">${head}</small><b>${body}</b><em>${where}</em></div>`, { left: 210 + i * 770 + 'px' }), 57.1 + i * .25));
  fadeUp(el(s, 'sub mono', 'github.com/xakpc/WinUI.CodeEditor', px(0, 940, { width: '1920px', textAlign: 'center', fontSize: '32px' })), 57.7);
  hooks.push(t => { if (t < 55.7) return false; const r = n.querySelector('span').getBoundingClientRect(); c.style.left = r.right + 14 + 'px'; c.style.opacity = t > 57 && ((t - 57) * .95 % 1) < .55 ? 1 : 0; return false; });
});
// ---- Store trailer, 0 s: the app ----
block(0, 0, 1, () => {
  const s = scene(0, 5.3, 'blue'); s.style.setProperty('--gx', '50%'); s.style.setProperty('--gy', '35%');
  const icon = new Image(); icon.src = '../../StoreAssets/AppTileIcon.png';
  Object.assign(icon.style, px(262, 118, { position: 'absolute', width: '170px', height: '170px' })); s.append(icon);
  tl.from(icon, { opacity: 0, scale: .6, duration: .7, ease: 'back.out(1.6)' }, .05);
  lines(s, ['Code Editor Playground'], 470, 112, 112, .15);
  fadeUp(el(s, 'sub', 'A native code editor for WinUI 3, in one hands-on gallery', px(476, 240, { fontSize: '40px' })), .5);
  const w = shot(s, 'home', { x: 210, y: 350, w: 1500, h: 844 }, { x: 0, y: 0, w: 2218 }, t => .3 + t * .44, 0, 5.3);
  tl.fromTo(w.d, { rotationX: 40, y: 420, scale: .88 }, { rotationX: 7, y: 0, scale: 1, duration: 1.4, ease: 'expo.out' }, .1)
    .to(w.d, { rotationX: 2, y: -16, duration: 3.6, ease: 'sine.inOut' }, 1.5);
}, true);

// ---- Store trailer, 16 s: options and source code ----
block(0, 16, 1, () => {
  const s = scene(0, 5.3, 'teal'); caretCut(s, 0, 'teal'); s.style.setProperty('--gx', '50%'); s.style.setProperty('--gy', '30%');
  lines(s, ['Change an option. Copy the code.'], 0, 110, 96, .15, 0, { width: '1920px', textAlign: 'center' });
  const w = shot(s, 'home', { x: 210, y: 262, w: 1500, h: 844 }, { x: 430, y: 235, w: 1760 }, t => mark('home', 'source').t - .1 + t * .75, -.3, 5.3);
  tl.from(w.d, { y: 260, rotationX: 24, duration: 1.1, ease: 'expo.out' }, -.1).to(w.cam, { x: 440, y: 262, w: 1730, duration: 4, ease: 'sine.inOut' }, 1);
}, true);

// ---- Store trailer, 42 s: end card ----
block(0, 42, 1, () => {
  const s = scene(0, 6.3, 'blue'); caretCut(s, 0, 'blue', -1); s.style.setProperty('--gx', '50%'); s.style.setProperty('--gy', '40%');
  const icon = new Image(); icon.src = '../../StoreAssets/AppTileIcon.png';
  Object.assign(icon.style, px(835, 220, { position: 'absolute', width: '250px', height: '250px' })); s.append(icon);
  tl.from(icon, { opacity: 0, scale: .7, duration: .9, ease: 'back.out(1.5)' }, .1);
  const center = { width: '1920px', textAlign: 'center' };
  lines(s, ['Code Editor Playground'], 0, 510, 124, .3, 0, center);
  fadeUp(el(s, 'big', 'Free. Open source. Works offline.', px(0, 680, { ...center, fontSize: '58px', fontWeight: 500, letterSpacing: '-.02em' })), .8);
  fadeUp(el(s, 'sub', 'XAKPC Dev Labs', px(0, 800, { ...center, fontSize: '34px' })), 1.2);
}, true);
root.set({}, {}, END);

const pad = n => String(n).padStart(5, '0');
window.DURATION = END;
window.seek = async t => {
  root.time(t + 1e-4, false); // the nudge fires the set() calls at 0
  let wiping = false; for (const h of allHooks) wiping = h(t) || wiping;
  if (!wiping) wipe.style.visibility = 'hidden';
  await Promise.all(shots.map(async o => {
    if (t < o.from || t > o.to) return;
    const z = o.box.w / o.cam.w; o.img.style.transform = `scale(${z}) translate(${-o.cam.x}px,${-o.cam.y}px)`;
    const i = Math.max(1, Math.min(COUNTS[o.clip], Math.round(o.map(t) * 60) + 1)), src = `../work/frames/${o.clip}/${pad(i)}.jpg`;
    if (o.src !== src) { o.src = src; o.img.src = src; await o.img.decode(); }
  }));
  await document.fonts.ready;
};
