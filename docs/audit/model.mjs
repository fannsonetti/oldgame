// Run from any directory with Node.js: node docs/audit/model.mjs
// Asset-derived ledger plus conditional route estimates. No Unity writes or gameplay.
import { readFileSync } from "node:fs";
import assert from "node:assert/strict";

const local = p => JSON.parse(readFileSync(new URL(p, import.meta.url), "utf8"));
const resources = "../../Assets/Primal/Resources/";
const recipes = local(resources + "Crafting/AgeI.json").recipes;
const tech = ["AgeI", "Farming"].map(id => local(resources + "Knowledge/" + id + ".json"));
const index = (items, key = "id") => Object.fromEntries(items.map(item => [item[key], item]));
const recipe = index(recipes);
const experiment = index(tech.flatMap(t => t.experiments));
const engram = index(tech.flatMap(t => t.engrams));
const { parts, moves } = local("./equipment-building.json");
const builds = index(parts);
const move = index(moves, "n");
const { timber } = local("./timber-crops.json");
const { stumps } = local("./scene-observations.json");
const round = n => Math.floor(n + .5);
const clamp = (n, low, high) => Math.max(low, Math.min(high, n));
const edge = (id, dull) => 1 - .55 * clamp(dull / move[id].edge, 0, 1);
const treeEffort = r => round(990 * clamp((r / .28) ** 2, .35, 3));
const treeRadius = (t, h) => t.scale * (t.shape[0] + (t.shape[1] - t.shape[0]) * clamp(h / t.shape[2], 0, 1));
const woodPower = (id, dull) => round(move[id].damage * (id === "HandAxe" ? 4.5 : 4.4) * edge(id, dull));
const bag = () => Object.create(null);
const bump = (obj, k, n = 1) => obj[k] = (obj[k] || 0) + n;
const count = (obj, k) => obj[k] || 0;
const sum = obj => Object.values(obj).reduce((a, b) => a + b, 0);
const category = ["gathering","processing","transport","crafting","research","building","hunting","fighting","exploration","survival","waiting"];
const makeStage = name => ({name, seconds: Object.fromEntries(category.map(c => [c,0])), counts:bag(), gathered:bag(), consumed:bag(), crafts:bag(), experiments:[], buildings:[], distance:0, timerSeconds:bag()});

function boulder(effort, id, firstWear=0, firstDull=0, edgeLoss=19.2, durability=move[id].durability) {
  const wearPer = id === "HandAxe" ? 16 : 10;
  let work=0, wear=firstWear, dull=firstDull, swings=0, broken=0, replaced=0;
  const drops={Stone:0,Flint:0}, events=[];
  while (work < effort) {
    if (wear >= durability) { wear=dull=0; replaced++; }
    const before=Math.floor(work / 3);
    work += (id === "HandAxe" ? 1 : 2) * edge(id,dull);
    wear += wearPer; dull = Math.min(move[id].edge, dull + (id === "HandAxe" ? edgeLoss : 12));
    if (wear >= durability) broken++;
    const dropsNow = [];
    for(let i=before+1;i<=Math.floor(Math.min(effort,work)/3)+(work>=effort?3:0);i++){
      const item = (i % 3 !== 0) === (id === "HandAxe") ? "Flint" : "Stone";
      bump(drops,item); dropsNow.push(item);
    }
    events.push({drops:dropsNow, wear, dull});
    swings++;
  }
  return {swings, broken, replaced, axes:replaced+1, drops, wear,dull,events};
}

