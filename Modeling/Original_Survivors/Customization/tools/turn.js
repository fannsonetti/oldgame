/* node tools/turn.js <hair|beards> <ids,comma|all> <out.png> [stress]
   Turntable, one row per item: M then F, each front, 3/4, side, back 3/4, back. stress: side and back on Tor and Lark, heavy, and age 90. */
const S=require('./sheet.js'),[,,cat,ids,out,stress]=process.argv,slot={hair:'hair',beards:'beard'}[cat],items=S.lib[cat].filter(i=>ids==='all'||ids.split(',').includes(i.id));
const base=s=>{const o='original-'+s.toLowerCase();return{skin:s==='M'?'weathered':'warm',eyes:o,brows:o,nose:o,mouth:o,hair:cat==='beards'?'cropped':'',colours:{hair:[112,72,38]}}},l=[];
const heavy=[12,88,34,7,48,54].concat(Array(24).fill(0)),old=S.REF.slice();old[5]=90;
const V=stress?['TorM','LarkM','TorF','LarkF'].flatMap(m=>[[m,1.57,S.REF],[m,2.5,heavy],[m,3.14,old]]):[...'MF'].flatMap(s=>[0,.75,1.57,2.5,3.14].map(y=>['Original'+s,y,S.REF]));
for(const it of items)for(const[model,yaw,v]of V)l.push(S.shot({model,v,yaw,cfg:Object.assign(base(model.slice(-1)),{[slot]:it.id}),W:200,H:240,view:'bust',zoom:1.2}));
S.P.write(out,S.P.grid(l,V.length));console.log(items.map((i,n)=>`row ${n+1} ${i.id}`).join(', '));
