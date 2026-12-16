// Pixel-art pictures for the Findings page: a 20px sign per category, a 32px picture per technique and concept.
// node Modeling/scripts/finding_icons.js   writes Assets/Primal/Resources/Findings/*.png and a contact sheet beside this script's Backups.
const fs = require('fs'), path = require('path'), zlib = require('zlib');
const OUT = path.join(__dirname, '../../Assets/Primal/Resources/Findings');
fs.mkdirSync(OUT, { recursive: true });

// the weapon atlas' earthy colours: [shadow, base, light]
const P = {
  wood: ['#5a3a20', '#85592f', '#ae7d48'], dark: ['#38241a', '#573a25', '#785236'], stone: ['#5c584f', '#868173', '#b0ab9b'],
  flint: ['#33333f', '#50505f', '#83839a'], bone: ['#9b8c68', '#cfc094', '#efe5c3'], hide: ['#55301b', '#82502c', '#ac7546'],
  cord: ['#836736', '#b8965a', '#dcc286'], ochre: ['#75220f', '#a83d1c', '#d46a34'], fire: ['#b8380f', '#e8801c', '#ffd35a'],
  thatch: ['#86702c', '#b89c48', '#dcc673'], green: ['#47562b', '#6c7d3f', '#95a65c'], meat: ['#6f2a20', '#a14a35', '#cf7f5b'], ash: ['#4a453e', '#6d675c', '#979082'],
};
const INK = '#1d130c';
const rgb = h => [1, 3, 5].map(i => parseInt(h.substr(i, 2), 16));

