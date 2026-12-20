/* Shared pixel compositor for survivor heads. Pure functions, no DOM: used by the viewer, the Blender bake and the checks.
   Atlas 128x64, nearest filtering. Two head frames (M, F) share every feature definition at native texel density.
   Full format description: FORMAT.md */
(function(root){
const AW=128,AH=64;
const CHARTS={front:[0,0,23,24],right:[23,0,24,24],left:[47,0,24,24],back:[71,0,23,24],top:[0,24,23,23]};
const TILES={strand:[64,24,32,40],curl:[96,24,16,40],braid:[112,24,16,40]};
/* rows/columns of the front chart. eyeInner = texels between the centre line and the inner column of an eye. */
const FRAMES={
 M:{d:79,   odd:true, cx:11,ztop:1.810126582,eye:11,brow:10,nose:15,mouth:18,chin:23,hair:7,eyeInner:3,yc:-.026,hw:.137,hd:.159,zmin:1.51,  zmax:1.80},
 F:{d:73.5,odd:false,cx:11,ztop:1.629523810,eye:9, brow:8, nose:12,mouth:14,chin:17,hair:5,eyeInner:2,yc:.001, hw:.102,hd:.111,zmin:1.3887,zmax:1.62}};
/* token = [role, r, g, b]: the role colour multiplied per channel, so every pixel follows its palette */
const TOKENS={
 A:['skin',1.30,1.30,1.28],B:['skin',1.15,1.15,1.13],C:['skin',1,1,1],D:['skin',.89,.87,.85],E:['skin',.77,.74,.73],F:['skin',.62,.57,.56],G:['skin',.44,.40,.42],
 I:['iris',1,1,1],
 W:['sclera',1,1,1],V:['sclera',.76,.72,.70],P:['lash',1,1,1],
 M:['lip',1,1,1],N:['lip',1.25,1.22,1.2],m:['lip',.68,.62,.62],K:['cavity',1,1,1],T:['tongue',1,1,1],t:['teeth',1,1,1],u:['teeth',.74,.72,.7],
 H:['hair',1,1,1],h:['hair',.74,.74,.76],j:['hair',1.35,1.3,1.3],X:['paint',1,1,1],x:['paint',.74,.74,.74]};
const BASE={skin:[140,92,60],iris:[36,28,20],sclera:[148,132,100],lash:[20,12,8],lip:[100,56,48],cavity:[38,14,12],tongue:[136,62,54],teeth:[190,176,142],hair:[52,36,22],paint:[122,44,30]};
const clamp=(v,a=0,b=1)=>v<a?a:v>b?b:v, lerp=(a,b,t)=>a+(b-a)*t, smooth=(a,b,v)=>{v=clamp((v-a)/(b-a));return v*v*(3-2*v)};
const hash=(x,y,s=0)=>{let n=Math.imul(x+1,374761393)^Math.imul(y+1,668265263)^Math.imul(s+1,2147483647);n=Math.imul(n^(n>>>13),1274126177);return((n^(n>>>16))>>>0)/4294967296};
const line=(L,x)=>{if(x<=L[0][0])return L[0][1];for(let i=1;i<L.length;i++)if(x<=L[i][0])return lerp(L[i-1][1],L[i][1],(x-L[i-1][0])/(L[i][0]-L[i-1][0]));return L[L.length-1][1]};

/* Rasterise the head UVs once: each covered texel learns its 3D place, azimuth (0 front, 180 back) and face height
   (0 chin, 1 mouth, 2 nose tip, 3 eyes, 4 hairline, 5 crown), so patterns fit both frames without stretching pixels. */
function makeFrame(key,part){
 const f=Object.assign({key},FRAMES[key]),tx=Array(AW*AH);
 const chartOf=(x,y)=>{for(const c in CHARTS){const[a,b,w,h]=CHARTS[c];if(x>=a&&x<a+w&&y>=b&&y<b+h)return c}};
 const zr=r=>f.ztop-(r+.5)/f.d, ht=[[f.zmin,0],[zr(f.mouth),1],[zr(f.nose),2],[zr(f.eye),3],[zr(f.hair),4],[f.zmax,5]];
 for(const t of part.tris.head){
  const p=[0,1,2].map(k=>part.base.slice(t[k]*3,t[k]*3+3)),u=[0,1,2].map(k=>[t[3+2*k]*AW,(1-t[4+2*k])*AH]);
  const c=chartOf((u[0][0]+u[1][0]+u[2][0])/3,(u[0][1]+u[1][1]+u[2][1])/3);
  const e=u[1][0]-u[0][0],g=u[1][1]-u[0][1],a=u[2][0]-u[0][0],b=u[2][1]-u[0][1],det=e*b-a*g;if(Math.abs(det)<1e-9)continue;
  const xs=u.map(v=>v[0]),ys=u.map(v=>v[1]);
  for(let y=Math.floor(Math.min(...ys));y<=Math.max(...ys);y++)for(let x=Math.floor(Math.min(...xs));x<=Math.max(...xs);x++)
   for(let s=0;s<25;s++){const sx=.1+.2*(s%5),sy=.1+.2*(s/5|0),X=x+sx-u[0][0],Y=y+sy-u[0][1],B=(X*b-a*Y)/det,G=(e*Y-X*g)/det;
    if(B<0||G<0||B+G>1)continue;const d=Math.hypot(sx-.5,sy-.5),i=y*AW+x;if(tx[i]&&tx[i].d<=d)continue;
    tx[i]={d,c,p:[0,1,2].map(k=>(1-B-G)*p[0][k]+B*p[1][k]+G*p[2][k])}}
 }
 /* one texel of bleed so nearest sampling never meets an empty texel at a chart edge */
 const edge=[];tx.forEach((t,i)=>{for(const n of[1,-1,AW,-AW,AW+1,AW-1,1-AW,-1-AW])if(i+n>=0&&!tx[i+n])edge.push([i+n,t])});
 for(const[i,t]of edge)if(!tx[i]&&i<AW*AH&&chartOf(i%AW,i/AW|0)===t.c)tx[i]=Object.assign({},t,{bleed:true});
 tx.forEach(t=>{const nx=t.p[0]/f.hw,ny=(t.p[1]-f.yc)/f.hd;t.nx=nx;t.ny=ny;t.th=Math.atan2(Math.abs(nx),-ny)*180/Math.PI;t.side=nx<0?-1:1;t.h=line(ht,t.p[2])});
 f.tx=tx;return f}

/* nearest matching texel of another frame, used for full-head maps taken from an original */
function remap(from,to){const m=new Int32Array(AW*AH).fill(-1),src=[];from.tx.forEach((t,i)=>{if(!t.bleed)src.push([i,t])});
 to.tx.forEach((t,i)=>{let b=1e9;for(const[j,s]of src){const d=(s.nx-t.nx)**2+(s.ny-t.ny)**2+(.5*(s.h-t.h))**2+(s.c===t.c?0:.2);if(d<b){b=d;m[i]=j}}});return m}

/* ---------- pigment ---------- */
const GREY={hair:0,brow:8,beard:-5}; // years after the scalp
const greyness=(age,kind='hair')=>smooth(40,86,age-GREY[kind]);
function hairColour(base,f,x,y,age,kind='hair'){
 const g=greyness(age,kind),w=clamp((g*1.45-hash(x,y,7)*.95)/.42),white=smooth(62,92,age-GREY[kind]);
 const lum=(f[0]+f[1]+f[2])/3,v=lerp(1,lum,.42);
 return[0,1,2].map(k=>lerp(base[k]*f[k],lerp([138,132,124][k],[206,201,191][k],white)*v,w))}
function ageSkin(c,age){const t=smooth(48,90,age),l=(c[0]+c[1]+c[2])/3;return c.map((v,k)=>lerp(v,lerp(l,v,.82)*[1.02,.99,1][k],t*.75))}
function palette(cfg){const r={};for(const k in BASE)r[k]=(cfg.colours&&cfg.colours[k])||BASE[k];
 if(!(cfg.colours&&cfg.colours.lip))r.lip=r.skin.map((v,k)=>v*[.70,.61,.74][k]);r.skin=ageSkin(r.skin,cfg.age||34);r.sclera=r.sclera.map((v,k)=>v*lerp(1,[.95,.92,.84][k],smooth(60,90,cfg.age||34)));return r}

/* ---------- sprites ---------- */
/* side layer: rows are drawn as seen on the viewer's left, last column nearest the nose, mirrored for the other side.
   centre layer: {even:rows, odd:rows}; even heads (F) have two centre columns, odd heads (M) have one. */
function eachPixel(f,L,fn,off={}){
 const row0=f[L.anchor]+(L.y||0)+(off.dy||0);
 if(L.even||L.odd){const rows=f.odd?(L.odd||L.even):(L.even||L.odd);rows.forEach((r,j)=>{const x0=f.cx-(r.length>>1);for(let i=0;i<r.length;i++)if(r[i]!=='.')fn(x0+i,row0+j,r[i])});return}
 const q0=((typeof L.q==='object'?L.q[f.key]:L.q)??(L.anchor==='eye'||L.anchor==='brow'?f.eyeInner:0))+(off.gap||0);
 L.rows.forEach((r,j)=>{for(let i=0;i<r.length;i++){if(r[i]==='.')continue;const q=q0+r.length-1-i;
  if(L.side!=='R')fn(f.cx-(f.odd?0:1)-q,row0+j,r[i]);if(L.side!=='L'&&!(f.odd&&q===0&&L.side!=='R'))fn(f.cx+q,row0+j,r[i])}})}
const ANCHOR={eyes:'eye',brows:'brow',noses:'nose',mouths:'mouth'};
function layersOf(cat,item,state){const s=state&&item.states&&item.states[state]||item;return s.layers||[Object.assign({anchor:ANCHOR[cat]},s)]}
/* closed or half eye for any design without its own: lid in shaded skin, lash line on its lowest row */
function lid(rows,half){const last=rows.length-1,n=half?Math.max(1,rows.length>>1):rows.length;
 return rows.map((r,j)=>r.replace(/[^.]/g,c=>'ABCDEFG'.includes(c)&&j!==last?c:j>=n?c:half?'E':j===last?'G':'D'))}

function compose(f,lib,cfg){
 const out=new Uint8ClampedArray(AW*AH*4),age=cfg.age||34,R=palette(cfg),o=cfg.offsets||{};
 const put=(i,c,a=1)=>{i*=4;for(let k=0;k<3;k++)out[i+k]=a>=1?c[k]:lerp(out[i+k],c[k],a);out[i+3]=255};
 const get=(cat,id)=>(lib[cat]||[]).find(v=>v.id===id);
 const colour=(tok,item,x,y,kind)=>{const t=item.tokens&&item.tokens[tok]||TOKENS[tok];if(!t)return[255,0,255];const F=t.slice(1);
  return t[0]==='hair'?hairColour(R.hair,F,x,y,age,kind):t[0]==='fixed'?F:R[t[0]].map((v,k)=>v*F[k])};
 const visible=(x,y)=>{const[a,b,w,h]=CHARTS.front;return x>=a&&x<a+w&&y>=b&&y<b+h&&f.tx[y*AW+x]};
 const stamp=(cat,item,state,off,kind,alpha)=>{
  /* exact: the untouched texels of an original face, used on the head it came from. Its texels on the eye row go under the eyes (off.under) */
  if(item.exact&&item.exact[f.key]&&!(state&&item.states&&item.states[state])){for(let[x,y,role,...F]of item.exact[f.key]){
   if(cat==='brows'&&(y>=f.eye)!==!!off.under)continue;
   const X=x+(off.gap||0)*(x===f.cx&&f.odd?0:x<f.cx?-1:1),Y=y+(off.dy||0);if(visible(X,Y))put(Y*AW+X,role==='hair'?hairColour(R.hair,F,X,Y,age,kind):R[role].map((v,k)=>v*F[k]),alpha)}return}
  if(off.under)return;
  for(const L of layersOf(cat,item,state))eachPixel(f,L,(x,y,t)=>{if(visible(x,y))put(y*AW+x,colour(t,item,x,y,kind),alpha*(L.alpha??1))},off)};
 const rawAt=(map,i)=>{let j=i;if(map.frame!==f.key){const m=f.maps&&f.maps[map.frame];if(!m)return null;j=m[i]}return map.data[j]};
 /* 1 skin */
 const shade=get('skins',cfg.skin)||{},deep=depth(palette(Object.assign({},cfg,{age:34})).skin);
 f.tx.forEach((t,i)=>{const x=i%AW,y=i/AW|0;let c=[1,1,1],raw=shade.map&&rawAt(lib.maps[shade.map],i);
  if(raw)c=raw;else if(shade.surface)c=skinAt(shade,headForm(t),t.th<62&&t.h>1.5&&t.h<2.7&&Math.abs(t.nx)>.3?1:t.th<62&&t.h>1.9&&t.h<2.4&&Math.abs(t.nx)<.12?.8:0,t.p,x,y,.68,1-smooth(.4,1.1,t.h));else{const n=(hash(x,y,1)-.5)*2*(shade.grain??.05),u=1+n+(shade.form??1)*((t.h>3?.05:0)-(t.th>55?.06:0)-(t.h<.6?.06:0));c=[u,u*.995,u*.99]}
  put(i,R.skin.map((v,k)=>v*(deep===1?c[k]:Math.pow(c[k],deep))))});
 /* 2 age: each mark fades in over its own years */
 for(const m of lib.aging||[]){const a=smooth(m.age[0],m.age[1],age)*(m.strength??1);if(a<=0)continue;
  if(m.spots)f.tx.forEach((t,i)=>{const x=i%AW,y=i/AW|0,n=hash(x,y,m.seed||3);if(n<m.spots)put(i,R.skin.map((v,k)=>v*[.72,.64,.60][k]),a*(1-.5*n/m.spots))});
  else stamp('aging',m,null,{},'brow',a)}
 /* 3 details, texture beard, mouth, nose, eyes, brows, texture hair */
 const marks=over=>{for(const id of cfg.details||[]){const d=get('details',id);if(!d||!!d.over!==over)continue;if(d.scatter)f.tx.forEach((t,i)=>{const s=d.scatter,x=i%AW,y=i/AW|0;if(t.h>s.h[0]&&t.h<s.h[1]&&t.th<s.th&&hash(x,y,s.seed)<s.amount)put(i,colour(s.token,d,x,y),s.alpha??1)});else stamp('details',d,null,{},'brow',1)}};marks(false);
 const pelt=(item,kind)=>{if(item&&item.cover)for(const C of[].concat(item.cover))f.tx.forEach((t,i)=>{const x=i%AW,y=i/AW|0;let F,a=1;
   if(C.map){const r=rawAt(lib.maps[C.map],i);if(!r)return;F=r}
   else{const jag=(hash(Math.round(t.nx*9)+20,Math.round(t.ny*9)+20,C.seed||2)-.5)*(C.jag??.35);
    const inside=C.areas.some(A=>{const s=A.side&&A.side!==t.side;if(s||(A.nx&&(Math.abs(t.nx)<A.nx[0]||Math.abs(t.nx)>A.nx[1]))||t.th<(A.th?.[0]??0)||t.th>(A.th?.[1]??180))return false;
      const top=A.top?line(A.top,t.th):9,bot=A.bottom?line(A.bottom,t.th):-9;return t.h+jag>=bot&&t.h+jag*(A.top?1:0)<=top});
    if(!inside||(C.skip||[]).some(A=>(!A.side||A.side===t.side)&&Math.abs(t.nx)>=A.nx[0]&&Math.abs(t.nx)<=A.nx[1]&&t.h>=(A.h?.[0]??-9)&&t.h<=(A.h?.[1]??9)&&t.ny>=(A.ny?.[0]??-9)&&t.ny<=(A.ny?.[1]??9)))return;
    if(C.density&&hash(x,y,11)>C.density)return;a=C.alpha??1;
     if(C.tile){const r=C.tile[(y+(C.tileY||0))%C.tile.length],k=r[x%r.length];if(k==='.')return;const T=(item.tokens&&item.tokens[k])||TOKENS[k];if(!T)throw new Error('unknown tile token '+k+' in '+item.id);F=T.slice(1)}
     else F=pattern(C.pattern||'strand',x,y,t)}
   put(i,hairColour(R.hair,F,x,y,age,kind),a)});
  if(item&&item.layers)stamp('pelt',item,null,{},kind,1)}; // exact texels on top of the cover: silhouettes the area curves cannot hold
 const ex=cfg.expression||{};
 pelt(get('beards',cfg.beard),'beard');
 const mouth=get('mouths',cfg.mouth),nose=get('noses',cfg.nose),eyes=get('eyes',cfg.eyes),brows=get('brows',cfg.brows);
 if(mouth)stamp('mouths',mouth,ex.mouth,{dy:o.mouthY},'beard',1);
 if(nose)stamp('noses',nose,null,{dy:o.noseY},'brow',1);
 const eo={dy:o.eyeY,gap:o.eyeGap};
 const bo={dy:(o.eyeY||0)+(o.browY||0),gap:o.eyeGap};
 if(brows)stamp('brows',brows,null,{...bo,under:true},'brow',1);
 if(eyes){const st=ex.blink;if(st&&st!=='open'&&!(eyes.states&&eyes.states[st]))for(const L of layersOf('eyes',eyes))stamp('eyes',Object.assign({},eyes,{layers:[L.rows?Object.assign({},L,{rows:lid(L.rows,st==='half')}):L]}),null,eo,'brow',1);else stamp('eyes',eyes,st,eo,'brow',1)}
 if(brows)stamp('brows',brows,ex.brows,bo,'brow',1);
 marks(true); // scars that cross the nose or brow
 pelt(get('hair',cfg.hair),'hair');
 /* 4 hair tiles: modelled hair and beards read the same pigment in the same atlas */
 for(const k in TILES){const[a,b,w,h]=TILES[k];for(let y=0;y<h;y++)for(let x=0;x<w;x++)put((b+y)*AW+a+x,hairColour(R.hair,pattern(k,x,y),a+x,b+y,age,'hair'))}
 /* the original female hair shell keeps its own texels in the free area beside the top chart */
 if(lib.drape)for(const k in lib.drape)put(+k,hairColour(R.hair,lib.drape[k],k%AW,k/AW|0,age,'hair'));
 return out}

/* reusable hair grain, as multipliers on the pigment */
function pattern(k,x,y,t){const n=hash(x,y,5),v=(s)=>[s,s*.97,s*.92];
 if(k==='curl'){const c=(x+2*(y>>1))%4;return v(c===0?.72:c===2?1.3:.92+.2*n)}
 if(k==='braid'){const c=(x+(x>>2&1?y:-y)+400)%4;return v(x%8===7?.6:c===0?.74:c===2?1.32:1.05)}
 if(k==='rows'&&t){const c=(t.c==='left'||t.c==='right'?y:x)%3===0;return v(c?.5:.98+.22*n)}
 if(k==='fuzz')return v(.88+.3*n);
 const s=hash(x,(y+Math.floor(hash(x,0,9)*9))/5|0,6);return v(.82+.42*s+.16*(n-.5))} // strand: short vertical runs

/* approved body textures keep every texel; only their tone follows the palette */
/* texels of hair painted on the neck of a body texture: they follow the chosen hair or beard, or turn to skin */
function neckHair(part,names,tex){const r={};const N=names.indexOf('Neck'),near=v=>{const w=part.weights[v];for(let j=0;j<w.length;j+=2)if(w[j]===N||w[j]===N+1)return true};
 for(const k in part.tris){if(k==='head')continue;const im=tex[k],m=new Map();for(const t of part.tris[k]){if(![0,1,2].some(i=>near(t[i])))continue;const u=[0,1,2].map(i=>[t[3+2*i]*128,(1-t[4+2*i])*128]),y3=(part.base[t[0]*3+1]+part.base[t[1]*3+1]+part.base[t[2]*3+1])/3;
  const x0=Math.floor(Math.min(...u.map(a=>a[0])))-1,x1=Math.max(...u.map(a=>a[0]))+1,y0=Math.floor(Math.min(...u.map(a=>a[1])))-1,y1=Math.max(...u.map(a=>a[1]))+1,det=(u[1][0]-u[0][0])*(u[2][1]-u[0][1])-(u[2][0]-u[0][0])*(u[1][1]-u[0][1]);if(!det)continue;
  for(let y=Math.max(0,y0);y<=Math.min(127,y1);y++)for(let x=Math.max(0,x0);x<=Math.min(127,x1);x++){const X=x+.5-u[0][0],Y=y+.5-u[0][1],B=(X*(u[2][1]-u[0][1])-(u[2][0]-u[0][0])*Y)/det,G=((u[1][0]-u[0][0])*Y-X*(u[1][1]-u[0][1]))/det;if(B<-.25||G<-.25||B+G>1.25)continue;const i=y*128+x,d=im.data;if(d[i*4]<=0x50&&!m.has(i))m.set(i,[y3<-.02?'beard':'hair',d[i*4]/BASE.hair[0],d[i*4+1]/BASE.hair[1],d[i*4+2]/BASE.hair[2]])}}
  if(m.size)r[k]=m}return r}
/* ---------- skin: one set of rules for the head and every body ----------
   broad shading (anatomy, scaled by the skin's `form`) x marks (nipples, navel, nails) x surface (the skin's own structure).
   Everything is a multiplier placed by 3D rest position, so it never depends on the UV layout or on the texture a body shipped with. */
const hash3=(x,y,z,s)=>hash(x+z*1013,y-z*577,s), near=(v,c,w)=>clamp(1.5-Math.abs(v-c)/w), tint=(v,red=0)=>[v+red*.5,v-Math.max(0,1-v)*.10-red*.35,v-Math.max(0,1-v)*.16-red*.3];
function cloud(p,size,s){const q=p.map(v=>v/size+40),i=q.map(Math.floor),f=q.map((v,k)=>{v-=i[k];return v*v*(3-2*v)});let r=0;
 for(let k=0;k<8;k++)r+=hash3(i[0]+(k&1),i[1]+(k>>1&1),i[2]+(k>>2),s)*(k&1?f[0]:1-f[0])*(k&2?f[1]:1-f[1])*(k&4?f[2]:1-f[2]);return r}
/* distance to the nearest edge between irregular cells, and the cell's own random value */
function cells(p,size,s){const q=[p[0]/size+40,p[1]/size+40,p[2]/size*1.35+40],i=q.map(Math.floor);let a=9,b=9,id=0;
 for(let x=-1;x<2;x++)for(let y=-1;y<2;y++)for(let z=-1;z<2;z++){const X=i[0]+x,Y=i[1]+y,Z=i[2]+z,d=Math.hypot(X+hash3(X,Y,Z,s)-q[0],Y+hash3(X,Y,Z,s+1)-q[1],Z+hash3(X,Y,Z,s+2)-q[2]);if(d<a){b=a;a=d;id=hash3(X,Y,Z,s+3)}else if(d<b)b=d}return[(b-a)*size,id]}
/* p: place in metres, x y: texel, k: head features are smaller, as its texels are */
const SURFACE={
 checker:(p,x,y,k)=>{const n=hash(x,y,31),c=cloud(p,.07*k,32),worn=c>.47,d=(x+y&1)&&n<(worn?.9:.06);return d?tint(.905+.04*n,.02):tint((worn?1.02:1.01)+.05*(n-.5),worn?.025:0)},
 warm:(p,x,y,k)=>{const b=hash((x+(y>>1&1))>>1,y>>1,41),n=hash(x,y,42);return tint(1+(b-.5)*.15+(n-.5)*.03,b>.62?.075:b<.2?.03:0)},
 creased:(p,x,y,k)=>{const[e,id]=cells(p,.135*k,51),n=hash(x,y,54);return e<.0135*k&&n>.3?tint(.85+.05*n,.005):tint(1.02+(id-.5)*.06+(n-.5)*.06)},
 patches:(p,x,y,k)=>{const c=.68*cloud(p,.115*k,61)+.32*cloud(p,.045*k,62)+(hash(x,y,63)-.5)*.07;return c<.41?tint(.86,.015):c<.50?tint(.94,.01):c>.61?tint(1.09,-.01):tint(1.02)},
 planes:(p,x,y)=>tint(1+(hash(x,y,71)-.5)*.03),
 soft:()=>[1,1,1]};
/* broad shading of the head, the same terms every skin shares; h and th as in makeFrame */
function headForm(t){const a=Math.abs(t.nx),front=t.th<62;
 return(t.h>3.4?.05:0)-(t.th>55?.06:0)-(t.h<(t.th>55?.85:.6)?.06:0)+(front&&t.h>1.9&&t.h<2.8&&a>.42&&a<.78?.06:0)-(front&&t.h>.7&&t.h<1.8&&a>.48?.07:0)-(front&&t.h>2.8&&t.h<3.5&&a>.12&&a<.7?.05:0)+(front&&t.h>3.6&&a<.4?.04:0)+(a<.12&&front&&t.h>2&&t.h<3?.05:0)}
const formed=(sk,v)=>{v*=sk.form??1;if(sk.steps)v=Math.round(v/sk.steps)*sk.steps;return 1+v};
/* multiplier of one texel; calm = the structure fades at the neck joint, where head and body texels meet; red = blood near the surface (joints, cheeks, hands), for skins that show it */
function skinAt(sk,v,red,p,x,y,k,calm){const u=tint(formed(sk,v),red*(sk.flush??.4)*.11),s=(SURFACE[sk.surface]||(()=>tint(1+(hash(x,y,1)-.5)*2*(sk.grain??.05))))(p,x,y,k);return u.map((c,i)=>c*lerp(s[i],1,calm*.65))}
/* pigment decides how far a multiplier shows: a little less on pale skin, more on dark, unchanged on the original tone */
const depth=R=>line([[34,1.3],[97.4,1],[180,.8]],(R[0]+R[1]+R[2])/3);

/* broad shading, redness and marks of one place on a body. J: joints, L: landmarks of this body, g: region, n: normal */
function anatomy(p,n,g,J,L,sex){const[x,y,z]=p,a=Math.abs(x),M=sex==='M',u=M?1:.87,front=clamp(-n[1]*2.5),back=clamp(n[1]*2.5);let v=n[2]>0?.06*n[2]:.09*n[2],red=0,mark=null;
 const dist=(q,s)=>Math.hypot(s*x-q[0],y-q[1],z-q[2]);
 if(g==='torso'||g==='neck'){
  const top=J.Neck[2],nz=L.nipple[1],nav=L.navel,c=top-.03*u+a*.12;
  v+=front*(-.09*near(z,c,.013)*(a>.02*u&&a<.17*u)+.05*near(z,c+.026,.012)*(a>.03*u&&a<.17*u)-.07*near(a,0,.012)*(z>nz-.05&&z<top-.04));
  if(M)v+=front*(-.14*near(z,nz-.035+Math.max(0,a-.08)*.5,.020)*(a<.17)+.045*near(z,nz+.06,.04)*(a>.03&&a<.15));
  const r=(nz-.05-nav)/3;if(z>nav-.06&&z<nz-.05)v-=front*((M?.08:.05)*near(a,0,.012)+(M?.06:.03)*near(a,.085*u,.013)+(M?.07*(a<.085)*(near(z,nav+r,.012)+near(z,nav+2*r,.012)):0));
  v+=back*(-.10*near(a,0,.018)*(z<top-.04)-.08*near(z,J.Chest[2]+.075*u-Math.abs(a-.09*u)*.5,.014)*(a>.035&&a<.16*u)+.04*near(a,.07*u,.03)*(z>J.Spine[2]-.08&&z<J.Chest[2]+.05));
  if(M&&front>.3){const d=Math.hypot(x,z-nav),q=Math.hypot(a-L.nipple[0],z-nz);if(d<.0145)mark=[.56,.52,.52];else if(q<.0145)mark=[.66,.57,.56];else if(q<.027)mark=[.90,.84,.83]}}
 else if(g==='arm'){const s=x<0?-1:1,S=J.UpperArm,E=J.LowerArm,W=J.Hand,t=(A,B)=>{const d=B.map((q,i)=>q-A[i]),l=Math.hypot(...d);return((s*x-A[0])*d[0]+(y-A[1])*d[1]+(z-A[2])*d[2])/l},e=t(E,W),b=t(S,E);
  if(e<.04){v+=.05*near(b,.03*u,.05)-.07*near(b,.135*u,.014)+front*.05*near(e,-.09*u,.03)-back*.05*near(e,-.10*u,.02)}
  v-=back*.10*near(e,0,.026)+front*.09*near(e,.004,.012)+.05*near(e,.14*u,.02)*back;v+=front*.04*near(e,.06*u,.03);red+=back*near(e,0,.03)}
 else if(g==='hand'){const s=x<0?-1:1,out=(n[0]*s+n[2])*.707;if(out<-.25){v=.09;red=.5}else{const d=Math.min(...J.knuckles.map(q=>dist(q,s)));if(d<.02){v-=.06;red=1}if(out>.35&&Math.min(...J.tips.map(q=>dist(q,s)))<.0125)mark=[1.20,1.17,1.16]}}
 else if(g==='leg'){const k=J.LowerLeg[2],d=z-k,inner=Math.abs(a-J.LowerLeg[0]);v+=front*(.05*near(d,0,.022)*(inner<.04)-.09*near(d,-.052*u,.016)*(inner<.05)-.05*near(d,.05*u,.014)*(inner<.05)+.04*near(a,J.LowerLeg[0]+.01,.012)*(d<-.09*u))+back*(-.11*near(d,0,.013)+.06*near(d,-.11*u,.05)-.06*near(d,-.215*u,.016));red+=front*near(d,0,.03);v-=.06*near(z,J.Foot[2]+.012,.012)}
 else{if(n[2]<-.6){v=.09;red=.5}else{if(y<J.toe+.05){red=.8;v-=.04*near(y,J.toe+.045,.01)}if(n[2]>.35&&y<J.toe+.022)mark=[1.18,1.15,1.14]}}
 return{v,red,mark}}
const RANK={torso:0,neck:0,arm:1,leg:1,hand:2,foot:2}; // who owns a texel used in two places
/* every texel the body's skin uses, with its place and shading. Where far places share a texel they get the average shading, except that limbs give way to the torso, and hands and feet to both; the place in view decides the rest */
function bodyPlaces(ctx,lib){const{model:m,part,sex,tex}=ctx,L=lib.anatomy.bodies[m.id+sex],J={},at=n=>m.bones[m.names.indexOf(n)][2],R=m.names.some(n=>n==='Hand.R')&&at('Hand.R')[0]>0?'.R':'.L';
 for(const n of['Hips','Spine','Chest','Neck'])J[n]=at(n);for(const n of['UpperArm','LowerArm','Hand','UpperLeg','LowerLeg','Foot','Toes'])J[n]=at(n+R);
 J.tips=m.names.filter(n=>/(End|ThumbTip)\./.test(n)&&n.endsWith(R)).map(at);J.knuckles=m.names.filter(n=>/Base\./.test(n)&&n.endsWith(R)).map(at);
 const vs=m.vertexSkin??=(()=>{const N=new Map(),key=i=>part.base.slice(3*i,3*i+3).map(v=>Math.round(v*2e3)).join(),nor=[];let toe=9;
  for(const k in part.tris)for(const t of part.tris[k]){const P=[0,1,2].map(i=>part.base.slice(t[i]*3,t[i]*3+3)),a=P[1].map((v,i)=>v-P[0][i]),b=P[2].map((v,i)=>v-P[0][i]),c=[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]];for(let i=0;i<3;i++){const q=key(t[i]),o=N.get(q)||[0,0,0];N.set(q,o.map((v,j)=>v+c[j]))}}
  part.weights.forEach((w,i)=>{const n=N.get(key(i))||[0,0,1],l=Math.hypot(...n)||1;nor.push(n.map(v=>v/l));if(part.base[3*i+2]<.08)toe=Math.min(toe,part.base[3*i+1])});return{nor,toe}})();J.toe=vs.toe;
 const region=n=>/^(Finger|Index|Middle|Ring|Little|Thumb|Hand)/.test(n)?'hand':/^(Upper|Lower)Arm|^Shoulder/.test(n)?'arm':/Leg/.test(n)?'leg':/Foot|Toe/.test(n)?'foot':n==='Neck'||n==='Head'?'neck':'torso';
 const span=n=>{const s=m.parts[n];if(!s)return[9,9];let a=9,b=-9;for(let i=2;i<s.base.length;i+=3){a=Math.min(a,s.base[i]);b=Math.max(b,s.base[i])}return[a,b]},[k0,k1]=span('Skirt'),[t0,t1]=span('Top'),cells=new Map();
 for(const t of part.tris[tex]||[]){const P=[0,1,2].map(i=>part.base.slice(t[i]*3,t[i]*3+3)),N=[0,1,2].map(i=>vs.nor[t[i]]),U=[0,1,2].map(i=>[t[3+2*i]*128,(1-t[4+2*i])*128]),sum={};
  for(let i=0;i<3;i++){const w=part.weights[t[i]];for(let j=0;j<w.length;j+=2){const r=region(m.names[w[j]]);sum[r]=(sum[r]||0)+w[j+1]}}
  const g=Object.keys(sum).sort((a,b)=>sum[b]-sum[a])[0],e=[U[1][0]-U[0][0],U[1][1]-U[0][1],U[2][0]-U[0][0],U[2][1]-U[0][1]],det=e[0]*e[3]-e[2]*e[1];if(Math.abs(det)<1e-7)continue;
  const X=U.map(q=>q[0]),Y=U.map(q=>q[1]);
  for(let y=Math.max(0,Math.floor(Math.min(...Y))-1);y<=Math.min(127,Math.max(...Y)+1);y++)for(let x=Math.max(0,Math.floor(Math.min(...X))-1);x<=Math.min(127,Math.max(...X)+1);x++){
   const X0=x+.5-U[0][0],Y0=y+.5-U[0][1];let B=(X0*e[3]-e[2]*Y0)/det,G=(e[0]*Y0-X0*e[1])/det,A=1-B-G,off=0;
   if(A<0||B<0||G<0){A=Math.max(0,A);B=Math.max(0,B);G=Math.max(0,G);const s=A+B+G;A/=s;B/=s;G/=s;off=Math.hypot(A*U[0][0]+B*U[1][0]+G*U[2][0]-x-.5,A*U[0][1]+B*U[1][1]+G*U[2][1]-y-.5);if(off>1.1)continue}
   const p=[0,1,2].map(i=>A*P[0][i]+B*P[1][i]+G*P[2][i]),hidden=(g==='torso'||g==='leg')&&p[2]>k0+.15&&p[2]<k1-.02||g==='torso'&&p[2]>t0+.015&&p[2]<t1-.03;
   const cost=off*10+(hidden?6:0)+RANK[g]*.25+(p[0]>0?.01:0),i=y*128+x,c=cells.get(i),n=[0,1,2].map(i=>A*N[0][i]+B*N[1][i]+G*N[2][i]);
   if(!c)cells.set(i,{cost,p,n,g,all:off>.75?[]:[[p,n,g,hidden,off]]});else{if(off<=.75)c.all.push([p,n,g,hidden,off]);if(cost<c.cost)Object.assign(c,{cost,p,n,g})}}}
 const f=FRAMES[sex],out=[];
 for(const[i,c]of cells){const A=anatomy(c.p,c.n,c.g,J,L,sex),shared=c.all.filter(([p,,,h])=>!h&&Math.hypot(Math.abs(p[0])-Math.abs(c.p[0]),p[1]-c.p[1],p[2]-c.p[2])>.07),far=shared.filter(q=>!q[4]&&RANK[q[2]]<=RANK[c.g]);
  if(A.mark&&shared.some(q=>RANK[q[2]]<2))A.mark=null; // never a navel on a calf
  if(far.length)A.v=(A.v+far.reduce((s,[p,n,g])=>s+anatomy(p,n,g,J,L,sex).v,0))/(far.length+1);
  out.push({i,p:c.p,v:A.v,red:A.red,mark:A.mark,th:Math.atan2(Math.abs(c.p[0]/f.hw),-(c.p[1]-f.yc)/f.hd)*180/Math.PI,seam:c.g==='neck'||c.g==='torso'?smooth(f.zmin-.10,f.zmin-.005,c.p[2]):0})}
 return out}
/* multipliers of one skin on one body texture, kept on the model: colour changes only multiply */
function bodySkin(sk,lib,ctx){const M=ctx.model,c=M.skinCache??={},key=ctx.tex+'|'+(sk.id||'');if(c[key])return c[key];
 const flat=sk.form===0&&!sk.surface&&!sk.map,ring=lib.anatomy.neck[sk.id]&&lib.anatomy.neck[sk.id][ctx.sex];
 return c[key]=(c[ctx.tex]??=bodyPlaces(ctx,lib)).map(t=>{if(flat)return[t.i,1,1,1];
  let m=skinAt(sk,t.v,t.red,t.p,t.i%128,t.i/128|0,1,t.seam);
  if(t.seam){const b=tint(formed(sk,t.v)),h=ring?[0,1,2].map(k=>line([[25,ring[0][k]],[90,ring[1][k]],[155,ring[2][k]]],t.th)):tint(formed(sk,-.06-(t.th>55?.06:0)));m=m.map((v,k)=>v*lerp(1,h[k]/b[k],t.seam))}
  if(t.mark)m=m.map((v,k)=>(v+1)/2*t.mark[k]);return[t.i,...m]})}
/* ctx: {model, part, sex, tex}: the body the texture belongs to. Texels the skin does not use (cloth, hair) keep the shipped colour. */
function tintBody(src,cfg,neck,lib,ctx){const R=palette(cfg).skin,age=cfg.age||34,out=new Uint8ClampedArray(src.length),m=R.map((v,k)=>v/BASE.skin[k]),s=smooth(52,90,age);
 for(let i=0;i<src.length;i+=4){for(let k=0;k<3;k++)out[i+k]=src[i+k]*m[k];out[i+3]=255}
 if(ctx&&lib&&lib.anatomy){const deep=depth(palette(Object.assign({},cfg,{age:34})).skin);
  for(const t of bodySkin((lib.skins||[]).find(v=>v.id===cfg.skin)||{},lib,ctx)){const i=t[0]*4;for(let k=0;k<3;k++)out[i+k]=R[k]*(deep===1?t[k+1]:Math.pow(t[k+1],deep))}}
 if(s)for(let i=0;i<src.length;i+=4){const q=s*.8*clamp((.05-hash((i>>2)%128,(i>>2)/128|0,21))/.05*2);if(q)for(let k=0;k<3;k++)out[i+k]*=lerp(1,[.76,.68,.64][k],q)}
 /* hair painted on the neck shows only under a style that continues there; otherwise the skin above stays */
 if(neck)for(const[i,[kind,...F]]of neck){const it=lib&&(lib[kind==='hair'?'hair':'beards']||[]).find(v=>v.id===cfg[kind]),x=i%128,y=i/128|0;if(it&&it.nape)out.set(hairColour((cfg.colours&&cfg.colours.hair)||BASE.hair,F,x,y,age,kind),i*4)}
 return out}

root.Compositor={AW,AH,CHARTS,TILES,FRAMES,TOKENS,BASE,makeFrame,remap,compose,tintBody,neckHair,hairColour,greyness,smooth,clamp,lerp,line,hash,layersOf,eachPixel,palette};
})(typeof module!=='undefined'&&module.exports?module.exports:globalThis);
