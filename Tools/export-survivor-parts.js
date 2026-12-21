/* Bakes the survivor customization library into the game's data files.

     node Tools/export-survivor-parts.js <path to Modeling/Original_Survivors/Customization>

   Reads the library, never writes to it. Every part is run through the library's own compositor and stored as sparse texels
   (pigment role x multiplier), so the game only tints and stacks what the compositor drew. Run it again when the library
   changes: the creator reads its tiles, groups, swatches and sex-specific patterns from the result. */
const fs = require('fs'), path = require('path'), zlib = require('zlib'), vm = require('vm');
const SRC = path.resolve(process.argv[2] || '../../../Modeling/Original_Survivors/Customization');
const OUT = path.resolve(__dirname, '../Assets/Resources/Survivor');
const read = f => JSON.parse(fs.readFileSync(path.join(SRC, f)));

// The compositor draws into bytes. Giving it doubles keeps the multipliers exact.
const sandbox = { module: { exports: {} }, Uint8ClampedArray: Float64Array };
vm.runInNewContext(fs.readFileSync(path.join(SRC, 'compositor.js'), 'utf8'), sandbox);
const C = sandbox.module.exports.Compositor;
const { load, frames } = require(path.join(SRC, 'lib.js'));
const lib = load(), models = read('data/models.json'), meshes = read('data/hair_meshes.json'), F = frames(C, models);
const { AW, AH, CHARTS } = C, [FX, FY, FW, FH] = CHARTS.front, THUMB = 44;
const ROLES = ['skin', 'iris', 'sclera', 'lash', 'lip', 'cavity', 'tongue', 'teeth', 'hair', 'paint'];
const SEXES = { M: 'OriginalM', F: 'OriginalF' };
const CATEGORIES = { skins: 'skin', details: 'details', beards: 'beard', mouths: 'mouth', noses: 'nose', eyes: 'eyes', brows: 'brows', hair: 'hair' };

// ------------------------------------------------------------------ probing
// A wall of sclera over the whole face: brow texels that survive it are drawn over the eyes, the rest under them.
const WALL = { id: '__wall', layers: [{ anchor: 'eye', y: -12, even: Array(24).fill('W'.repeat(22)), odd: Array(24).fill('W'.repeat(23)) }] };
function probe(sex, cfg, over = {}) {
  const f = F[sex], shot = (flat, role) => {
    const l = { ...lib, aging: [], drape: null, ...over, maps: { ...lib.maps, __flat: { frame: sex, data: Array(AW * AH).fill([flat, flat, flat]) } } };
    l.skins = [...lib.skins, { id: '__flat', map: '__flat' }]; l.eyes = [...lib.eyes, WALL];
    const colours = {}; for (const r of ROLES) colours[r] = r === role ? [1, 1, 1] : [0, 0, 0];
    return C.compose(f, l, { skin: '__flat', age: 34, ...cfg, colours });
  };
  const bare = shot(0, 'skin'), lit = shot(1, 'skin'), other = {}, texels = [];
  for (const r of ROLES.slice(1)) other[r] = shot(0, r);
  const none = shot(0, null);
  for (let i = 0; i < AW * AH; i++) {
    if (!f.tx[i]) continue;
    const alpha = 1 - (lit[i * 4 + 1] - bare[i * 4 + 1]); if (alpha < 1e-6) continue;
    if (none[i * 4] + none[i * 4 + 1] + none[i * 4 + 2] > 1e-6) throw new Error('fixed colour in ' + JSON.stringify(cfg));
    let role = 0, best = [0, 1, 2].map(k => bare[i * 4 + k]);
    ROLES.slice(1).forEach((r, n) => { const c = [0, 1, 2].map(k => other[r][i * 4 + k]); if (c[0] + c[1] + c[2] > best[0] + best[1] + best[2]) { best = c; role = n + 1; } });
    texels.push([i, role, alpha, ...best.map(v => v / alpha)]);
  }
  return texels;
}

