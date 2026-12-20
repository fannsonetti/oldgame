/* node tools/check_all.js  Self-check: originals recreated texel for texel, every item valid in every state, aging continuous. */
const assert=require('assert'),fs=require('fs'),S=require('./sheet.js'),{C,E,lib,frames,models,REF}=S;
/* 1 the presets rebuild the two original faces */
for(const s of'MF'){const k='original-'+s.toLowerCase(),cfg={skin:s==='M'?'weathered':'warm',eyes:k,nose:k,mouth:k,brows:k,hair:s==='M'?k:'original-f-short',beard:s==='M'?k:'',age:34},a=C.compose(frames[s],lib,cfg),src=JSON.parse(fs.readFileSync(__dirname+`/../data/original_face_${s}.json`));
 let total=0,worst=0;src.rows.forEach((r,y)=>r.split(' ').forEach((h,x)=>{if(h==='......')return;total++;if(s==='F'&&y===9&&(x===8||x===13))return;/* iris: the user asked for one iris colour in every eye */for(let i=0;i<3;i++){const d=Math.abs(parseInt(h.substr(i*2,2),16)-a[(y*128+x)*4+i]);worst=Math.max(worst,d);if(d>4)console.log('differs',s,x,y,h,a.slice((y*128+x)*4,(y*128+x)*4+3).join())}}));
 console.log('original',s,total,'front texels, worst channel difference',worst);assert(worst<=4)}
/* 2 every item in every expression composes without an unknown token (magenta) */
let n=0;const slot={eyes:'eyes',noses:'nose',mouths:'mouth',brows:'brows',skins:'skin',hair:'hair',beards:'beard'};for(const s of'MF'){const o='original-'+s.toLowerCase(),base={skin:'even',eyes:o,nose:o,mouth:o,brows:o,age:34};
 const test=(cfg,id)=>{const a=C.compose(frames[s],lib,Object.assign({},base,cfg));for(let i=0;i<a.length;i+=4)assert(!(a[i]===255&&a[i+1]===0&&a[i+2]===255),'unknown token in '+id);n++};
 for(const c in slot)for(const it of lib[c]){test({[slot[c]]:it.id},it.id);if(c==='eyes')for(const b of['half','closed'])test({eyes:it.id,expression:{blink:b}},it.id);if(c==='mouths')for(const m of['open','wide','smile'])test({mouth:it.id,expression:{mouth:m}},it.id);if(it.mesh)assert(S.meshes[it.mesh][s]||c==='beards','no mesh '+it.mesh)}
 for(const d of lib.details)test({details:[d.id]},d.id);test({age:90,details:lib.details.map(d=>d.id)},'all')}
/* 2b sclera and iris follow their own colours, and every eye style shows both at full strength */
for(const s of'MF')for(const it of lib.eyes){const a=C.compose(frames[s],lib,{skin:'even',eyes:it.id,age:34,colours:{iris:[1,2,200],sclera:[1,200,2]}});let iris=0,white=0;for(let i=0;i<a.length;i+=4){if(a[i]<4&&a[i+2]>=199)iris++;if(a[i]<4&&a[i+1]>180)white++}assert(iris>1,it.id+' has no recolourable iris');assert(white>1||/^(iris-only)/.test(it.id)||JSON.stringify(it.rows).includes('V'),it.id+' has no sclera')}
/* 3 one year never moves a vertex more than 1 cm or a head texel average by more than 4 levels */
for(const k in models){const s=k.slice(-1);let last,tex;for(let y=20;y<=90;y++){const v=REF.slice();v[5]=y;const p=E.skin(models[k].parts.Body,v,E.pose(models[k],v,s)),t=C.compose(frames[s],lib,{skin:'even',eyes:'original-m',hair:'cropped',age:y});assert(p.every(Number.isFinite));
 if(last){let m=0,d=0;p.forEach((x,i)=>m=Math.max(m,Math.abs(x-last[i])));t.forEach((x,i)=>d+=Math.abs(x-tex[i]));assert(m<.01,`${k} jumps ${m} m at ${y}`);assert(d/t.length<4,`${k} texture jumps ${d/t.length} at ${y}`)}last=p;tex=t}}
console.log('ok',n,'compositions, aging continuous on',Object.keys(models).length,'bodies');
