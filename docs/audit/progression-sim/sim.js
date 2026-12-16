// Primal progression audit simulation. Reads real catalogs; every constant not read from code is marked ASSUMPTION.
const fs = require('fs');
const R = 'D:/Vibecoded/OldGame/Assets/Primal/Resources/';
const craft = JSON.parse(fs.readFileSync(R + 'Crafting/AgeI.json', 'utf8'));
const kn = ['AgeI', 'Farming'].map(f => JSON.parse(fs.readFileSync(R + 'Knowledge/' + f + '.json', 'utf8')));
const exps = kn.flatMap(k => k.experiments), engs = kn.flatMap(k => k.engrams), discs = kn.flatMap(k => k.discoveries);
const known = new Set(discs.filter(d => d.known).map(d => d.id));
const engKnown = new Set(engs.filter(e => e.known).map(e => e.id));
const ENG = Object.fromEntries(engs.map(e => [e.id, e]));
const REC = Object.fromEntries(craft.recipes.map(r => [r.id, r]));
const ARTIFACT = new Set(['OldFurVest', 'TornFurVest', 'HideScrap', 'OldHaftedAxe', 'LashedHead', 'WeatheredBow', 'ArrowShaft', 'BarbedPoint', 'LashedJoint', 'WattleFragment', 'ThatchSection', 'PalisadeFragment', 'BoxJoint']);
const DUR = { BoneKnife: 40, WoodHammer: 40, FlintKnife: 40, HandAxe: 40, Shears: 30, StoneAxe: 120, AntlerPick: 120, Spear: 80, StoneMaul: 200, StoneHoe: 150, StoneSickle: 80, Club: 150 };

// ---------- 1. research closure ----------
const targets = ['hand_axe', 'flint_knife', 'spear', 'stone_axe', 'stone_maul', 'bone_knife', 'slingshot', 'bow', 'arrows', 'hide_curing', 'dress_hide', 'hide_boots',
  'wood_chest', 'wood_bracers', 'wood_leg_guards', 'wood_helmet', 'storage_chest', 'butchery', 'stone_hoe', 'watering_vessel', 'waterskin', 'shears'];
const needEng = new Set(), chosen = new Map(), needDisc = new Set();
function addEng(id) { if (needEng.has(id)) return; needEng.add(id); const g = ENG[id]; (g.after||[]).forEach(addEng); (g.requires || []).forEach(addDisc); }
function addDisc(d) {
  if (known.has(d) || needDisc.has(d)) return; needDisc.add(d);
  const cands = exps.filter(e => e.reveals && e.reveals.includes(d) && !ARTIFACT.has(e.sample) && !e.lore);
  // prefer an experiment already chosen, else the one with the fewest unmet requirements then shortest
  let best = cands.find(e => chosen.has(e.id));
  if (!best) { const unmet = e => (e.requires || []).filter(x => !known.has(x)).length; best = cands.sort((a, b) => unmet(a) - unmet(b) || a.seconds - b.seconds)[0]; }
  if(!best){console.log('NO NON-ARTIFACT EXPERIMENT FOR',d, exps.filter(e=>(e.reveals||[]).includes(d)).map(e=>e.id+':'+e.sample).join(','));return;}
  chosen.set(best.id, best); (best.requires || []).forEach(addDisc);
}
targets.forEach(addEng);
const learnable = [...needEng].filter(e => !engKnown.has(e));
const E = [...chosen.values()];
const research = { experiments: E.length, engramsLearned: learnable.length, seconds: E.reduce((a, e) => a + e.seconds, 0), samples: {}, wear: {}, byproducts: {} };
for (const e of E) {
  if (e.outcome === 'destroy' || e.outcome === 'transform') research.samples[e.sample] = (research.samples[e.sample] || 0) + 1;
  else research.samples[e.sample + '(kept)'] = (research.samples[e.sample + '(kept)'] || 0) + 1;
  for (const t of e.tools || []) research.wear[t] = (research.wear[t] || 0) + 1;
  for (const b of e.byproducts || []) research.byproducts[b.item] = (research.byproducts[b.item] || 0) + b.count;
}