class Art {
  constructor(n) { this.n = n; this.px = new Array(n * n).fill(null); }
  dot(x, y, c) { x = Math.round(x); y = Math.round(y); if (x >= 0 && y >= 0 && x < this.n && y < this.n) this.px[y * this.n + x] = c; return this; }
  // a filled polygon, lit from the upper left: light on its upper-left rim, shadow on its lower-right
  poly(pts, m) {
    const inside = (x, y) => { let c = false; for (let i = 0, j = pts.length - 1; i < pts.length; j = i++) { const [a, b] = pts[i], [d, e] = pts[j]; if ((b > y) !== (e > y) && x < (d - a) * (y - b) / (e - b) + a) c = !c; } return c; };
    return this.fill(inside, m);
  }
  fill(inside, m) {
    const p = P[m];
    for (let y = 0; y < this.n; y++) for (let x = 0; x < this.n; x++) {
      if (!inside(x + .5, y + .5)) continue;
      const lit = !inside(x - .5, y + .5) || !inside(x + .5, y - .5), dim = !inside(x + 1.5, y + .5) || !inside(x + .5, y + 1.5);
      this.dot(x, y, lit && !dim ? p[2] : dim && !lit ? p[0] : p[1]);
    }
    return this;
  }
  oval(cx, cy, rx, ry, m) { return this.fill((x, y) => ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1, m); }
  // a rod of some width between two points
  rod(x0, y0, x1, y1, w, m) {
    const dx = x1 - x0, dy = y1 - y0, l = dx * dx + dy * dy;
    return this.fill((x, y) => { const t = Math.max(0, Math.min(1, ((x - x0) * dx + (y - y0) * dy) / l)); return Math.hypot(x - x0 - t * dx, y - y0 - t * dy) <= w / 2; }, m);
  }
  line(x0, y0, x1, y1, c) { const n = Math.max(Math.abs(x1 - x0), Math.abs(y1 - y0), 1); for (let i = 0; i <= n; i++) this.dot(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n, c); return this; }
  curve(pts, c, w) { // quadratic
    const [[a, b], [d, e], [f, g]] = pts;
    for (let i = 0; i <= 80; i++) { const t = i / 80, u = 1 - t, x = u * u * a + 2 * u * t * d + t * t * f, y = u * u * b + 2 * u * t * e + t * t * g; for (let k = 0; k < (w || 1); k++) this.dot(x + k, y, k ? P[c] ? P[c][0] : c : P[c] ? P[c][w > 1 ? 2 : 1] : c); }
    return this;
  }
  flame(cx, base, s) {
    this.poly([[cx - 5 * s, base - 3 * s], [cx - 4 * s, base - 8 * s], [cx - 2 * s, base - 6 * s], [cx, base - 14 * s], [cx + 3 * s, base - 8 * s], [cx + 4 * s, base - 9 * s], [cx + 5 * s, base - 3 * s], [cx + 2 * s, base], [cx - 2 * s, base]], 'fire');
    for (let y = -14 * s; y < 0; y++) for (let x = -6 * s; x < 6 * s; x++) {
      const h = -y / (14 * s), w = 5 * s * (1 - h) * .95; if (this.get(cx + x, base + y) && Math.abs(x) < w) this.dot(cx + x, base + y, Math.abs(x) < w * .5 && h < .5 ? P.fire[2] : P.fire[1]);
    }
    return this;
  }
  get(x, y) { x = Math.round(x); y = Math.round(y); return x < 0 || y < 0 || x >= this.n || y >= this.n ? null : this.px[y * this.n + x]; }
  hide(cx, cy, s, m) { // a stretched skin
    return this.poly([[-9, -9], [-5, -6], [-2, -8], [2, -8], [5, -6], [9, -9], [10, -6], [7, -2], [7, 3], [10, 7], [8, 9], [4, 7], [0, 10], [-4, 7], [-8, 9], [-10, 7], [-7, 3], [-7, -2], [-10, -6]].map(([x, y]) => [cx + x * s, cy + y * s]), m);
  }
  // cord turns across a rod's middle
  lash(x, y, w, n, m = 'cord') { for (let i = 0; i < n; i++) this.line(x, y + i * 2, x + w, y + i * 2 - 1, P[m][2]).line(x, y + i * 2 + 1, x + w, y + i * 2, P[m][0]); return this; }
  save(name) {
    // a dark outline keeps it legible on parchment and on the dark notices
    const n = this.n, out = this.px.slice();
    for (let y = 0; y < n; y++) for (let x = 0; x < n; x++)
      if (!this.px[y * n + x] && [[1, 0], [-1, 0], [0, 1], [0, -1]].some(([a, b]) => this.get(x + a, y + b))) out[y * n + x] = INK;
    png(path.join(OUT, name + '.png'), n, n, (x, y) => out[y * n + x]);
    sheet.push([name, n, out]);
  }
}
const sheet = [];
function png(file, w, h, at) {
  const raw = Buffer.alloc(h * (1 + w * 4));
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const c = at(x, y); if (c) raw.set([...rgb(c), 255], y * (1 + w * 4) + 1 + x * 4); }
  const crc = b => { let c = ~0; for (const v of b) { c ^= v; for (let k = 0; k < 8; k++) c = c & 1 ? c >>> 1 ^ 0xedb88320 : c >>> 1; } return ~c >>> 0; };
  const chunk = (t, d) => { const b = Buffer.concat([Buffer.from(t), d]), l = Buffer.alloc(4), e = Buffer.alloc(4); l.writeUInt32BE(d.length); e.writeUInt32BE(crc(b)); return Buffer.concat([l, b, e]); };
  const head = Buffer.alloc(13); head.writeUInt32BE(w, 0); head.writeUInt32BE(h, 4); head.set([8, 6, 0, 0, 0], 8);
  fs.writeFileSync(file, Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', head), chunk('IDAT', zlib.deflateSync(raw)), chunk('IEND', Buffer.alloc(0))]));
}
const S = () => new Art(20), B = () => new Art(32);

// ---------------------------------------------------------------- category signs
// material: a log end and a stone
S().rod(4, 6, 13, 6, 7, 'wood').oval(14, 6, 3, 3.6, 'cord').dot(14, 6, P.wood[0]).dot(13, 5, P.wood[1]).dot(14, 4, P.wood[1]).line(4, 5, 9, 5, P.wood[0]).line(6, 8, 10, 8, P.wood[0])
  .poly([[4, 18], [3, 14], [6, 11], [12, 10], [16, 13], [17, 17], [15, 18]], 'stone').line(8, 12, 10, 15, P.stone[0]).save('material');