// ------------------------------------------------------------------ thumbnails of hair and beards
// The style alone on a blank head, turned to whichever side shows most of its shape.
function thumbnail(sex, cat, item, texels) {
  const model = models[SEXES[sex]], head = model.parts.Body, atlas = new Map(texels.map(t => [t[0], t]));
  const tile = C.compose(F[sex], { ...lib, drape: null }, { skin: 'none', colours: { hair: [1, 1, 1], skin: [0, 0, 0] } });
  if (lib.drape && item.mesh) for (const k in lib.drape) if (!F[sex].tx[k]) for (let c = 0; c < 3; c++) tile[k * 4 + c] = lib.drape[k][c];
  const mesh = item.mesh && meshes[item.mesh][sex], tris = [];
  for (const t of head.tris.head) tris.push([head.base, t, false]);
  if (mesh) for (const k in mesh.tris) for (const t of mesh.tris[k]) tris.push([mesh.base, t, true]);
  const shot = yaw => {
    const c = Math.cos(yaw), s = Math.sin(yaw), pitch = cat === 'hair' ? .16 : 0, cp = Math.cos(pitch), sp = Math.sin(pitch);
    const at = (b, i) => { const x = b[i * 3], y = b[i * 3 + 1], z = b[i * 3 + 2], r = x * c + y * s, d = -x * s * -1 - y * c; return [r, z * cp - d * sp, d * cp + z * sp]; };
    const pts = tris.map(([b, t]) => [0, 1, 2].map(k => at(b, t[k])));
    const all = pts.flat(), lo = [0, 1].map(k => Math.min(...all.map(p => p[k]))), hi = [0, 1].map(k => Math.max(...all.map(p => p[k])));
    const S = (THUMB - 2) / Math.max(hi[0] - lo[0], hi[1] - lo[1]), ox = THUMB / 2 - S * (lo[0] + hi[0]) / 2, oy = THUMB / 2 + S * (lo[1] + hi[1]) / 2;
    const z = Array(THUMB * THUMB).fill(-1e9), out = new Map(); let seen = 0;
    pts.forEach((p, n) => {
      const [, t, shape] = tris[n], q = p.map(v => [ox + S * v[0], oy - S * v[1], v[2]]);
      const e = [q[1][0] - q[0][0], q[1][1] - q[0][1]], g = [q[2][0] - q[0][0], q[2][1] - q[0][1]], det = e[0] * g[1] - e[1] * g[0]; if (Math.abs(det) < 1e-6) return;
      const a = [0, 1, 2].map(k => p[1][k] - p[0][k]), b = [0, 1, 2].map(k => p[2][k] - p[0][k]), m = [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
      const sign = m[2] < 0 ? -1 : 1, light = .72 + .42 * Math.max(0, sign * (-.35 * m[0] + .55 * m[1] + .62 * m[2]) / Math.hypot(...m));
      for (let y = Math.max(0, Math.floor(Math.min(...q.map(v => v[1])))); y < Math.min(THUMB, Math.max(...q.map(v => v[1]))); y++)
        for (let x = Math.max(0, Math.floor(Math.min(...q.map(v => v[0])))); x < Math.min(THUMB, Math.max(...q.map(v => v[0]))); x++) {
          const X = x + .5 - q[0][0], Y = y + .5 - q[0][1], B = (X * g[1] - g[0] * Y) / det, G = (e[0] * Y - X * e[1]) / det; if (B < -.001 || G < -.001 || B + G > 1.001) continue;
          const d = q[0][2] * (1 - B - G) + q[1][2] * B + q[2][2] * G, i = y * THUMB + x; if (d <= z[i]) continue; z[i] = d;
          const u = (1 - B - G) * t[3] + B * t[5] + G * t[7], v = (1 - B - G) * t[4] + B * t[6] + G * t[8];
          const k = Math.min(AH - 1, Math.max(0, Math.floor((1 - v) * AH))) * AW + Math.min(AW - 1, Math.max(0, Math.floor(u * AW)));
          const h = shape ? [k, 8, 1, tile[k * 4], tile[k * 4 + 1], tile[k * 4 + 2]] : atlas.get(k);
          if (h && h[2] > .4) out.set(i, [i, 8, 1, ...h.slice(3).map(c => c * light), shape]); else out.set(i, [i, 0, 1, .62 * light, .6 * light, .6 * light]);
        }
    });
    for (const t of out.values()) if (t[6]) seen++;
    return { seen, texels: [...out.values()].map(t => t.slice(0, 6)) };
  };
  const front = shot(cat === 'hair' ? -.6 : -.45), back = mesh && cat === 'hair' ? shot(Math.PI - .75) : front;
  return (back.seen > front.seen * 1.75 ? back : front).texels;
}

// ------------------------------------------------------------------ catalogue
const previous = fs.existsSync(path.join(OUT, 'Catalogue.json')) ? JSON.parse(fs.readFileSync(path.join(OUT, 'Catalogue.json'))) : { palettes: [] };
const clean = s => s.replace(/\s*\(.*\)\s*$/, ''), slug = s => clean(s).toLowerCase().replace(/[^a-z0-9]+/g, '-');
// The library numbers the body's vertices in its own order, so the head's are found in the game's mesh by position.
const GAME = Object.fromEntries(['M', 'F'].map(s => [s, JSON.parse(fs.readFileSync(path.join(OUT, `../Adult${s === 'F' ? 'Female' : 'Male'}.json`))).points]));
function gameVertex(sex, v) {
  const at = models[SEXES[sex]].parts.Body.base.slice(v * 3, v * 3 + 3), all = GAME[sex];
  for (let i = 0; i < all.length; i += 3) if (Math.hypot(...at.map((c, k) => c - all[i + k])) < 1e-4) return i / 3;
  throw new Error(`head vertex ${v} of ${sex} is not in the game's mesh`);
}
const catalogue = { atlasWidth: AW, atlasHeight: AH, front: [FX, FY, FW, FH], thumb: THUMB, roles: ROLES, base: ROLES.flatMap(r => C.BASE[r]), heads: [], categories: [], palettes: [], aging: [] };
const layers = {}, add = (key, texels) => { if (texels.length) layers[key] = texels; return texels.length > 0; };

for (const sex in SEXES) {
  const tris = models[SEXES[sex]].parts.Body.tris.head;
  catalogue.heads.push({ sex, eyeRow: F[sex].eye, points: tris.flatMap(t => t.slice(0, 3).map(v => gameVertex(sex, v))), uv: tris.flatMap(t => t.slice(3, 9)),
    defaults: Object.keys(CATEGORIES).map(id => ({ id, item: (lib[id].find(i => i.id === 'original-' + sex.toLowerCase()) || lib[id].find(i => i.map && lib.maps[i.map].frame === sex) || {}).id || '' })).filter(d => d.item) });
}
for (const id in CATEGORIES) {
  const slot = CATEGORIES[id], items = [];
  for (const it of lib[id]) {
    const sexes = []; let closed = false;
    for (const sex in SEXES) {
      const key = `${sex}/${id}/${it.id}`; if (it.sex && it.sex !== sex) continue;
      let drawn;
      if (id === 'skins') drawn = add(key, probe(sex, { skin: it.id }).map(t => [t[0], 0, 1, t[3], t[4], t[5]]));
      else if (id === 'details') drawn = add(key, probe(sex, { details: [it.id] }));
      else {
        const all = probe(sex, { [slot]: it.id });
        if (id === 'brows') {
          const over = new Set(probe(sex, { brows: it.id, eyes: '__wall' }).filter(t => t[1] !== 2).map(t => t[0]));
          drawn = add(key, all.filter(t => over.has(t[0]))); drawn = add(key + '/under', all.filter(t => !over.has(t[0]))) || drawn;
        } else drawn = add(key, all);
        if (id === 'eyes') closed = add(key + '/closed', probe(sex, { eyes: it.id, expression: { blink: 'closed' } })) || closed;
        if (id === 'hair' || id === 'beards') drawn = add(key + '/thumb', thumbnail(sex, id, it, all)) || drawn;
      }
      if (drawn) sexes.push(sex);
    }
    // shell: this style is the long hair already modelled into the female body. modelled: its own shape still has to be imported.
    items.push({ id: it.id, name: clean(it.name || it.id), group: it.group || '', sexes: sexes.join(''), over: !!it.over, shell: it.mesh === 'original-long', mesh: it.mesh || '' });
  }
  catalogue.categories.push({ id, items });
}
for (const m of lib.aging || []) {
  const years = C.palette({ age: m.age[1], colours: { skin: [1, 1, 1] } }).skin;
  for (const sex in SEXES) add(`${sex}/aging/${m.id}`, probe(sex, { age: m.age[1] }, { aging: [{ ...m, strength: 1 }] }).map(t => t[1] ? t : [t[0], 0, t[2], t[3] / years[0], t[4] / years[1], t[5] / years[2]]));
  catalogue.aging.push({ id: m.id, from: m.age[0], to: m.age[1], strength: m.strength ?? 1 });
}
for (const id in lib.palettes) {
  const before = (previous.palettes.find(p => p.id === id) || { colours: [] }).colours, colours = [];
  for (const c of lib.palettes[id]) if (c.rgb) {
    const same = before.find(b => b.rgb.every((v, k) => v === c.rgb[k])); // a renamed colour keeps the id survivors were saved with
    colours.push({ id: same ? same.id : slug(c.name), name: clean(c.name), rgb: c.rgb });
  }
  catalogue.palettes.push({ id, colours });
}
for (const list of [...catalogue.categories.map(c => c.items), ...catalogue.palettes.map(p => p.colours)]) {
  const ids = list.map(i => i.id); if (new Set(ids).size !== ids.length || ids.some(i => !/^[a-z0-9-]+$/.test(i))) throw new Error('ids must be unique kebab-case: ' + ids);
}

// ------------------------------------------------------------------ files
const parts = [], int = n => { const b = Buffer.alloc(4); b.writeInt32LE(n); return b; };
parts.push(int(Object.keys(layers).length));
for (const key in layers) {
  const name = Buffer.from(key), body = Buffer.alloc(layers[key].length * 10);
  layers[key].forEach(([i, role, a, ...m], n) => {
    body.writeUInt16LE(i, n * 10); body[n * 10 + 2] = role; body[n * 10 + 3] = Math.round(Math.min(1, a) * 255);
    m.forEach((v, k) => body.writeUInt16LE(Math.min(65535, Math.round(v * 16384)), n * 10 + 4 + k * 2));
  });
  parts.push(int(name.length), name, int(layers[key].length), body);
}
fs.mkdirSync(OUT, { recursive: true });
fs.writeFileSync(path.join(OUT, 'Layers.bytes'), zlib.gzipSync(Buffer.concat(parts), { level: 9 }));
fs.writeFileSync(path.join(OUT, 'Catalogue.json'), JSON.stringify(catalogue, null, 1).replace(/\[\s+([-\d.,\s]+?)\s+\]/g, (_, n) => '[' + n.replace(/\s+/g, '') + ']') + '\n');

// ------------------------------------------------------------------ check: stacked layers must equal the compositor
function stack(sex, pick, colours, age = 34) {
  const out = new Float64Array(AW * AH * 3), base = r => colours[r] || C.BASE[r], put = key => { for (const [i, role, a, ...m] of layers[key] || []) for (let k = 0; k < 3; k++) out[i * 3 + k] = out[i * 3 + k] * (1 - a) + base(ROLES[role])[k] * m[k] * a; };
  put(`${sex}/skins/${pick.skin}`); put(`${sex}/beards/${pick.beard}`); put(`${sex}/mouths/${pick.mouth}`); put(`${sex}/noses/${pick.nose}`);
  put(`${sex}/brows/${pick.brows}/under`); put(`${sex}/eyes/${pick.eyes}`); put(`${sex}/brows/${pick.brows}`); put(`${sex}/hair/${pick.hair}`); return out;
}
let worst = 0;
for (const sex in SEXES) for (let n = 0; n < 40; n++) {
  const pick = {}; for (const id in CATEGORIES) if (id !== 'details') pick[CATEGORIES[id]] = lib[id][n % lib[id].length].id;
  const colours = {}; for (const p in lib.palettes) colours[p] = lib.palettes[p][n % lib.palettes[p].length].rgb; colours.lip = colours.skin.map((v, k) => v * [.70, .61, .74][k]);
  const want = C.compose(F[sex], { ...lib, aging: [], drape: null }, { ...pick, age: 34, colours }), got = stack(sex, pick, colours);
  F[sex].tx.forEach((t, i) => { for (let k = 0; k < 3; k++) worst = Math.max(worst, Math.abs(want[i * 4 + k] - got[i * 3 + k])); });
}
if (worst > 1) throw new Error('the layers do not rebuild the compositor: off by ' + worst);
console.log(`${Object.keys(layers).length} layers, ${catalogue.categories.map(c => c.id + ' ' + c.items.length).join(', ')}; off by at most ${worst.toFixed(3)} of 255`);
if (process.argv[3]) module.exports = fs.writeFileSync(process.argv[3], JSON.stringify(layers)); // optional dump for contact sheets
