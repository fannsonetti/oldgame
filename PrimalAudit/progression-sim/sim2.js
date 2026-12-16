const fs=require('fs');
const R='D:/Vibecoded/OldGame/Assets/Primal/Resources/';
const craft=JSON.parse(fs.readFileSync(R+'Crafting/AgeI.json','utf8'));
const kn=['AgeI','Farming'].map(f=>JSON.parse(fs.readFileSync(R+'Knowledge/'+f+'.json','utf8')));
const exps=kn.flatMap(k=>k.experiments),engs=kn.flatMap(k=>k.engrams),discs=kn.flatMap(k=>k.discoveries);
const known=new Set(discs.filter(d=>d.known).map(d=>d.id)),engKnown=new Set(engs.filter(e=>e.known).map(e=>e.id));
const ENG=Object.fromEntries(engs.map(e=>[e.id,e]));
const ART=new Set(['OldFurVest','TornFurVest','HideScrap','OldHaftedAxe','LashedHead','WeatheredBow','ArrowShaft','BarbedPoint','LashedJoint','WattleFragment','ThatchSection','PalisadeFragment','BoxJoint']);
const DUR={BoneKnife:40,WoodHammer:40,FlintKnife:40,HandAxe:40,StoneAxe:120};
const add=(o,k,n)=>{o[k]=(o[k]||0)+n};
// ---- research closure, incremental by group
const chosen=new Map(),needDisc=new Set(),needEng=new Set();
function addEng(id){if(needEng.has(id))return;needEng.add(id);const g=ENG[id];(g.after||[]).forEach(addEng);(g.requires||[]).forEach(addDisc)}
function addDisc(d){if(known.has(d)||needDisc.has(d))return;needDisc.add(d);
 const c=exps.filter(e=>(e.reveals||[]).includes(d)&&!ART.has(e.sample)&&!e.lore);
 let b=c.find(e=>chosen.has(e.id));if(!b){const un=e=>(e.requires||[]).filter(x=>!known.has(x)).length;b=c.sort((a,b)=>un(a)-un(b)||a.seconds-b.seconds)[0]}
 if(!b)return;chosen.set(b.id,b);(b.requires||[]).forEach(addDisc)}
// ---- crafting expansion
function expand(item,n,acc){ // acc: {raw,crafts,sec,n,wear}
 if(n<=0)return;
 if(item==='Cord'){acc.crafts.cord=(acc.crafts.cord||0)+n;acc.n+=n;acc.sec+=1.4*n;add(acc.raw,'Fiber',3*n);return}
 if(item==='Leather'){const t=Math.ceil(n/2);acc.crafts.dress_hide=(acc.crafts.dress_hide||0)+t;acc.n+=t;acc.sec+=5*t;add(acc.raw,'DriedPelt',t);add(acc.wear,'BoneKnife',2*t);return}
 const r=craft.recipes.find(x=>x.outputs[0].item===item&&x.id!=='dress_hide'&&x.id!=='spin_wool');
 if(!r){add(acc.raw,item,n);return}
 const t=Math.ceil(n/r.outputs[0].count);acc.crafts[r.id]=(acc.crafts[r.id]||0)+t;acc.n+=t;acc.sec+=r.seconds*t;
 for(const m of r.materials)expand(m.item,m.count*t,acc);
 for(const tl of r.tools||[])add(acc.wear,tl.item,tl.wear*t)}
