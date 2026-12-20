/* one-off: merge the six workspaces, taking only what each agent owns (CONTRACT.md) */
const fs=require('fs'),R=__dirname+'/../',J=f=>JSON.parse(fs.readFileSync(f)),W=(a,f)=>`${__dirname}/${a}/${f}`,base=R+'../../Backups/Customization_2026-12-20_before_expansion/';
const items=(a,c)=>J(W(a,`features/${c}.json`)).items,write=(f,c,l)=>fs.writeFileSync(f,`{"category":"${c}","items":[\n${l.map(i=>' '+JSON.stringify(i)).join(',\n')}\n]}\n`);
const next={};for(const c of['eyes','noses','mouths','brows'])next[c]=items('features',c);next.skins=items('skins','skins');next.details=items('details','details');
const G=(l,g)=>l.filter(i=>i.group===g);next.hair=[...G(items('details','hair'),'Painted'),...G(items('hair','hair'),'Modelled')];next.beards=[...G(items('beards','beards'),'Painted'),...G(items('beardmesh','beards'),'Modelled')];
const order={details:['Complexion','Scars','Paint']};next.details.sort((a,b)=>order.details.indexOf(a.group)-order.details.indexOf(b.group));
for(const c in next){const old=J(`${base}features/${c}.json`).items,ar=J(`${base}archive/${c}.json`),al=Array.isArray(ar)?ar:ar.items,ids=new Set(next[c].map(i=>i.id)),drop=old.filter(i=>!ids.has(i.id));
 write(`${R}features/${c}.json`,c,next[c]);write(`${R}archive/${c}.json`,c,[...al.filter(i=>!ids.has(i.id)),...drop.map(i=>({...i,rejected:{reason:'Replaced in the 2026-12-20 expansion'}}))]);
 console.log(c,next[c].length,'| new or restored:',next[c].filter(i=>!old.some(o=>o.id===i.id)).map(i=>i.id).join(' ')||'-','| dropped:',drop.map(i=>i.id).join(' ')||'-')}
const H=J(W('hair','data/hair_meshes.json')),B=J(W('beardmesh','data/hair_meshes.json')),out={},beard=k=>/^(beard|moustache)-/.test(k);
for(const i of next.hair)if(i.mesh)out[i.mesh]=H[i.mesh];for(const i of next.beards)if(i.mesh)out[i.mesh]=B[i.mesh];
fs.writeFileSync(R+'data/hair_meshes.json',JSON.stringify(out));
const oldM=J(base+'data/hair_meshes.json'),am=J(base+'archive/hair_meshes.json');for(const k in oldM)if(!out[k])am[k]=oldM[k];for(const k in am)if(out[k])delete am[k];fs.writeFileSync(R+'archive/hair_meshes.json',JSON.stringify(am));
for(const f of['data/anatomy.json','compositor.js','tools/check_skins.js','tools/build_anatomy.js','tools/skin_sheet.js'])if(fs.existsSync(W('skins',f)))fs.copyFileSync(W('skins',f),R+f);
