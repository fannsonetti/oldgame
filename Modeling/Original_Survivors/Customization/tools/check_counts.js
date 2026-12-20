/* node tools/check_counts.js  The agreed library size, unique ids and names, and no shape missing or unused. */
const assert=require('assert'),{lib,meshes}=require('./sheet.js');
const WANT={eyes:15,noses:9,mouths:12,brows:9,skins:6,'details/Complexion':6,'details/Scars':6,'details/Paint':9,'hair/Painted':11,'hair/Modelled':15,'beards/Painted':11,'beards/Modelled':9};
const bad=[];for(const k in WANT){const[c,g]=k.split('/'),n=lib[c].filter(i=>!g||i.group===g).length;console.log(k.padEnd(20),n,n===WANT[k]?'ok':'WANT '+WANT[k]);if(n!==WANT[k])bad.push(k)}
for(const c of['eyes','noses','mouths','brows','skins','details','hair','beards']){const groups=Object.keys(WANT).filter(k=>k.startsWith(c+'/')).map(k=>k.split('/')[1]);
 for(const f of['id','name']){const a=lib[c].map(i=>i[f]);assert.equal(new Set(a).size,a.length,c+' repeats a '+f)}if(groups.length)for(const i of lib[c])assert(groups.includes(i.group),c+' '+i.id+' has group '+i.group)}
const used=new Set([...lib.hair,...lib.beards].map(i=>i.mesh).filter(Boolean));for(const m of used)assert(meshes[m]&&meshes[m].M&&meshes[m].F,'shape missing: '+m);for(const m in meshes)assert(used.has(m),'unused shape: '+m);
for(const i of[...lib.hair,...lib.beards])assert.equal(!!i.mesh,i.group==='Modelled',i.id+': group and mesh disagree');
assert(!bad.length,'wrong counts: '+bad);console.log('counts ok, total',Object.values(WANT).reduce((a,b)=>a+b));