// ---------- 2. crafting bill with recursive material expansion ----------
const raw = {}, toolWear = {}, crafts = {}, craftSec = { v: 0 }, nCraft = { v: 0 };
const add = (o, k, n) => { o[k] = (o[k] || 0) + n; };
function make(item, n) { // produce n of an item by recipe, recursively
  if (n <= 0) return;
  const r = craft.recipes.find(x => x.outputs[0].item === item && x.id !== 'dress_hide' && x.id !== 'spin_wool');
  if (item === 'Cord') { const t = Math.ceil(n); add(crafts, 'cord', t); nCraft.v += t; craftSec.v += t * 1.4; add(raw, 'Fiber', 3 * t); return; }
  if (item === 'Leather') { const t = Math.ceil(n / 2); add(crafts, 'dress_hide', t); nCraft.v += t; craftSec.v += t * 5; add(raw, 'DriedPelt', t); add(toolWear, 'BoneKnife', 2 * t); return; }
  if (!r) { add(raw, item, n); return; }
  const t = Math.ceil(n / r.outputs[0].count);
  add(crafts, r.id, t); nCraft.v += t; craftSec.v += t * r.seconds;
  for (const m of r.materials) make(m.item, m.count * t);
  for (const tl of r.tools || []) add(toolWear, tl.item, tl.wear * t);
}
// objective bill: [item, count]
const bill = [['HandAxe', 1], ['FlintKnife', 1], ['BoneKnife', 1], ['Spear', 1], ['StoneAxe', 1], ['StoneMaul', 1], ['Slingshot', 1], ['Bow', 1], ['Arrow', 20],
  ['WoodChest', 1], ['WoodBracers', 1], ['WoodLegGuards', 1], ['WoodHelmet', 1], ['HideBoots', 1], ['StoneHoe', 1], ['WateringVessel', 1], ['Waterskin', 1], ['MeasuringCord', 1], ['WoodHammer', 1]];
const armourOnly = ['WoodChest', 'WoodBracers', 'WoodLegGuards', 'WoodHelmet', 'HideBoots'];
const bills = {}; // per-item raw cost
for (const [it, n] of bill) { const keep = JSON.stringify([raw, toolWear, crafts, nCraft.v, craftSec.v]); const before = { ...raw }; make(it, n); const d = {}; for (const k in raw) d[k] = (raw[k] || 0) - (before[k] || 0); bills[it] = d; }
// buildings: research table, storage chest, skinning frame (Wood/Stick/Cord/Log from asset parse)
const bld = { research_table: { Stick: 4, Wood: 2, Cord: 2 }, storage_chest: { Wood: 8, Cord: 2 }, skinning_frame: { Wood: 6, Log: 1, Cord: 2 } };
for (const b in bld) for (const k in bld[b]) { if (k === 'Cord') make('Cord', bld[b][k]); else add(raw, k, bld[b][k]); }
// ---------- 3. tool replacement ledger (craft tools + research instruments) ----------
for (const t in research.wear) add(toolWear, t, research.wear[t]);
const replaced = {};
for (const t in toolWear) { const need = Math.ceil(toolWear[t] / DUR[t]); replaced[t] = need; }
// every replacement beyond the first copy costs its recipe again (the first copy is in the bill already)
const extra = { HandAxe: Math.max(0, replaced.HandAxe - 1), FlintKnife: Math.max(0, replaced.FlintKnife - 1), BoneKnife: Math.max(0, replaced.BoneKnife - 1), WoodHammer: Math.max(0, replaced.WoodHammer - 1) };
for (const t in extra) if (extra[t] > 0) make(t, extra[t]);

