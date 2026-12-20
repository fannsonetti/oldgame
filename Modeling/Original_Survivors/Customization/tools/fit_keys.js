/* node tools/fit_keys.js <mesh,mesh>  Body-shape keys for hair that lies on the torso: each vertex follows the nearest torso vertices,
   scaled by its Chest weight. Run before settle.js, after a mesh changes. */
const fs=require('fs'),S=require('./sheet.js'),F=__dirname+'/../data/hair_meshes.json',H=JSON.parse(fs.readFileSync(F));
for(const n of process.argv[2].split(','))for(const s of'MF'){const h=H[n][s],m=S.models['Original'+s],b=m.parts.Body,chest=m.names.indexOf('Chest');h.keys={};
 const full=Object.fromEntries(Object.entries(b.keys).filter(([k])=>!/^Age/.test(k)).map(([k,d])=>{const a=new Float64Array(b.base.length);for(let j=0;j<d.length;j+=2)a[d[j]]=d[j+1];return[k,a]}));
 const torso=b.weights.map((w,i)=>[w,i]).filter(([w])=>{for(let j=0;j<w.length;j+=2)if(w[j]===chest&&w[j+1]>.3)return true}).map(x=>x[1]);
 h.weights.forEach((w,i)=>{let c=0;for(let j=0;j<w.length;j+=2)if(w[j]===chest)c+=w[j+1];if(c<.02)return;
  const near=torso.map(t=>[Math.hypot(...[0,1,2].map(r=>b.base[t*3+r]-h.base[i*3+r])),t]).sort((a,b)=>a[0]-b[0]).slice(0,3),W=near.reduce((a,v)=>a+1/(v[0]+1e-4),0);
  for(const k in full)for(let r=0;r<3;r++){const d=c*near.reduce((a,[l,t])=>a+full[k][t*3+r]/(l+1e-4),0)/W;if(Math.abs(d)>.0004)(h.keys[k]??=[]).push(i*3+r,+d.toFixed(5))}});
 console.log(n,s,Object.keys(h.keys).length,'keys')}
fs.writeFileSync(F,JSON.stringify(H));
