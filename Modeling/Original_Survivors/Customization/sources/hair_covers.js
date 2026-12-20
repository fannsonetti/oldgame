/* node tools/hair_covers.js  Painted scalps of the modelled hairstyles -> features/hair.json. Painted items are left alone. */
const fs=require('fs'),F=__dirname+'/../features/hair.json',J=JSON.parse(fs.readFileSync(F)),I=Object.fromEntries(J.items.map(i=>[i.id,i]));
const line=[[0,4.15],[30,4.1],[48,3.95],[62,3.5],[74,2.5],[88,2.2],[104,1.8],[125,.9],[180,.45]],part=[{nx:[0,.06],h:[3.7,9],ny:[-9,.55]}];
const base=(x={})=>Object.assign({areas:[{bottom:line}],jag:.1},x),streak=(areas,t)=>({areas,tile:[t],jag:0});
/* strands drawn from the hairline to a tie at the back: thin bands of (azimuth, height) that meet at the tie */
const drawn=tie=>{const w=.09,A=[[30,5],[44,4.65],[54,4.3],[62,3.9],[68,3.45],[73,3],[79,2.6],[90,2.25],[102,1.85],[113,1.4],[124,1.05],[140,.8],[156,.65]].map(([a,h])=>({th:[a,180],top:[[a,h+w],[176,tie+.1]],bottom:[[a,h-w],[176,tie-.1]]}));
 return[base(),streak(A.filter((_,i)=>i%2),'a'),streak(A.filter((_,i)=>!(i%2)),'b')]};
/* the same as whole, unbroken strands: wedges that share their edges from the hairline to the tie, so no skin-deep speckle shows */
const combed=tie=>{const S=[[44,4.45],[54,4.1],[62,3.75],[67,3.3],[71,2.95],[76,2.6],[86,2.3],[97,2],[107,1.65],[115,1.3],[124,.95],[145,.75],[178,.45]],end=i=>tie+.75-1.35*i/(S.length-1);
 const w=S.slice(0,-1).map(([a,h],i)=>({th:[a,180],top:[[a,h+.02],[178,end(i)]],bottom:[[a,h-.1],[S[i+1][0],S[i+1][1]],[178.5,end(i+1)]]}));
 return[base(),streak(w.filter((_,i)=>i%2),'H'),streak(w.filter((_,i)=>i%4===0),'a'),streak(w.filter((_,i)=>i%4===2),'b')]};
/* strands drawn up to a tie on the crown */
const raised=()=>{const f=o=>[...Array(9)].map((_,i)=>({th:[o+i*20,o+i*20+4],bottom:line}));return[base(),streak(f(4),'a'),streak(f(14),'b')]};
const C={ponytail:combed(2.35),'low-bun':combed(1.75),'back-braid':combed(2.6),topknot:raised(),'twin-braids':[base({skip:part})],
 mohawk:[{areas:[{bottom:line}],pattern:'fuzz',alpha:.3},{areas:[{nx:[0,.27],bottom:[[0,3.9],[180,.6]]}],jag:.1}],
 'swept-back':drawn(1.2),afro:{areas:[{bottom:line}],pattern:'curl',jag:.3},'crown-braid':raised(),'side-swept':[base()]};
for(const[id,name]of[['crown-braid','Crown braid'],['side-swept','Side-swept long']])if(!I[id])J.items.push(I[id]={id,name,group:'Modelled',cover:null,mesh:id});
const calm={a:['hair',.84,.84,.85],b:['hair',1.13,1.11,1.1]},soft={a:['hair',.80,.80,.82],b:['hair',1.18,1.15,1.14]};
for(const id in C){I[id].cover=C[id];if(JSON.stringify(C[id]).includes('"tile"'))I[id].tokens=/ponytail|low-bun|back-braid/.test(id)?calm:soft}
fs.writeFileSync(F,'{"category":"hair","items":[\n'+J.items.map(i=>' '+JSON.stringify(i)).join(',\n')+'\n]}\n');
