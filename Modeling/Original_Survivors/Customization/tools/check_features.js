/* node tools/check_features.js <category> [out.png]  -> validates features/<category>.json and draws every item on both frames */
const fs=require('fs'),path=require('path'),R=path.join(__dirname,'..'),C=require('../compositor.js').Compositor,P=require('./png.js');
const cat=process.argv[2],D=JSON.parse(fs.readFileSync(`${R}/features/${cat}.json`)),err=[],ids=new Set();
const side=['eyes','brows'].includes(cat);
for(const it of D.items){const e=m=>err.push(`${it.id}: ${m}`);if(!/^[a-z0-9-]+$/.test(it.id||''))e('bad id');if(ids.has(it.id))e('duplicate id');ids.add(it.id);if(!it.name)e('no name');
 const test=(s,n)=>{for(const k of side?['rows']:['even','odd']){const r=s[k];if(!Array.isArray(r)||!r.length){e(`${n} needs ${k}`);continue}
  if(r.some(v=>v.length!==r[0].length))e(`${n}.${k} rows differ in length`);if(k==='even'&&r[0].length%2)e(`${n}.even must have even width`);if(k==='odd'&&!(r[0].length%2))e(`${n}.odd must have odd width`);
  if(side&&r[0].length>5)e(`${n} wider than 5`);if(!side&&r[0].length>(k==='odd'?13:10))e(`${n}.${k} too wide`);
  for(const c of r.join(''))if(c!=='.'&&!C.TOKENS[c]&&!(it.tokens&&it.tokens[c]))e(`${n}: unknown token ${c}`)}if(s.y!=null&&!Number.isInteger(s.y))e(`${n}.y must be an integer`)};
 test(it,'rest');for(const s in it.states||{})test(it.states[s],s)}
if(err.length){console.log(err.join('\n'));process.exitCode=1}else console.log(`${cat}: ${D.items.length} items valid`);
const M=JSON.parse(fs.readFileSync(R+'/data/models.json')),fr={M:C.makeFrame('M',M.OriginalM.parts.Body),F:C.makeFrame('F',M.OriginalF.parts.Body)};
const base={eyes:'sheet-eyes',nose:'sheet-nose',mouth:'sheet-mouth',brows:'sheet-brow'},slot={eyes:'eyes',noses:'nose',mouths:'mouth',brows:'brows'};
const lib={eyes:[{id:'sheet-eyes',rows:['WI']}],noses:[{id:'sheet-nose',even:['F..F'],odd:['F.F']}],mouths:[{id:'sheet-mouth',even:['MMMM'],odd:['MMMMM']}],brows:[{id:'sheet-brow',rows:['HHH']}]};
lib[cat]=[...(lib[cat]||[]),...D.items];
const tiles=[];for(const it of D.items)for(const st of [null,...(process.argv[4]==='states'?Object.keys(it.states||{}):[])])for(const k of'MF'){const cfg=Object.assign({age:34,colours:{iris:[70,110,160]}},base);cfg[slot[cat]]=it.id;if(st)cfg.expression=cat==='eyes'?{blink:st}:{mouth:st};const a=C.compose(fr[k],lib,cfg),o={w:23,h:24,data:new Uint8ClampedArray(23*24*4)};for(let y=0;y<24;y++)o.data.set(a.subarray(y*128*4,(y*128+23)*4),y*23*4);tiles.push(P.scale(o,6))}
if(process.argv[3]){P.write(process.argv[3],P.grid(tiles,10));console.log('sheet:',process.argv[3],'(order: item by item, M then F, 10 per row)')}
