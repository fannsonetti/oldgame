/* node tools/settle.js  Builds the 'Age | Settle <Body>' shapes of every hair mesh: each hair vertex that lies on the back stays on
   its own patch of back as the spine curves. One shape per body, since each back has its own curve. */
const fs=require('fs'),S=require('./sheet.js'),E=S.E,F=__dirname+'/../data/hair_meshes.json',H=JSON.parse(fs.readFileSync(F)),old=S.REF.slice();old[5]=90;
const mix=(q,t,B,G)=>[0,1,2].map(r=>q[t[0]*3+r]*(1-B-G)+q[t[1]*3+r]*B+q[t[2]*3+r]*G);
/* outermost body surface behind (x,z) at the reference age */
const patch=(b,x,z)=>{let best;for(const[part,q]of b.parts)for(const k in part.tris){if(k==='head')continue;for(const t of part.tris[k]){const[a,c,d]=[t[0]*3,t[1]*3,t[2]*3],u=q[c]-q[a],l=q[c+2]-q[a+2],U=q[d]-q[a],L=q[d+2]-q[a+2],det=u*L-U*l;if(Math.abs(det)<1e-9)continue;const X=x-q[a],Z=z-q[a+2],B=(X*L-Z*U)/det,G=(Z*u-X*l)/det;if(B<-.001||G<-.001||B+G>1.001)continue;const y=mix(q,t,B,G)[1];if(!best||y>best.y)best={y,part,t,B,G}}}return best};
/* height of the shoulders over (x,y) */
const over=(b,x,y)=>{let z=-9;for(const[part,q]of b.parts)for(const k in part.tris){if(k==='head')continue;for(const t of part.tris[k]){const[a,c,d]=[t[0]*3,t[1]*3,t[2]*3],u=q[c]-q[a],l=q[c+1]-q[a+1],U=q[d]-q[a],L=q[d+1]-q[a+1],det=u*L-U*l;if(Math.abs(det)<1e-9)continue;const X=x-q[a],Y=y-q[a+1],B=(X*L-Y*U)/det,G=(Y*u-X*l)/det;if(B<-.001||G<-.001||B+G>1.001)continue;z=Math.max(z,mix(q,t,B,G)[2])}}return z};
const inv=m=>{const[a,b,c,d,e,f,g,h,i]=m,D=a*(e*i-f*h)-b*(d*i-f*g)+c*(d*h-e*g);return[e*i-f*h,c*h-b*i,b*f-c*e,f*g-d*i,a*i-c*g,c*d-a*f,d*h-e*g,b*g-a*h,a*e-b*d].map(v=>v/D)};
for(const s of'MF')for(const id of['Original','Tor','Lark']){const m=S.models[id+s],N=m.names,[b0,b1]=[S.REF,old].map(v=>{const P=E.pose(m,v,s);return{P,parts:['Body','Top'].filter(p=>m.parts[p]).map(p=>[m.parts[p],E.skin(m.parts[p],v,P)])}});
 for(const n in H){const h=H[n][s];if(!h||/beard|moust/.test(n))continue;const name='Age | Settle '+id;delete h.keys[name];const q0=E.skin(h,S.REF,b0.P),q1=E.skin(h,S.REF,b1.P),key=[];let top=0;
  h.weights.forEach((w,i)=>{let c=0;for(let j=0;j<w.length;j+=2)if(N[w[j]]==='Chest')c+=w[j+1];if(c<.02||h.base[i*3+1]<.02)return;let d=[0,0,0];
   const p=c>=.3&&patch(b0,q0[i*3],q0[i*3+2]),gap=p?Math.max(0,q0[i*3+1]-p.y):1;
   if(gap<=.12){const a=b1.parts.find(v=>v[0]===p.part)[1],at=mix(a,p.t,p.B,p.G),g=Math.max(.008,Math.min(gap,.03));d=[0,1,2].map(r=>(at[r]+[0,g*.94,g*.34][r]-q1[i*3+r])*c)}
   /* strands that cross the raised shoulders stay on top of them */
   const z=over(b1,q1[i*3]+d[0],q1[i*3+1]+d[1])+.014-q1[i*3+2]-d[2],behind=patch(b1,q1[i*3]+d[0],q1[i*3+2]+d[2]);if(z>0&&z<.14&&(!behind||q1[i*3+1]+d[1]<behind.y+.004))d[2]+=z;if(Math.hypot(...d)<.0005)return;top=Math.max(top,Math.hypot(...d));
   const M=Array(9).fill(0);for(let j=0;j<w.length;j+=2)b1.P.B[w[j]].A.forEach((x,k)=>M[k]+=x*w[j+1]);const I=inv(M);
   for(let r=0;r<3;r++){const x=(I[3*r]*d[0]+I[3*r+1]*d[1]+I[3*r+2]*d[2])/E.AGE.bend(90);if(Math.abs(x)>1e-5)key.push(i*3+r,+x.toFixed(5))}});
  if(key.length){h.keys[name]=key;console.log(id+s,n,(top*100).toFixed(1)+' cm')}}}
fs.writeFileSync(F,JSON.stringify(H));