const BLD={research_table:{Stick:4,Wood:2,Cord:2,comps:3},storage_chest:{Wood:8,Cord:2,comps:4},skinning_frame:{Wood:6,Log:1,Cord:2,comps:4}};
const G=[
 {name:'M1 Hammer, research table, hand axe',targets:['hand_axe'],items:[['WoodHammer',1],['HandAxe',1]],build:['research_table']},
 {name:'M2 Stone axe, spear, maul (hafting)',targets:['stone_axe','spear','stone_maul'],items:[['MeasuringCord',1],['StoneAxe',1],['Spear',1],['StoneMaul',1]],build:[]},
 {name:'M3 Knives + ranged kit',targets:['flint_knife','bone_knife','slingshot','bow','arrows'],items:[['FlintKnife',1],['BoneKnife',1],['Slingshot',1],['Bow',1],['Arrow',20]],build:[],rabbits:2,thrown:true},
 {name:'M4 Butchery, curing, leather, boots',targets:['butchery','hide_curing','dress_hide','hide_boots','waterskin'],items:[['HideBoots',1],['Waterskin',1]],build:['skinning_frame'],rabbits:4},
 {name:'M5 Wood armour (4 pieces)',targets:['wood_chest','wood_bracers','wood_leg_guards','wood_helmet'],items:[['WoodChest',1],['WoodBracers',1],['WoodLegGuards',1],['WoodHelmet',1]],build:[]},
 {name:'M6 Storage + farm tools',targets:['storage_chest','stone_hoe','watering_vessel'],items:[['StoneHoe',1],['WateringVessel',1]],build:['storage_chest']},
];
for(const g of G){
 const before=new Set(chosen.keys());g.targets.forEach(addEng);
 g.exps=[...chosen.values()].filter(e=>!before.has(e.id));
 g.learn=g.targets.length;
 g.acc={raw:{},crafts:{},sec:0,n:0,wear:{}};
 for(const [it,n] of g.items)expand(it,n,g.acc);
 g.hits=0;for(const b of g.build){const d=BLD[b];for(const k in d){if(k==='comps')g.hits+=d[k]*2.5;else if(k==='Cord')expand('Cord',d[k],g.acc);else add(g.acc.raw,k,d[k])}g.build_n=(g.build_n||0)+d.comps}
 // research tool wear counts
 for(const e of g.exps)for(const t of e.tools||[])add(g.acc.wear,t,1);
}
// learned engrams: only count those that are not known
for(const g of G)g.learn=[...needEng].length; // overwritten below
let prev=new Set(engKnown);
// recount: engrams newly required per group
{const seen=new Set(engKnown);for(const g of G){const s=new Set();const walk=id=>{if(s.has(id)||seen.has(id))return;s.add(id);(ENG[id].after||[]).forEach(walk)};g.targets.forEach(walk);g.learn=s.size;s.forEach(x=>seen.add(x))}}
// ---- profile model (ASSUMPTIONS)
const P={
 opt:{walk:5.0,act:.5,hit:.9,craftUI:2.5,expUI:8,learnUI:3,swing:1.08,misc:1.12,rf:1,stamWait:.08,hunt:60,ret:4,survActs:1.0,scout:1.0},
 ord:{walk:3.9,act:1.2,hit:.75,craftUI:5,expUI:18,learnUI:6,swing:1.15,misc:1.35,rf:1.6,stamWait:.15,hunt:130,ret:8,survActs:1.0,scout:1.5},
 str:{walk:3.0,act:2.5,hit:.55,craftUI:10,expUI:35,learnUI:12,swing:1.3,misc:1.8,rf:2.5,stamWait:.25,hunt:260,ret:14,survActs:1.25,scout:2.5},
};
// world densities (per m2) from sampled scene (prior sample, boulder counts re-verified independently): see report
const D={bush:255/125664,berry:117/125664,stickPick:400/125664,flint:174/125664,tree:396/125664,stump:33/125664,boulder:72/125664,looseStone:28/125664};
const tour=rho=>0.9/Math.sqrt(rho); // metres between consecutive nodes on a greedy tour
// per-unit gather costs [walk m, action count, hold seconds]
const COST={fiber:{m:tour(D.bush)/4.8,a:6/4.8,h:6*.7/4.8,sticksBy:1.2/4.8},stick:{m:tour(D.stickPick)/3,a:1/3,h:.65/3},flint:{m:tour(D.flint),a:1,h:.65},
 stoneLoose:{m:tour(D.looseStone),a:1,h:.65},berry:{m:tour(D.berry)/4,a:1,h:.7+1.5}};
// ---- boulder & timber mechanics (derived in sim.js from Anatomy/ResourceField/Timber)
const boulderStone={swings:9,tools:1,sharpens:4,stone:6,flint:2},boulderHand={swings:22,tools:8,stone:2,flint:6};
const TREE_STONE={blows:(fell,crown,cuts)=>0};
function woodBlows(tool,effort,sharpen){const dur=DUR[tool],life=tool==='HandAxe'?25:40,dmg=tool==='HandAxe'?90:110;let left=effort,blows=0,wear=0,dull=0,tools=1,sh=0;
 while(left>0){const keen=1-Math.min(1,dull/life);left-=Math.max(1,Math.round(dmg*(.45+.55*keen)));blows++;wear++;dull=Math.min(life,dull+1);
  if(wear>=dur){tools++;wear=0;dull=0}else if(sharpen&&dull>=life*.5){const c=Math.ceil(dull*(tool==='HandAxe'?.5:.25));if(wear+c<dur){wear+=c;dull=0;sh++}}}
 return{blows,tools,sh}}
