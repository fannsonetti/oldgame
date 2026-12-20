/* node tools/judge_sheets.js <category> <out dir>  Numbered sheets of every asset on the survivor models, for blind visual judging.
   Cells carry numbers only (position in features/<category>.json, from 1); names stay out of the pictures. */
const S=require('./sheet.js'),[,,cat,dir]=process.argv,{P}=S;
const DIG=['111101101101111','010110010010111','111001111100111','111001111001111','101101111001001','111100111001111','111100111101111','111001010010010','111101111101111','111101111001111'];
const label=(o,n)=>{const s=6;for(let y=0;y<5*s+8;y++)for(let x=0;x<String(n).length*4*s+4;x++)o.data.set([20,20,20,255],(y*o.w+x)*4);
 [...String(n)].forEach((d,k)=>[...DIG[d]].forEach((b,i)=>{if(b==='1')for(let y=0;y<s;y++)for(let x=0;x<s;x++)o.data.set([255,220,120,255],((4+(i/3|0)*s+y)*o.w+4+k*4*s+(i%3)*s+x)*4)}))};
const slot={noses:'nose',mouths:'mouth',beards:'beard',skins:'skin'}[cat]||cat,hairy=cat==='hair'||cat==='beards';
const base=s=>{const o='original-'+s.toLowerCase();return{skin:s==='M'?'weathered':'warm',eyes:o,brows:o,nose:o,mouth:o,hair:'cropped',colours:hairy?{hair:[92,58,32]}:{}}};
const VIEWS={hair:[['OriginalM',0],['TorM',.7],['LarkM',2.6],['OriginalF',0],['LarkF',.7],['TorF',2.6]],beards:[['OriginalM',0],['TorM',.7],['LarkM',1.57],['LarkM',0]],
 skins:[['OriginalM',0],['TorM',.7],['OriginalF',0],['LarkF',.7]]}[cat]||[['OriginalM',0],['LarkM',.6],['OriginalF',0],['TorF',.6]];
const N=hairy?210:300,cells=S.lib[cat].map((it,n)=>{const row=VIEWS.map(([model,yaw],i)=>{const s=model.slice(-1),cfg=Object.assign(base(s),{[slot]:cat==='details'?[it.id]:it.id});
  if(cat==='eyes'&&i%2)cfg.colours={iris:i===1?[80,106,66]:[78,106,136]};
  return S.shot({model,cfg,W:N,H:hairy?250:N,yaw,view:hairy?'bust':'face',zoom:hairy?1.15:cat==='details'||cat==='skins'?1.15:1.65,drop:cat==='mouths'?.055:cat==='noses'?.02:0})});label(row[0],n+1);return P.grid(row,row.length)});
const per=cat==='hair'?10:8;for(let i=0;i<cells.length;i+=per)P.write(`${dir}/${cat}_${1+i/per}.png`,P.grid(cells.slice(i,i+per),2,[90,90,90,255]));
console.log(cat,cells.length);