// artifact: a cracked, chipped pot
{ const a = S().poly([[6, 2], [14, 2], [13, 5], [17, 9], [17, 13], [13, 18], [7, 18], [3, 13], [3, 9], [7, 5]], 'ochre').line(4, 9, 16, 9, P.bone[1]).line(4, 12, 16, 12, P.bone[1]);
  for (const [y, x] of [[2, 10], [3, 11], [4, 11], [5, 12], [6, 13], [7, 14], [8, 15]]) for (let k = x; k < 20; k++) a.dot(k, y, null); // a piece of the rim is gone
  a.line(10, 5, 8, 8, INK).line(8, 8, 11, 11, INK).line(11, 11, 8, 15, INK).line(11, 11, 14, 13, INK).poly([[16, 16], [19, 15], [19, 19], [15, 19]], 'ochre').save('artifact'); }
// technique: crossed hand tools, a hammerstone axe and a bone awl
S().rod(4, 17, 13, 6, 2.2, 'wood').poly([[9, 4], [12, 1], [18, 5], [17, 9], [13, 8]], 'flint').rod(16, 17, 6, 6, 2, 'bone').poly([[2, 2], [7, 5], [5, 7]], 'bone').save('technique');
// concept: a cave-painted spiral with rays, the mark of a thought
{ const a = S(); a.oval(10, 10, 8.6, 8.2, 'stone'); for (let i = 0; i < 130; i++) { const t = i / 130 * Math.PI * 4.3, r = .6 + t * .43; a.dot(9.6 + Math.cos(t) * r, 9.6 + Math.sin(t) * r, P.ochre[i > 90 ? 1 : 0]); } a.dot(10, 2, P.ochre[1]).dot(16, 5, P.ochre[1]).dot(3, 14, P.ochre[1]).save('concept'); }

// ---------------------------------------------------------------- techniques
B().poly([[3, 23], [27, 23], [29, 26], [27, 28], [4, 28]], 'wood').line(7, 26, 22, 26, P.wood[0]).rod(19, 2, 15, 22, 2.6, 'cord').oval(15, 23, 3.4, 1.6, 'dark').dot(15, 22, P.fire[2]).dot(14, 22, P.fire[1]).dot(16, 22, P.fire[1])
  .oval(8, 20, 2.6, 2, 'thatch').line(10, 16, 9, 13, P.ash[2]).line(9, 13, 11, 10, P.ash[2]).line(11, 10, 9, 6, P.ash[1]).save('technique_firestarting');
{ const a = B(); for (let i = 0; i < 27; i++) { const x = 3 + i, y = 27 - i * .85; a.rod(x, y - 1.5 + 2.4 * Math.sin(i * .9), x + 1, y - 1.5 + 2.4 * Math.sin(i * .9 + .9), 2.6, i % 7 < 4 ? 'cord' : 'thatch'); }
  a.line(27, 4, 30, 1, P.cord[2]).line(28, 5, 31, 5, P.cord[1]).line(3, 27, 1, 30, P.cord[1]).line(4, 28, 5, 31, P.cord[0]).save('technique_cordage'); }
B().rod(6, 5, 26, 27, 4, 'wood').rod(26, 5, 6, 27, 4, 'wood').poly([[11, 11], [21, 11], [21, 21], [11, 21]], 'cord').line(11, 13, 20, 13, P.cord[0]).line(11, 16, 20, 16, P.cord[0]).line(11, 19, 20, 19, P.cord[0]).line(20, 21, 25, 24, P.cord[2]).line(19, 21, 21, 27, P.cord[1]).save('technique_binding');
B().poly([[27, 3], [29, 5], [27, 12], [18, 20], [14, 17]], 'flint').line(26, 5, 17, 17, P.flint[2]).rod(16, 19, 9, 27, 4.4, 'cord').line(9, 24, 13, 27, P.cord[0]).line(12, 20, 16, 23, P.cord[0]).rod(3, 9, 12, 12, 2.4, 'green').rod(21, 24, 29, 27, 2.4, 'green').save('technique_cutting');
B().rod(4, 8, 28, 8, 2, 'wood').oval(16, 8, 7, 4.4, 'meat').line(12, 6, 17, 5, P.meat[2]).line(13, 10, 19, 10, P.meat[0]).rod(5, 5, 5, 27, 2, 'dark').rod(27, 5, 27, 27, 2, 'dark').flame(16, 28, .95).rod(9, 28, 23, 28, 2.4, 'dark').save('technique_cooking');
B().poly([[4, 26], [3, 19], [8, 13], [15, 14], [18, 20], [15, 28], [8, 29]], 'flint').curve([[6, 17], [10, 19], [8, 25]], P.flint[2]).curve([[12, 15], [13, 20], [11, 26]], P.flint[0]).poly([[18, 10], [17, 5], [21, 2], [27, 3], [29, 8], [26, 12], [21, 12]], 'stone')
  .poly([[20, 19], [25, 18], [23, 22]], 'flint').poly([[22, 25], [28, 26], [25, 29]], 'flint').dot(17, 12, P.fire[2]).dot(15, 11, P.fire[1]).dot(19, 14, P.fire[1]).save('technique_knapping');
