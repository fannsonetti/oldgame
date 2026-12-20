/* node tools/check_meshes.js <mesh,mesh|all>  Shared rules for modelled hair and beards: native density, every piece joined to the head. */
const S=require('./sheet.js'),want=process.argv[2]||'all',LO=41,HI=58,GAP=.003;let bad=0;
const sub=(a,b)=>a.map((v,i)=>v-b[i]),dot=(a,b)=>a[0]*b[0]+a[1]*b[1]+a[2]*b[2],cross=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]];
/* distance from a point to a triangle */
const seg=(p,a,b)=>{const d=sub(b,a),t=Math.min(1,Math.max(0,dot(sub(p,a),d)/(dot(d,d)||1)));return Math.hypot(...sub(p,a.map((v,i)=>v+d[i]*t)))};
const dist=(p,[a,b,c])=>{const n=cross(sub(b,a),sub(c,a)),L=Math.hypot(...n);if(L>1e-12){const ins=[[a,b],[b,c],[c,a]].every(([u,v])=>dot(cross(sub(v,u),sub(p,u)),n)>=0);if(ins)return Math.abs(dot(sub(p,a),n))/L}return Math.min(seg(p,a,b),seg(p,b,c),seg(p,c,a))};
for(const n in S.meshes){if(want!=='all'&&!want.split(',').includes(n))continue;for(const s of'MF'){const h=S.meshes[n][s];if(!h){console.log('MISSING',n,s);bad++;continue}
 const P=i=>h.base.slice(i*3,i*3+3),T=h.tris.head,id={},root=[],find=i=>root[i]===i?i:root[i]=find(root[i]);
 for(let i=0;i<h.weights.length;i++){const k=P(i).map(v=>v.toFixed(4)).join();id[k]??=i;root[i]=id[k]===i?i:find(id[k])}
 T.forEach(t=>{root[find(t[1])]=find(t[0]);root[find(t[2])]=find(t[0])});
 const groups={};T.forEach(t=>(groups[find(t[0])]??=[]).push([0,1,2].map(i=>P(t[i]))));
 const body=S.models['Original'+s].parts.Body,head=body.tris.head.map(t=>[0,1,2].map(i=>body.base.slice(t[i]*3,t[i]*3+3)));
 let todo=Object.values(groups),fixed=[head];const near=(A,B)=>{for(const[p,q]of[[A,B],[B,A]])for(const t of p)for(const v of t)for(const u of q)if(dist(v,u)<=GAP)return true;return false};
 for(let go=true;go;){go=false;todo=todo.filter(g=>{if(fixed.some(f=>near(g,f))){fixed.push(g);go=true;return false}return true})}
 const D=T.map(t=>{const q=[0,1,2].map(i=>P(t[i])),A=Math.hypot(...cross(sub(q[1],q[0]),sub(q[2],q[0]))),U=Math.abs((t[5]-t[3])*128*(t[8]-t[4])*64-(t[7]-t[3])*128*(t[6]-t[4])*64);return[Math.sqrt(U/A),A]}).filter(d=>d[1]>1e-7).sort((a,b)=>a[0]-b[0]);
 const sum=D.reduce((a,d)=>a+d[1],0),q=f=>{let c=0;for(const d of D){c+=d[1];if(c>=f*sum)return d[0]}},med=q(.5);
 const nan=h.base.some(v=>!Number.isFinite(v))||h.weights.some(w=>{let a=0;for(let j=1;j<w.length;j+=2)a+=w[j];return Math.abs(a-1)>.01});
 const fail=[todo.length&&`${todo.length} floating pieces at ${todo.map(g=>g[0][0].map(v=>v.toFixed(2)).join('/')).slice(0,3).join(' ')}`,(med<LO||med>HI)&&'density',nan&&'bad weights or coordinates'].filter(Boolean);if(fail.length)bad++;
 console.log(fail.length?'FAIL':'ok  ',n,s,T.length+'t',`density ${q(.1).toFixed(0)}/${med.toFixed(0)}/${q(.9).toFixed(0)}`,fail.join('; '))}}
console.log(bad,'failures');process.exitCode=bad?1:0;