// Search time, route detours, failed inputs and encounter time are scenario inputs in seconds/metres.
// Distances exclude timber return legs and hunt pursuit; those are added from modeled actions.
const profiles = {
  optimized: {click:.75, swing:1.12, gather:1.12, walk:3.7, haul:1.75, haulLeg:35, face:2, resist:1, rocks:[], repairs:0, fires:2,
    local:[230,380,240,300,140,330], scout:[80,80,80,150,60,120], find:[45,30,35,60,30,50],
    returns:[1,2,2,2,1,1], hunt:28, chicken:50, fight:10, misses:2, arrows:2, craftOverlap:.26, handling:1.3, losses:0},
  ordinary: {click:2.7, swing:1.43, gather:1.47, walk:2.9, haul:1.52, haulLeg:65, face:4, resist:1.15, rocks:[12,12], repairs:2, fires:4,
    local:[430,545,475,520,365,520], scout:[250,220,350,440,240,450], find:[220,140,180,280,210,220],
    returns:[2,3,3,3,2,2], hunt:70, chicken:100, fight:25, misses:6, arrows:2, craftOverlap:.14, handling:2.6, losses:1},
  struggling: {click:5.8, swing:1.96, gather:2.02, walk:2.4, haul:1.25, haulLeg:110, face:6, resist:1.3, rocks:[25,12,12], repairs:5, fires:7,
    local:[740,900,880,980,670,860], scout:[500,640,800,950,730,1000], find:[540,400,420,740,620,620],
    returns:[3,5,5,5,4,4], hunt:140, chicken:200, fight:65, misses:16, arrows:3, craftOverlap:.07, handling:4.6, losses:3},
};