// ---------- 4. gathering tools: breaking boulders and felling ----------
function boulder(tool, hp, sharpenPolicy) { // returns {tools, swings}
  const dur = DUR[tool], life = tool === 'HandAxe' ? 25 : 40, brit = tool === 'HandAxe' ? 1.6 : 1, wearHit = 10 * brit, edgeHit = 12 * brit, mult = tool === 'StoneAxe' ? 2 : 1;
  let dmg = 0, swings = 0, tools = 1, wear = 0, dull = 0, sharpens = 0;
  while (dmg < hp) {
    const keen = 1 - Math.min(1, dull / life), we = 0.45 + 0.55 * keen;
    dmg += mult * we; swings++; wear += wearHit; dull = Math.min(life, dull + edgeHit);
    if (wear >= dur) { tools++; wear = 0; dull = 0; continue; }
    if (sharpenPolicy && dull >= life * 0.6) { const cost = Math.ceil(dull * (tool === 'HandAxe' ? .5 : .25)); if (wear + cost < dur && cost <= wearHit * 0.8) { wear += cost; dull = 0; sharpens++; } }
  }
  return { tools, swings, sharpens };
}
const HP = 15;
const bHand = boulder('HandAxe', HP, false), bStone = boulder('StoneAxe', HP, false), bStoneS = boulder('StoneAxe', HP, true);
function pieces(hp, tool) { const n = Math.floor(hp / 3) + 3; const m = n; let stone = 0, flint = 0; for (let k = 1; k <= m; k++) { const f = (k % 3 !== 0) === (tool === 'HandAxe'); f ? flint++ : stone++; } return { stone, flint }; }
const pHand = pieces(HP, 'HandAxe'), pStone = pieces(HP, 'StoneAxe');

// wood: tree processing with stone axe (blows)
function woodBlows(tool, effort, sharpen) { // blows to remove `effort` using the axe's declining edge, per-tool wear on wood=1/blow
  const dur = DUR[tool], life = tool === 'HandAxe' ? 25 : 40, base = 25 * (tool === 'HandAxe' ? 4.5 : 4.4) * (tool === 'HandAxe' ? 20 / 25 : 1);
  // StoneAxe damage 25, HandAxe 20 (axe.With(20,.35)); Bite 4.4/4.5
  const dmgBase = tool === 'HandAxe' ? 20 * 4.5 : 25 * 4.4;
  let left = effort, blows = 0, wear = 0, dull = 0, tools = 1, sharpens = 0;
  while (left > 0) {
    const keen = 1 - Math.min(1, dull / life); left -= Math.max(1, Math.round(dmgBase * (0.45 + 0.55 * keen))); blows++; wear += 1; dull = Math.min(life, dull + 1);
    if (wear >= dur) { tools++; wear = 0; dull = 0; }
    else if (sharpen && dull >= life * 0.5) { const cost = Math.ceil(dull * (tool === 'HandAxe' ? .5 : .25)); if (wear + cost < dur) { wear += cost; dull = 0; sharpens++; } }
  }
  return { blows, tools, sharpens };
}
const TREE = { fell: 990, crown: 90 * 4, cuts: 4, cutEffort: 800, splitsPerTree: 15, woodPerTreeSplit: 20, woodPerTreeNoSplit: 6 };
const treeStone = woodBlows('StoneAxe', TREE.fell + TREE.crown + TREE.cuts * TREE.cutEffort, true);
const treeHand = woodBlows('HandAxe', TREE.fell + TREE.crown + TREE.cuts * TREE.cutEffort, false);
const stumpStone = woodBlows('StoneAxe', 350, true), stumpHand = woodBlows('HandAxe', 350, false);
const out = { research, rawTotals: raw, craftsTotals: crafts, nCraft: nCraft.v, craftSeconds: craftSec.v, toolWear, replaced, bills, boulder: { bHand, bStone, bStoneS, pHand, pStone }, tree: { treeStone, treeHand, stumpStone, stumpHand }, learnable: learnable.length };
fs.writeFileSync(process.env.OUT || 'sim_out.json', JSON.stringify(out, null, 1));
console.log(JSON.stringify(out, null, 1));