const TR={fell:1140,crown:360,cutEff:520,cuts:4};
const treeS=woodBlows('StoneAxe',TR.fell+TR.crown+TR.cuts*TR.cutEff,true),treeH=woodBlows('HandAxe',TR.fell+TR.crown+5*TR.cutEff,false),stumpS=woodBlows('StoneAxe',350,true);
const WOOD_PER_TREE_SPLIT=17,SPLIT_BLOWS=14,WOOD_PER_TREE_CUT=6;
// ---- evaluate
function run(p,profile,opts){
 const pr=P[profile];const out={};let cum=0;const cat={gather:0,process:0,travel:0,craft:0,research:0,build:0,hunt:0,survival:0,wait:0};const rows=[];
 const walk=m=>m/pr.walk;
 let stock={Wood:7,Stone:3,Stick:2,Fiber:2,Flint:1};
 const totals={swings:0,trees:0,boulders:0,toolsMade:0,crafts:0,exps:0,learns:0,gathers:0,walkM:0,rabbits:0,bushes:0};
 for(const g of G){
  const t0={...cat};const raw={...g.acc.raw};
  // research table etc.
  const nexp=g.exps.length;const rf=pr.rf||1;cat.research+=(g.exps.reduce((a,e)=>a+pr.expUI,0)+g.learn*pr.learnUI)*rf;cat.wait+=g.exps.reduce((a,e)=>a+e.seconds,0)*rf;totals.exps+=nexp;totals.learns+=g.learn;
  for(const e of g.exps){for(const b of e.byproducts||[])add(stock,b.item,b.count);if(e.outcome==='destroy'||e.outcome==='transform')add(raw,e.sample,e.sample==='Leather'?1:1)}
  cat.craft+=g.acc.n*pr.craftUI;cat.wait+=g.acc.sec;totals.crafts+=g.acc.n;
  cat.build+=g.hits*1.0+(g.build_n||0)*3*(pr.act/.5)+g.hits*0; 
  // net needs after starting stock
  const need=k=>{const have=stock[k]||0;const take=Math.min(have,raw[k]||0);stock[k]=have-take;return Math.max(0,(raw[k]||0)-take)};
  let wood=need('Wood'),stone=need('Stone'),flint=need('Flint'),stick=need('Stick'),fiber=need('Fiber'),pelt=raw.DriedPelt||0;
  // extra needs from sampled research items
  flint+=raw.Flint? 0:0;
  for(const k of ['Flint','Stick','Wood','Bone','Stone']){} 
  // research samples consumed in addition to crafting
  for(const e of g.exps){if(e.outcome==='destroy'){const s=e.sample;if(s==='Flint')flint++;if(s==='Wood')wood++;if(s==='Stick')stick++;if(s==='Stone')stone++}} 
  const stickByFiber=Math.min(stick,fiber*COST.fiber.sticksBy);stick-=stickByFiber;
  // fibre
  cat.gather+=fiber*(COST.fiber.a*(pr.act)+COST.fiber.h);cat.travel+=walk(fiber*COST.fiber.m*pr.scout);totals.walkM+=fiber*COST.fiber.m*pr.scout;totals.bushes+=fiber/4.8;
  cat.gather+=stick*(COST.stick.a*pr.act+COST.stick.h);cat.travel+=walk(stick*COST.stick.m*pr.scout);totals.walkM+=stick*COST.stick.m*pr.scout;
  cat.gather+=flint*(pr.act+.65);cat.travel+=walk(flint*COST.flint.m*pr.scout);totals.walkM+=flint*COST.flint.m*pr.scout;
  // stone: from loose stones first (up to 6), rest by boulder with stone axe (after M2) or hand axe (M1)
  const stoneAxeAvail=(g!==G[0]);
  let loose=Math.min(stone,opts.looseStone?6:0);stone-=loose;
  cat.gather+=loose*(pr.act+.65);cat.travel+=walk(loose*COST.stoneLoose.m*pr.scout);totals.walkM+=loose*COST.stoneLoose.m*pr.scout;
  if(stone>0){const b=stoneAxeAvail?boulderStone:boulderHand;const nb=Math.ceil(stone/b.stone);totals.boulders+=nb;
   cat.process+=nb*b.swings*pr.swing*(stoneAxeAvail?.72:.6)/pr.hit*(1+pr.stamWait);totals.swings+=nb*b.swings;
   const tools=nb*(b.tools-(stoneAxeAvail?1:0)+ (stoneAxeAvail?0:0));// replacement axes consumed
   const mk=stoneAxeAvail?nb*0:nb*(b.tools);totals.toolsMade+=mk;cat.craft+=mk*(2+pr.craftUI);raw.__fiberForTools=(raw.__fiberForTools||0)+mk*3;
   cat.travel+=walk(nb*tour(D.boulder)*pr.scout);totals.walkM+=nb*tour(D.boulder)*pr.scout;flint-=0;}
  // wood
  let w=wood;
  if(w>0){ if(!stoneAxeAvail){ // hand axe only: stumps first (2 wood), else cut rounds
     const st=Math.min(Math.ceil(w/2),opts.stumps);const got=st*2;cat.process+=st*stumpS.blows*.6*pr.swing/pr.hit;totals.swings+=st*stumpS.blows;cat.travel+=walk(st*tour(D.stump)*pr.scout);totals.walkM+=st*tour(D.stump)*pr.scout;cat.gather+=got*(pr.act+.65);w=Math.max(0,w-got);
     if(w>0){const n=Math.ceil(w/WOOD_PER_TREE_CUT);totals.trees+=n;const bl=n*treeH.blows;cat.process+=bl*.6*pr.swing/pr.hit*(1+pr.stamWait);totals.swings+=bl;cat.gather+=w*(pr.act+.65)+n*6*pr.act;cat.travel+=walk(n*tour(D.tree)*pr.scout);totals.walkM+=n*tour(D.tree)*pr.scout;totals.toolsMade+=n*(treeH.tools-1)+0;cat.craft+=n*(treeH.tools)*(2+pr.craftUI)}
   } else {const st=Math.min(Math.ceil(w/2),opts.stumps*0);const per=opts.split?WOOD_PER_TREE_SPLIT:WOOD_PER_TREE_CUT;const n=Math.ceil(w/per);totals.trees+=n;
     const bl=n*(treeS.blows+(opts.split?SPLIT_BLOWS:2*0));cat.process+=bl*.72*pr.swing/pr.hit*(1+pr.stamWait)+(opts.split?n*8*(pr.act*3):n*6*pr.act);totals.swings+=bl;
     cat.gather+=w*(pr.act+.65);cat.travel+=walk(n*tour(D.tree)*pr.scout);totals.walkM+=n*tour(D.tree)*pr.scout;}}
  // pelts/hunting
  if(g.rabbits){cat.hunt+=g.rabbits*pr.hunt;totals.rabbits+=g.rabbits;cat.travel+=g.rabbits*30/pr.walk*0}
  if(g.thrown){cat.hunt+=pr.hunt*.7}
  if(pelt>0){cat.wait+=pelt*18}
  // baseline return trips
  cat.travel+=walk(2*100)*pr.ret/G.length;totals.walkM+=200*pr.ret/G.length;
  rows.push({m:g.name,exps:nexp,learn:g.learn,crafts:g.acc.n,raw:{wood:Math.round(wood),stone:Math.round(stone+loose),flint:Math.round(flint),stick:Math.round(stick),fiber:Math.round(fiber)}});
  g.t=Object.values(cat).reduce((a,b)=>a+b,0)*pr.misc;
 }
 // misc multiplier applied to everything (idle, menus, mistakes)
 const base=Object.values(cat).reduce((a,b)=>a+b,0);
 for(const k in cat)cat[k]*=pr.misc;
 let T=Object.values(cat).reduce((a,b)=>a+b,0);
 // survival upkeep: one berry per 75.6 s of thirst => proportional to total minutes; cost per berry
 const berriesPerSec=1/75.6;let berryT=0;
 const perBerry=pr.act+.7+1.5+tour(D.berry)/4/pr.walk;
 // solve T_total = T + k*T_total where k = berriesPerSec*perBerry
 const k=berriesPerSec*perBerry*pr.survActs;const total=T/(1-k);cat.survival=total-T;
 return{profile,cat,total,rows,totals,k,perBerry,mins:total/60,perMilestone:G.map(g=>g.t/(1-k)/60)};
}
const res={};
for(const pf of ['opt','ord','str']){
 const opts=pf==='opt'?{looseStone:true,stumps:6,split:true}:pf==='ord'?{looseStone:false,stumps:2,split:false}:{looseStone:false,stumps:0,split:false};
 res[pf]=run(G,pf,opts);
}
fs.writeFileSync('sim2_out.json',JSON.stringify({G:G.map(g=>({name:g.name,exps:g.exps.map(e=>e.id+':'+e.seconds+'s'),learn:g.learn,crafts:g.acc.crafts,raw:g.acc.raw,wear:g.acc.wear,hits:g.hits})),res,treeS,treeH,stumpS},null,1));
for(const pf in res){const r=res[pf];console.log('\n==',pf,'total min',r.mins.toFixed(1),'berry cost s',r.perBerry.toFixed(1),'survival share',(r.k*100).toFixed(1)+'%');const T=r.total;for(const c in r.cat)console.log(' ',c.padEnd(9),(r.cat[c]/60).toFixed(1).padStart(6),'min',(r.cat[c]/T*100).toFixed(1)+'%');console.log('  cumulative min per milestone',r.perMilestone.map(x=>x.toFixed(0)).join(' / '));console.log('  totals',JSON.stringify(r.totals,(k,v)=>typeof v==='number'?Math.round(v*10)/10:v))}
for(const g of G)console.log(g.name,'| exps',g.exps.length,'| learn',g.learn,'| crafts',g.acc.n,'| craft s',g.acc.sec.toFixed(0),'| raw',JSON.stringify(g.acc.raw),'| wear',JSON.stringify(g.acc.wear));
console.log('treeS',treeS,'treeH',treeH,'stumpS',stumpS);