function simulate(p) {
  const stages=[], stock=bag(), worn=bag(), known=new Set(tech.flatMap(t=>t.discoveries.filter(d=>d.known).map(d=>d.id)));
  const learned=new Set(Object.values(engram).filter(g=>g.known).map(g=>g.id));
  const constructed=new Set(), trees=timber.filter(t=>t.shape && t.shape[0]<=.38);
  let s, treeIndex=0, timberReady=false, rockReady=false, stockStones=0, foodSeconds=0, readyToSharpen=false;
  const add = (id,n) => bump(stock,id,n);
  const seconds = (id,n) => bump(s.seconds,id,n);
  const action = (id,n=1) => bump(s.counts,id,n);
  const pickup = (n=1,sec=.47) => { action("loose pickups",n); seconds("gathering",n*(sec*p.gather+.55*p.handling)); };
  const gather = (id,n,hits=n,sec=.47) => { add(id,n); bump(s.gathered,id,n); pickup(hits,sec); };
  const gathered = (id,n) => { add(id,n); bump(s.gathered,id,n); };
  const use = (id,n) => { assert(count(stock,id)>=n,`Missing ${id} ${n}`); add(id,-n); bump(s.consumed,id,n); };

  function start(name,i) {
    s=makeStage(name); stages.push(s);
    const patrol=p.local[i]+p.scout[i]; s.distance+=patrol;
    action("modeled supply returns",p.returns[i]);
    seconds("transport",p.local[i]/p.walk); seconds("exploration",p.scout[i]/p.walk+p.find[i]);
  }
  function learn(id) {
    if(!id || learned.has(id))return;
    const g=engram[id];
    assert(g && (g.requires||[]).every(d=>known.has(d)) && (g.after||[]).every(d=>learned.has(d)),`Locked ${id}`);
    learned.add(id); action("engrams learned"); seconds("research",2*p.click);
  }
  function tool(id, need=0) {
    if(!worn[id]) {
      const r=recipes.find(r=>r.outputs[0].item===id);
      assert(r,`No tool recipe for ${id}`); craft(r.id);
    }
    assert(worn[id] && worn[id].wear+need<=move[id].durability,`Unusable tool ${id}`);
    return worn[id];
  }
  function wearTool(id, n, dull=0) {
    const t=tool(id); t.wear+=n; t.dull=Math.min(move[id].edge,t.dull+dull);
    if(t.wear>=move[id].durability) {delete worn[id];action(id+" broken");}
  }
  function craft(id) {
    const r=recipe[id]; assert(!r.station || constructed.has(r.station==="workbench"?"crafting_station":r.station),r.station);
    learn(r.research);
    for(const t of r.tools||[])tool(t.item,t.wear);
    for(const m of r.materials) {source(m.item,m.count); use(m.item,m.count);}
    for(const t of r.tools||[])wearTool(t.item,t.wear);
    for(const o of r.outputs) {
      if(move[o.item]?.durability) {worn[o.item]={wear:0,dull:0};action("durable tools crafted");}
      else {
        add(o.item,o.count);
        if(o.item==="Shears")action("durable tools crafted");
      }
    }
    bump(s.crafts,id); bump(s.timerSeconds,r.station==="drying_rack"?"drying":"craft",r.seconds);
    seconds("crafting",p.click+(r.station==="workbench"?p.handling*2:0));
    if(r.station==="drying_rack") {
      // Most pelt time is covered by butchery, other study and tool work. Residual in the scenario below.
      seconds("processing",p.handling*2); action("drying loads");
    } else seconds("waiting",r.seconds*(1-p.craftOverlap));
  }
  function study(id) {
    const e=experiment[id];
    assert(constructed.has("research_table") && (e.requires||[]).every(d=>known.has(d)),id);
    source(e.sample,1);
    const groups=Object.groupBy(e.tools||[], t=>({
      WoodHammer:"percussion",StoneMaul:"percussion",HandAxe:"shaping",StoneAxe:"shaping",FlintKnife:"cutting",BoneKnife:"cutting",MeasuringCord:"measuring"
    })[t]);
    for(const choices of Object.values(groups)) {
      const chosen=choices.find(t=>worn[t]||count(stock,t))||choices[0];
      if(chosen==="MeasuringCord") {if(!count(stock,chosen))craft("measuring_cord");}
      else {tool(chosen,1);wearTool(chosen,1);}
    }
    if(e.outcome!=="preserve")use(e.sample,1);
    if(e.into && e.outcome!=="destroy")add(e.into,1);
    for(const b of e.byproducts||[])add(b.item,b.count);
    for(const d of e.reveals)known.add(d);
    s.experiments.push(id); bump(s.timerSeconds,"research",e.seconds);
    seconds("research",p.click*2+p.handling*(1+Object.keys(groups).length));
    // Counts separately from manipulating the table; mostly committed at the table.
    seconds("waiting",e.seconds);
  }
  function build(id, research) {
    learn(research);
    const b=builds[id]; tool("WoodHammer");
    for(const row of b.costs) {
      const [n,k]=row.split(" "); source(k,+n);use(k,+n);
      if(k==="Log") {
        for(let j=0;j<+n;j++){
          action("log shoulder trips");s.distance+=2*p.haulLeg;
          seconds("transport",p.haulLeg/p.walk+p.haulLeg/p.haul+3*p.handling);
        }
      }
    }
    constructed.add(id); s.buildings.push(id);
    action("component placements",b.components);action("building hammer swings",b.TotalHits);
    seconds("building",b.components*(.45+p.handling)+b.TotalHits*(.604*p.swing+.26*p.handling)+p.click*2);
  }
  function axeHit(id,cat) {
    action(cat==="processing"?"timber-processing swings":"tree-felling swings");
    seconds(cat,move[id].interval*p.swing);
    wearTool(id,id==="HandAxe"?1.24:1,id==="HandAxe"?1.6:1);
  }
  function chop(id,effort,cat) {
    action("aimed timber operations"); seconds(cat,p.face);
    while(effort>0){
      const t=tool(id);
      if(readyToSharpen && id==="StoneAxe" && t.dull>=30 && t.wear+Math.ceil(t.dull/4)<120) {
        t.wear+=Math.ceil(t.dull/4);t.dull=0;action("sharpenings");seconds("processing",p.click+p.handling);
      }
      effort-=woodPower(id,t.dull); axeHit(id,cat);
    }
  }
  function tree() {
    const t=trees[treeIndex++ % trees.length], id="StoneAxe";
    const notch=.5, clean=t.shape[3], length=(t.shape[2]-clean)*t.scale;
    action("trees felled");chop(id,treeEffort(treeRadius(t,notch)),"gathering");
    bump(s.timerSeconds,"timber settling",6);
    seconds("waiting",p.click); // gather prior pieces during most of the fall
    chop(id,90*clamp(2+round(t.shape[2]*t.scale/4),3,6),"processing");
    const sticks=clamp(round(length),4,10), thatch=2*Math.ceil(clamp(round(length*.6),2,8)/2);
    gather("Stick",sticks,sticks);gather("Thatch",thatch,thatch);
    let start=notch;
    while(clean-start>=.3-1e-5){
      const couldCut=clean-start>=.9-1e-5;
      const cut=couldCut?start+.6:clean;
      const length=(cut-start)*t.scale;
      const thickness=2*treeRadius(t,(start+cut)/2);
      if(couldCut){chop(id,treeEffort(treeRadius(t,cut)),"processing");action("crosscuts");}
      if(thickness>.7 || (length>=.6 && length>.8)){start=cut;continue;}
      if(length>=.6 && length<=.8 && thickness>=.137217664) {
        axeHit(id,"processing");action("lengthwise splits");seconds("processing",p.handling*2+1.1);
        gather("Wood",2,2,.65);
      } else if(length<.6 && thickness>=.068608832)gather("Wood",1,1,.65);
      else if(thickness<.068608832)gather("Stick",1,1,.65);
      start=cut;
    }
    // Leave unusable terminal offcuts in the field.
  }
  function extractRock(effort,id) {
    action("boulders broken"); seconds("gathering",p.face);
    const t=tool(id);
    const r=boulder(effort,id,t.wear,t.dull);
    for(const e of r.events){
      const t=tool(id);
      action("boulder swings"); seconds("gathering",move[id].interval*p.swing);
      for(const k of e.drops)gather(k,1);
      if(e.wear>=move[id].durability){delete worn[id];action(id+" broken");}
      else {t.wear=e.wear;t.dull=e.dull;}
    }
  }
  function source(id,n) {
    while(count(stock,id)<n){
      if(id==="Cord")craft("cord");
      else if(id==="Fiber") {
        const fibre=6, sticks=2; action("bushes stripped");action("bush pulls",fibre+sticks);
        gathered("Fiber",fibre);gathered("Stick",sticks);seconds("gathering",(fibre+sticks)*.7*p.gather+p.face);
      } else if(id==="Stick")gather("Stick",3,1);
      else if(id==="Flint")gather("Flint",1);
      else if(id==="Stone") {
        if(rockReady && worn.StoneAxe && stockStones++>2)extractRock(12,"StoneAxe");
        else gather("Stone",1);
      }
      else if(id==="Wood" && !timberReady) {
        // Cut one .5 m section off the 3.30 m authored starter deadfall. Reuses the same piece.
        chop("HandAxe",treeEffort(.15),"processing");gather("Wood",1,1,.65);action("crosscuts");
      } else if(id==="Wood")tree();
      else if(id==="Thatch") {
        source("Wood",count(stock,"Wood")+1);
        if(!timberReady){axeHit("HandAxe","processing");action("end shaves");gather("Thatch",1);}
      } else if(id==="Log") {
        // Produce the two structural logs, one from the pre-existing deadfall, one from a separately selected trunk.
        if(!count(s.counts,"structural logs")&&!stages.some(x=>count(x.counts,"structural logs"))) {
          // Five .5 m bootstrap cuts leave .70 m of a measured 3.30 m deadfall.
        } else {
          const t=trees[treeIndex++ % trees.length];action("trees felled");
          chop("StoneAxe",treeEffort(treeRadius(t,.5)),"gathering");
          chop("StoneAxe",treeEffort(treeRadius(t,1.9)),"processing");action("crosscuts");
          bump(s.timerSeconds,"timber settling",6);seconds("waiting",p.click);
        }
        gather("Log",1,1,1.1);action("structural logs");
      } else assert.fail(`Unplanned source ${id}`);
    }
  }

  function hunt(kind,n=1) {
    for(let j=0;j<n;j++){
      action(kind+" kills");action("carcasses recovered");action("carcasses skinned or plucked");
      action("carcasses butchered");action("butchery cuts",kind==="Rabbit"?3:4);
      const pursuit=kind==="Rabbit"?p.hunt:p.chicken;
      seconds("hunting",pursuit);s.distance+=pursuit*.9;
      seconds("fighting",p.fight*.19+(kind==="Rabbit"?1.2:1.5));
      seconds("processing",(kind==="Rabbit"?4+3.8:5+5.2)*p.resist+p.handling*6);
      seconds("transport",p.handling*1.5);
      if(kind==="Rabbit"){gathered("Pelt",1);gathered("Bone",2);gathered("RawMeat",3);}
      else{gathered("AnimalFat",2);gathered("Feather",6);gathered("Bone",3);gathered("RawMeat",6);}
      action("knife field uses",4);
      action("nominal carcass working strokes",kind==="Rabbit"?11:14);
    }
  }

  function maintenance() {
    // Assumes the foraging loop is begun early. Budgets blue/red mix by hydration, after a 70% drawdown allowance.
    const duration=sum(s.seconds), target=Math.max(0,Math.ceil((foodSeconds+duration*p.resist-755)/78));
    const prior=stages.reduce((all,v)=>all+count(v.counts,"berries eaten"),0);
    const berries=Math.max(0,target-prior);
    if(berries>0) {
      action("berries eaten",berries);bump(s.gathered,"SafeBerry",berries);
      seconds("survival",berries*(1.6+.7*p.gather+1.4*p.handling));
    }
    foodSeconds+=sum(s.seconds)*p.resist;
  }

  start("Bootstrap and first flint",0);
  // A healthy fist does 20 move damage × 1.65 timber bite.
  const bootstrapBlows=stumps.slice(0,2).reduce((n,t)=>n+Math.ceil(t.effort/33),0);
  action("stumps broken",2);action("fist blows on stumps",bootstrapBlows);seconds("gathering",bootstrapBlows*.6*p.swing+2*p.face);
  gather("Wood",4,4,.65);craft("wooden_hammer");build("research_table");
  study("flint_inspect");study("flint_strike");craft("hand_axe");craft("flint_knife");
  maintenance();

  start("Hafted axe and first weapon",1);
  craft("measuring_cord");
  for(const id of ["stick_bend","stick_break","wood_split","wood_load","flint_edge","flint_haft"])study(id);
  for(const effort of p.rocks)extractRock(effort,"HandAxe");
  build("crafting_station","workbench");craft("stone_axe");craft("spear");
  rockReady=timberReady=readyToSharpen=true;
  maintenance();

  start("Finished shelter, fire and storage",2);
  for(const id of ["wood_notch","wood_box"])study(id);
  build("lean_to","lean_to");build("bed","bedding");
  build("campfire","campfire");build("cooking_spit_1","spit_roasting");build("storage_chest","storage_chest");
  source("Wood",p.fires);use("Wood",p.fires);action("fire fuel added",p.fires);action("fire ignition");
  seconds("survival",(p.fires+1)*p.handling);
  craft("bandage");for(let i=0;i<p.repairs;i++){craft("bandage");seconds("survival",18*p.resist);action("injury treatments");}
  maintenance();

  start("Butchery, hide and armor research",3);
  build("skinning_frame","butchery");build("butchering_table","butchery");
  hunt("Rabbit");study("pelt_stretch");build("drying_rack","hide_curing");craft("dry_pelt");
  hunt("Rabbit",2+p.losses);craft("dry_pelt");craft("dry_pelt");
  for(const id of ["bone_inspect","bone_break","bone_grind"])study(id);
  craft("bone_knife");study("driedpelt_scrape");craft("dress_hide");study("offcut_lace");
  study("leather_cut");craft("stone_maul");study("leather_impact");study("driedpelt_warm");
  action("cooking batches",2);bump(s.timerSeconds,"cooking",140);seconds("processing",8*p.handling);
  seconds("waiting",18*p.resist); // residual rack/spit and material settling on the critical path
  maintenance();

  start("Bow, upgraded spear, armor and shears",4);
  known.add("concept.projectiles");action("successful thrown hit");action("missed attacks",p.misses);
  seconds("fighting",p.fight+p.misses*1.3);source("Stone",1);use("Stone",1);
  learn("slingshot"); // required knowledge, no required physical slingshot
  for(const id of ["stick_string","stick_launch","stick_weave","bone_barb"])study(id);
  craft("bow");for(let i=0;i<p.arrows;i++)craft("arrows");
  craft("harpoon");
  for(const id of ["wood_chest","wood_bracers","wood_leg_guards","wood_helmet","fur_boots","shears"])craft(id);
  maintenance();

  start("Harvesting tools and planted provision plot",5);
  gather("Wheat",3,3,.9);gather("WheatSeeds",3,0); // co-products of three actual wild harvests
  for(const id of ["wheat_thresh","wheatseeds_examine","wheatseeds_sprout","wheatseeds_tend"])study(id);
  hunt("Chicken");craft("stone_hoe");craft("stone_sickle");craft("watering_vessel");
  action("water fills");seconds("survival",p.handling);
  use("WheatSeeds",2);action("farm tilled cells",2);action("farm planting actions",2);action("farm watering actions",2);
  seconds("gathering",2*(move.StoneHoe.interval+.55+.8)*p.swing+6*p.handling);
  // End once the provision plot is planted. Crop maturity is off the critical path for the berry loop.
  maintenance();

  const total=makeStage("TOTAL");
  for(const row of stages){
    for(const key of ["seconds","counts","gathered","consumed","crafts","timerSeconds"])
      for(const [id,n] of Object.entries(row[key]))bump(total[key],id,n);
    total.experiments.push(...row.experiments);total.buildings.push(...row.buildings);total.distance+=row.distance;
  }
  const summarize = row=>({...row, minutes:+(sum(row.seconds)/60).toFixed(2), hours:+(sum(row.seconds)/3600).toFixed(3), distance:round(row.distance)});
  return {stages:stages.map(summarize),total:summarize(total),stock,worn};
}

