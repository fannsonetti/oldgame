const fs=require('fs');
const src=fs.readFileSync('Assets/Primal/Scripts/Gameplay/Inventory.cs','utf8');
const ids=src.match(/enum ItemId\s*\{([\s\S]*?)\}/)[1].replace(/\/\/[^\n]*/g,'').split(',').map(x=>x.trim()).filter(Boolean);
const main=src.match(/static readonly Info\[\] table\s*=\s*\{([\s\S]*?)\n\s*\};/)[1];
const farm=src.match(/static readonly Info\[\] farming\s*=\s*\{([\s\S]*?)\n\s*\};/);
function parse(s){return [...s.matchAll(/new Info\s*\{([\s\S]*?)\}/g)].map(m=>{const v={};for(const k of ['name','kind','about','maxStack','wear']){const a=m[1].match(new RegExp('\\b'+k+'\\s*=\\s*(?:"([^"]*)"|(\\d+)|Wear\\.(\\w+))'));if(a)v[k]=a[1]??a[2]??a[3]}return v})}
const a=parse(main),b=farm?parse(farm[1]):[];const start=ids.indexOf('Wheat');let items={};ids.forEach((id,i)=>{if(id==='None')return;const obj=i< a.length?a[i]:i>=start?b[i-start]:null;items[id]=obj||{};});fs.writeFileSync('docs/wiki/items.js','window.ITEMS = '+JSON.stringify(items)+';');console.log(`IDs ${ids.length-1}; info ${a.length}; farming ${b.length}`);
