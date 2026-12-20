/* node tools/review.js <category> <out.png>  contact sheet of one category on both heads, rendered in 3D */
const S=require('./sheet.js'),[,,cat,out,extra]=process.argv,slot={noses:'nose',mouths:'mouth',beards:'beard',skins:'skin'}[cat]||cat;
const base=s=>({skin:s==='M'?'weathered':'warm',eyes:'original-'+s.toLowerCase(),brows:'original-'+s.toLowerCase(),nose:'original-'+s.toLowerCase(),mouth:'original-'+s.toLowerCase(),colours:{iris:[70,108,152],hair:cat==='hair'||cat==='beards'?[92,58,32]:undefined}});
const l=[];for(const it of S.lib[cat])for(const s of'MF'){if(cat==='beards'&&s==='F')continue;for(const y of cat==='hair'||cat==='beards'?[.5,cat==='hair'?2.6:1.57]:[0])l.push(S.shot({model:(cat==='hair'?'Tor':'Original')+s,cfg:Object.assign(base(s),{[slot]:cat==='details'?[it.id]:it.id}),W:130,H:130,yaw:y,view:extra||'face'}))}
S.P.write(out,S.P.grid(l,12));console.log(S.lib[cat].map((i,n)=>n+1+' '+i.id).join(', '));
