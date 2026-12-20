/* node tools/skin_sheet.js <out.png> [view=body|bust|face] [skins=a,b] [bodies=OriginalM,..] [yaws=0,180] [tones=Porcelain,..] [age=34] [W] [H] [zoom] [drop] [cols]  Skins on bodies, for review by eye. */
const S=require('./sheet.js'),a=process.argv.slice(2),o=Object.fromEntries(a.slice(1).map(x=>x.split('='))),l=(k,d)=>o[k]?o[k].split(','):d;
const list=[],bodies=l('bodies',Object.keys(S.models)),tones=l('tones',['Umber (original)']),hair=o.hair,beard=o.beard||'';
for(const t of tones)for(const s of l('skins',S.lib.skins.map(s=>s.id)))for(const y of l('yaws',['0']))for(const b of bodies){const k='original-'+b.slice(-1).toLowerCase(),v=S.REF.slice();v[5]=+(o.age||34);
 const c=S.lib.palettes.skin.find(p=>p.name.startsWith(t));if(!c)throw 'tone '+t;
 list.push(S.shot({model:b,cfg:{skin:s,eyes:k,nose:k,mouth:k,brows:k,hair:hair??'',beard,colours:{skin:c.rgb}},v,view:o.view||'body',W:+(o.W||200),H:+(o.H||380),zoom:+(o.zoom||1),drop:+(o.drop||0),yaw:+y*Math.PI/180}))}
S.P.write(a[0],S.P.grid(list,+(o.cols||bodies.length)));