B().rod(7, 29, 19, 8, 3.6, 'wood').poly([[13, 5], [17, 2], [28, 6], [29, 13], [23, 14], [16, 11]], 'flint').line(18, 5, 26, 10, P.flint[2]).line(15, 9, 22, 13, P.cord[2]).line(15, 11, 21, 14, P.cord[0]).line(22, 5, 16, 14, P.cord[2]).line(20, 4, 14, 13, P.cord[1]).line(13, 16, 17, 18, P.cord[1]).line(14, 14, 18, 16, P.cord[2]).save('technique_hafting');
B().rod(7, 8, 18, 19, 4.4, 'bone').oval(5.5, 8, 3, 3, 'bone').oval(8.5, 5, 3, 3, 'bone').poly([[18, 16], [21, 19], [27, 28], [16, 21]], 'bone').line(10, 9, 13, 12, P.bone[0]).poly([[3, 28], [4, 24], [10, 22], [15, 26], [14, 29], [5, 30]], 'stone').dot(22, 13, P.bone[2]).dot(25, 16, P.bone[1]).dot(24, 11, P.bone[1]).save('technique_boneworking');
B().rod(4, 4, 4, 29, 2.2, 'wood').rod(28, 4, 28, 29, 2.2, 'wood').rod(2, 5, 30, 5, 2.4, 'wood').hide(16, 17, .95, 'hide').line(6, 7, 9, 10, P.cord[2]).line(26, 7, 23, 10, P.cord[2]).line(5, 26, 8, 24, P.cord[2]).line(27, 26, 24, 24, P.cord[2]).line(13, 13, 18, 13, P.hide[2]).line(12, 17, 17, 17, P.hide[2]).line(14, 21, 19, 21, P.hide[2]).save('technique_drying');
B().hide(14, 17, 1.2, 'hide').poly([[9, 12], [17, 11], [18, 20], [10, 22]], 'cord').rod(17, 15, 28, 6, 3.6, 'bone').poly([[19, 10], [22, 14], [14, 19], [12, 16]], 'flint').save('technique_hideworking');
{ const a = B().poly([[3, 6], [15, 4], [15, 28], [4, 27]], 'hide').poly([[16, 4], [28, 7], [27, 27], [16, 28]], 'dark'); for (let y = 7; y < 25; y += 4) a.line(12, y, 19, y + 2, P.bone[2]).dot(12, y - 1, INK).dot(19, y + 3, INK); a.rod(19, 26, 28, 18, 1.8, 'bone').save('technique_stitching'); }
{ const a = B(); for (let i = 0; i < 5; i++) for (let j = 0; j < 5; j++) { const x = 4 + i * 5, y = 4 + j * 5, o = (i + j) % 2; a.poly(o ? [[x - 1, y + 1], [x + 6, y + 1], [x + 6, y + 4], [x - 1, y + 4]] : [[x + 1, y - 1], [x + 4, y - 1], [x + 4, y + 6], [x + 1, y + 6]], o ? 'cord' : 'wood'); } a.save('technique_weaving'); }
B().poly([[2, 13], [30, 13], [30, 20], [2, 20]], 'wood').line(4, 16, 11, 16, P.wood[0]).line(21, 18, 28, 18, P.wood[0]).poly([[12, 2], [20, 2], [20, 17], [12, 17]], 'dark').line(15, 4, 15, 12, P.dark[0]).line(11, 12, 20, 18, P.cord[2]).line(11, 14, 18, 20, P.cord[0]).line(20, 12, 11, 18, P.cord[2]).line(21, 14, 13, 20, P.cord[0]).poly([[13, 20], [19, 20], [19, 30], [13, 30]], 'dark').save('technique_joinery');
{ const a = B().rod(3, 29, 29, 29, 2.2, 'wood'); for (let r = 2; r >= 0; r--) { const y = 3 + r * 8; a.poly([[4 + (2 - r) * 2, y], [28 - (2 - r) * 2, y], [30 - (2 - r) * 2, y + 10], [2 + (2 - r) * 2, y + 10]], 'thatch'); for (let x = 5 + (2 - r) * 2; x < 28 - (2 - r) * 2; x += 3) a.line(x, y + 3, x - (x < 16 ? 1 : 0), y + 9, P.thatch[0]); a.line(5 + (2 - r) * 2, y + 2, 26 - (2 - r) * 2, y + 2, P.dark[1]); } a.save('technique_thatching'); }

