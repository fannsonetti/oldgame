/* node tools/extract_originals.js <dir with orig_M.png orig_F.png>
   Splits the two original faces into skin, hair and beard maps (data/maps.json) and exact feature texels (data/exact.json). */
const fs=require('fs'),path=require('path'),R=path.join(__dirname,'..'),C=require('../compositor.js').Compositor,P=require('./png.js'),{AW,AH}=C;
const M=JSON.parse(fs.readFileSync(R+'/data/models.json')),maps={},exact={eyes:{},brows:{},noses:{},mouths:{}};
const D=process.argv[2],r4=v=>Math.round(v*1e4)/1e4;
/* [category, row, first column, last column] */
const CUT={M:[['brows',10,5,17],['eyes',11,4,9],['eyes',11,13,18],['noses',11,10,12],['noses',12,9,13],['noses',13,9,13],['noses',14,9,13],['noses',15,9,13],['mouths',18,9,13]],
 F:[['brows',8,6,9],['brows',8,12,15],['eyes',9,6,9],['eyes',9,12,15],['noses',10,9,12],['noses',11,9,12],['noses',12,9,12],['mouths',14,9,12],['mouths',15,9,12]]};
const LIP=C.BASE.skin.map((v,k)=>v*[.70,.61,.74][k]);
for(const k of'MF'){const f=C.makeFrame(k,M['Original'+k].parts.Body),im=P.read(`${D}/orig_${k}.png`),px=i=>[...im.data.subarray(i*4,i*4+3)],cut={};
 for(const[c,y,a,b]of CUT[k])for(let x=a;x<=b;x++)cut[y*AW+x]=c;
 const skin=Array(AW*AH).fill(null),hair=Array(AW*AH).fill(null),beard=Array(AW*AH).fill(null);
 f.tx.forEach((t,i)=>{if(t.bleed||!im.data[i*4+3])return;const c=px(i),x=i%AW,y=i/AW|0,cat=cut[i];
  if(cat){const dark=c[0]<=0x50,role=cat==='brows'?'hair':cat==='mouths'?'lip':cat==='noses'?'skin':(c[0]>0x88&&c[1]>0x70)?'sclera':(k==='M'?(x===7||x===15):(x===8||x===13))?'iris':'skin';
   const b=role==='lip'?LIP:C.BASE[role];(exact[cat][k]??=[]).push([x,y,role,...c.map((v,j)=>r4(v/b[j]))]);return}
  const rel=b=>c.map((v,j)=>r4(v/b[j]));
  if(c[0]<=0x50){const jaw=k==='M'&&(t.c==='front'?y>=12:t.c!=='top'&&t.c!=='back'&&t.h<2.6&&t.th<84);(jaw?beard:hair)[i]=rel(C.BASE.hair)}else skin[i]=rel(C.BASE.skin)});
 /* fill skin below hair and features from its neighbours, towards an even tone */
 const known=skin.map(Boolean),val=skin.map(v=>v&&v.slice());const even=[.93,.92,.91];
 for(let n=0;n<40;n++)f.tx.forEach((t,i)=>{if(known[i])return;const nb=[1,-1,AW,-AW].map(d=>f.tx[i+d]&&f.tx[i+d].c===t.c&&val[i+d]).filter(Boolean);if(nb.length)val[i]=[0,1,2].map(j=>C.lerp(nb.reduce((a,b)=>a+b[j],0)/nb.length,even[j],.06))});
 f.tx.forEach((t,i)=>{if(!val[i])val[i]=even.slice();if(!known[i]){const g=1+(C.hash(i%AW,i/AW|0,4)-.5)*.11;val[i]=val[i].map(v=>r4(v*g))}});
 /* bleed copies so edges match */
 f.tx.forEach((t,i)=>{if(t.bleed)for(const d of[1,-1,AW,-AW,AW+1,AW-1,1-AW,-1-AW])if(f.tx[i+d]&&!f.tx[i+d].bleed&&f.tx[i+d].c===t.c){for(const m of[hair,beard])if(m[i+d]&&!m[i])m[i]=m[i+d];if(known[i+d])val[i]=val[i+d];break}});
 const pack=a=>({frame:k,data:a.map(v=>v||0)});maps['skin-'+k]=pack(val);maps['hair-'+k]=pack(hair);if(k==='M')maps['beard-M']=pack(beard)}
/* sparse store: [index,r,g,b,...] */
const out={};for(const k in maps)out[k]={frame:maps[k].frame,px:maps[k].data.flatMap((v,i)=>v?[i,...v]:[])};
fs.writeFileSync(R+'/data/maps.json',JSON.stringify(out));fs.writeFileSync(R+'/data/exact.json',JSON.stringify(exact));
console.log(Object.entries(out).map(([k,v])=>k+':'+v.px.length/4).join(' '),Object.entries(exact).map(([c,v])=>c+' '+Object.entries(v).map(([k,a])=>k+a.length)).join(' '));
