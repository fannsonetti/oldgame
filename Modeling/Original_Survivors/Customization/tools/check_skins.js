/* node tools/check_skins.js  Six skins, on every body by the same rules: body follows the choice, neck meets the head, all differ, equal surface contrast on the three body types. */
const assert=require('assert'),S=require('./sheet.js'),{C,lib,models,frames,P}=S,fs=require('fs'),img={};for(const f of fs.readdirSync(__dirname+'/../textures'))if(/^body_/.test(f))img[f]=P.read(__dirname+'/../textures/'+f);
const lum=(d,i)=>(d[i*4]+d[i*4+1]+d[i*4+2])/3,mean=a=>a.reduce((s,v)=>s+v,0)/a.length,sd=a=>{const m=mean(a);return Math.sqrt(mean(a.map(v=>(v-m)**2)))},ids=lib.skins.map(s=>s.id);
assert.equal(ids.length,6);assert.equal(new Set(ids).size,6);
const TONES=[[140,92,60],[214,174,148],[48,33,27]],body=(m,b,t,skin,rgb,age=34)=>C.tintBody(img[t].data,{skin,age,hair:'',beard:'',colours:{skin:rgb}},null,lib,{model:m,part:m.parts.Body,sex:b.slice(-1),tex:t});
const local={},first=[],later=[];let worst=0;
for(const b in models){const m=models[b],sex=b.slice(-1),f=frames[sex],part=m.parts.Body,tex=Object.keys(part.tris).filter(t=>t!=='head'),one={};
 for(const t of tex){let q=performance.now();body(m,b,t,'smooth',TONES[0]);first.push(performance.now()-q);for(const s of ids)body(m,b,t,s,TONES[0]);for(const s of ids){q=performance.now();body(m,b,t,s,[150,100,70]);later.push(performance.now()-q)}}
 const navel=tex.flatMap(t=>m.skinCache[t]).filter(p=>p.mark&&Math.abs(p.p[0])<.02&&p.p[1]<0&&p.p[2]<1.1&&p.p[2]>.8);assert(sex==='M'?navel.length>0&&navel.length<4:!navel.length,b+' navel texels '+navel.length);
 for(const s of ids){let near=0,n=0;one[s]=[];
  for(const t of tex){const d=body(m,b,t,s,TONES[0]),pl=m.skinCache[t];assert(pl.length,t+' has no skin');for(const p of pl)one[s].push(d[p.i*4],d[p.i*4+1],d[p.i*4+2]);
   /* contrast with the neighbours in the texture, leaving the marks out */
   const on=new Map(pl.map(p=>[p.i,p]));for(const p of pl)for(const k of[1,128]){const o=on.get(p.i+k);if(o&&!o.mark&&!p.mark&&Math.hypot(...o.p.map((v,j)=>v-p.p[j]))<.04){near+=Math.abs(lum(d,p.i)-lum(d,p.i+k));n++}}}
  (local[s]??={})[b]=near/n;
  /* neck: mean tone of the last head texels against the first body texels, front, side and back, three tones */
  for(const rgb of TONES){const H=C.compose(f,lib,{skin:s,age:34,colours:{skin:rgb}});for(const[a0,a1]of[[0,60],[60,120],[120,181]]){const h=[],g=[];f.tx.forEach((t,i)=>{if(!t.bleed&&t.c!=='top'&&t.h<.75&&t.th>=a0&&t.th<a1)h.push(lum(H,i))});
    for(const t of tex){const d=body(m,b,t,s,rgb);for(const p of m.skinCache[t])if(p.seam>.75&&p.th>=a0&&p.th<a1)g.push(lum(d,p.i))}if(!g.length||!h.length)continue;const step=Math.abs(mean(h)-mean(g))/mean(h);worst=Math.max(worst,step);if(step>.07)console.log('neck step',b,s,rgb.join(),a0,step.toFixed(3));assert(step<.10,`${b} ${s} neck step ${step}`)}}}
 for(const s of ids)for(const o of ids)if(s<o){const d=mean(one[s].map((v,i)=>Math.abs(v-one[o][i])));assert(d>2.2,`${b}: ${s} and ${o} differ by only ${d.toFixed(2)} levels`)}}
for(const s of ids){const v=Object.values(local[s]);console.log(s.padEnd(10),'texel contrast',Object.entries(local[s]).map(([b,x])=>b+' '+x.toFixed(1)).join('  '));assert(Math.max(...v)-Math.min(...v)<1.6&&Math.max(...v)/Math.min(...v)<1.9,s+' is not the same skin on every body')}
/* the plate used by thumbnails stays flat */
const m=models.TorM,t=Object.keys(m.parts.Body.tris).find(k=>k!=='head'),d=C.tintBody(img[t].data,{skin:'flat'},null,{...lib,skins:[{id:'flat',grain:0,form:0}]},{model:m,part:m.parts.Body,sex:'M',tex:t});assert(m.skinCache[t].every(p=>d[p.i*4]===140&&d[p.i*4+1]===92));
console.log('ok 6 skins x 6 bodies, worst neck step',(worst*100).toFixed(1)+'%, first call max',Math.max(...first).toFixed(0),'ms, recolour mean',mean(later).toFixed(1),'max',Math.max(...later).toFixed(1),'ms');