// ---------------------------------------------------------------- concepts
B().flame(16, 25, 1.6).rod(6, 28, 25, 23, 3, 'wood').rod(26, 28, 7, 23, 3, 'dark').save('concept_fire');
B().rod(5, 28, 22, 5, 2.4, 'wood').poly([[22, 4], [26, 6], [29, 28], [12, 28]], 'thatch').line(21, 8, 15, 25, P.thatch[0]).line(23, 9, 20, 26, P.thatch[0]).line(25, 9, 25, 26, P.thatch[0]).rod(22, 4, 30, 29, 2.2, 'dark').save('concept_basic_shelter');
B().rod(5, 28, 14, 14, 3, 'wood').rod(9, 8, 21, 16, 6.5, 'dark').poly([[27, 4], [29, 9], [25, 20], [21, 22], [22, 12]], 'flint').rod(23, 22, 20, 29, 3.6, 'cord').save('concept_hand_tools');
B().poly([[3, 15], [29, 15], [27, 23], [21, 28], [11, 28], [5, 23]], 'wood').oval(16, 15, 13, 4, 'dark').oval(12, 12, 5.5, 4, 'meat').line(9, 11, 13, 9, P.meat[2]).oval(20, 13, 2.4, 2.4, 'ochre').oval(24, 14, 2.4, 2.4, 'ochre').oval(22, 11, 2.4, 2.4, 'ochre').rod(8, 10, 3, 4, 2, 'bone').save('concept_food');
B().rod(6, 7, 6, 29, 3.4, 'wood').rod(26, 7, 26, 29, 3.4, 'wood').rod(2, 13, 30, 12, 2.8, 'dark').rod(2, 21, 30, 22, 2.8, 'dark').lash(4, 12, 4, 2).lash(24, 12, 4, 2).lash(4, 21, 4, 2).lash(24, 21, 4, 2).save('concept_basic_barriers');
{ const a = B().curve([[7, 14], [16, -8], [25, 14]], 'cord', 2).poly([[4, 13], [28, 13], [26, 28], [6, 28]], 'cord'); for (let y = 15; y < 28; y += 3) for (let x = 6 + (y % 2) * 2; x < 26; x += 4) a.line(x, y, x + 1, y, P.cord[0]); a.rod(3, 13, 29, 13, 2.6, 'wood').save('concept_carrying'); }
B().poly([[6, 4], [11, 3], [13, 7], [19, 7], [21, 3], [26, 4], [30, 10], [26, 13], [25, 12], [25, 28], [7, 28], [7, 12], [6, 13], [2, 10]], 'hide').line(16, 8, 16, 27, P.bone[1]).line(14, 11, 18, 11, P.bone[2]).line(14, 15, 18, 15, P.bone[2]).line(14, 19, 18, 19, P.bone[2]).line(14, 23, 18, 23, P.bone[2])
  .line(7, 24, 25, 24, P.hide[0]).line(8, 13, 12, 13, P.hide[2]).line(20, 13, 24, 13, P.hide[0]).save('concept_clothing');