const rockCases=[12,23,25,42].map(effort=>({effort,...Object.fromEntries(["HandAxe","StoneAxe"].map(id=>{
  const low=boulder(effort,id,0,0,id==="HandAxe"?20:12);
  const high=boulder(effort,id,0,0,id==="HandAxe"?19:12);
  const {events,...nominal}=boulder(effort,id);
  let flintBalance=0, lowestBalance=0, replacementNext=true;
  for(const event of events) {
    if (replacementNext) flintBalance--;
    lowestBalance=Math.min(flintBalance,lowestBalance);
    flintBalance+=event.drops.filter(item=>item==="Flint").length;
    replacementNext=event.wear>=move[id].durability;
  }
  return [id,{...nominal,externalFlintWithImmediateReuse:-lowestBalance,rollSwingRange:[high.swings,low.swings].sort((a,b)=>a-b)}];
}))}));
assert.equal(rockCases[0].HandAxe.swings,18);
assert.equal(rockCases[0].HandAxe.externalFlintWithImmediateReuse,4);
assert.equal(rockCases[2].HandAxe.externalFlintWithImmediateReuse,7);
console.log(JSON.stringify({rockCases,profiles:Object.fromEntries(Object.entries(profiles).map(([k,p])=>[k,simulate(p)]))},null,2));