B().curve([[8, 2], [31, 10], [24, 29]], 'wood', 3).line(8, 2, 9, 15, P.bone[2]).line(9, 15, 25, 29, P.bone[2]).rod(8, 17, 26, 7, 1.6, 'cord').poly([[24, 5], [30, 4], [27, 10]], 'flint').poly([[4, 16], [9, 14], [10, 18], [5, 21]], 'ochre').save('concept_archery');
B().rod(4, 29, 14, 18, 3, 'wood').poly([[29, 2], [27, 11], [29, 14], [23, 15], [24, 19], [18, 19], [17, 23], [11, 18], [14, 12], [17, 14], [18, 8], [21, 10], [22, 5]], 'bone').line(27, 5, 15, 18, P.bone[0]).line(12, 17, 17, 21, P.cord[1]).line(10, 19, 15, 23, P.cord[0]).save('concept_barbs');
B().poly([[16, 2], [31, 15], [27, 16], [5, 16], [1, 15]], 'thatch').line(12, 8, 7, 14, P.thatch[0]).line(16, 5, 15, 14, P.thatch[0]).line(20, 8, 24, 14, P.thatch[0]).poly([[5, 16], [27, 16], [27, 29], [5, 29]], 'wood').line(7, 20, 11, 20, P.wood[0]).line(7, 24, 11, 24, P.wood[0]).line(21, 20, 25, 20, P.wood[0]).line(21, 24, 25, 24, P.wood[0]).poly([[13, 19], [19, 19], [19, 29], [13, 29]], 'ash').rod(5, 17, 5, 29, 2.2, 'dark').rod(27, 17, 27, 29, 2.2, 'dark').save('concept_shelter');
{ const a = B(); for (let i = 0; i < 5; i++) { const x = 2 + i * 5.6, t = i % 2 ? 4 : 2; a.poly([[x, t + 7], [x + 2.8, t], [x + 5.6, t + 7], [x + 5.6, 29], [x, 29]], i % 2 ? 'dark' : 'wood'); } a.line(2, 14, 29, 14, P.cord[2]).line(2, 15, 29, 15, P.cord[0]).line(2, 23, 29, 23, P.cord[2]).line(2, 24, 29, 24, P.cord[0]).save('concept_barriers'); }
B().poly([[4, 7], [28, 7], [30, 13], [2, 13]], 'wood').line(6, 10, 26, 10, P.wood[0]).poly([[3, 14], [29, 14], [29, 27], [3, 27]], 'dark').line(5, 18, 27, 18, P.dark[0]).line(5, 22, 27, 22, P.dark[0]).poly([[3, 14], [7, 14], [7, 29], [3, 29]], 'wood').poly([[25, 14], [29, 14], [29, 29], [25, 29]], 'wood').rod(16, 11, 16, 17, 3, 'cord').save('concept_storage');
B().poly([[2, 21], [30, 21], [28, 30], [4, 30]], 'dark').oval(11, 24.5, 2.4, 3, 'thatch').oval(22, 26, 2.4, 3, 'thatch').curve([[11, 22], [11, 14], [14, 9]], 'green', 2).poly([[14, 10], [8, 9], [4, 4], [11, 4]], 'green').poly([[14, 10], [17, 3], [24, 3], [21, 9]], 'green').line(22, 28, 21, 30, P.cord[2]).line(11, 27, 9, 30, P.cord[2]).save('technique_sowing');
{ const a = B().poly([[1, 22], [31, 22], [31, 30], [1, 30]], 'dark'); for (let y = 24; y < 30; y += 3) a.line(2, y, 30, y, P.dark[0]); for (const x of [6, 16, 26]) { a.rod(x, 9, x, 22, 1.6, 'thatch'); for (let y = 4; y < 14; y += 3) a.oval(x - 2, y + 1, 1.7, 2, 'thatch').oval(x + 2, y + 1, 1.7, 2, 'thatch'); a.poly([[x, 20], [x + 4, 14], [x + 4, 17]], 'green'); } a.save('concept_agriculture'); }

// contact sheet for review, 4x on parchment
if (process.argv[2]) {
  const C = 8, cell = 34, W = C * cell, H = Math.ceil(sheet.length / C) * cell;
  png(process.argv[2], W * 4, H * 4, (X, Y) => { const x = X >> 2, y = Y >> 2, s = sheet[Math.floor(y / cell) * C + Math.floor(x / cell)]; if (!s) return '#c8a873'; const [, n, px] = s, a = x % cell - 1, b = y % cell - 1; return (a >= 0 && b >= 0 && a < n && b < n && px[b * n + a]) || '#c8a873'; });
}
console.log(sheet.length + ' icons');
