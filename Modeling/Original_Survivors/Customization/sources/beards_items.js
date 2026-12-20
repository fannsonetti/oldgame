/* node tools/beards_items.js  Rewrites the "Modelled" items of features/beards.json; every other line stays. */
const fs=require('fs'),p=__dirname+'/../features/beards.json',L=fs.readFileSync(p,'utf8').split('\n');
const FULL={th:[0,86],top:[[0,1.15],[26,1.2],[42,1.35],[58,1.75],[74,2.4],[86,2.6]]},lip=w=>({nx:[0,w],th:[0,48],bottom:[[0,1.1]],top:[[0,1.86]]}),c=(jag,...areas)=>({areas,jag});
const I=[['full','Full beard',c(.12,FULL,lip(.36)),'beard-full'],['long','Long beard',c(.12,FULL,lip(.36)),'beard-long'],['braided','Braided beard',c(.12,FULL,lip(.36)),'beard-braided'],
['pointed','Pointed goatee',c(0,lip(.3),{nx:[0,.2],th:[0,40],top:[[0,.8]]},{nx:[.2,.32],th:[0,42],top:[[0,.5]]}),'beard-pointed'],['bushy','Wild beard',c(.5,FULL,lip(.42)),'beard-bushy'],
['mutton-chops','Mutton chops',c(.12,{th:[32,86],nx:[.36,9],top:[[32,1.2],[42,1.6],[58,2.2],[74,2.7],[86,3]]}),'beard-mutton-chops'],
['dutch','Dutch beard',c(.12,{th:[0,86],top:[[0,.85],[26,.9],[42,1.3],[58,1.75],[74,2.4],[86,2.8]]}),'beard-dutch'],
['handlebar','Handlebar moustache',c(0,lip(.4)),'moustache-handlebar'],['drooping','Drooping moustache',c(0,lip(.4),{nx:[.34,.5],th:[0,50],top:[[0,1.5]]}),'moustache-drooping']]
.map(([id,name,cover,mesh])=>' '+JSON.stringify({id,name,group:'Modelled',cover,mesh}));
const keep=L.filter(l=>l.startsWith(' {')&&!l.includes('"Modelled"')).map(l=>l.trimEnd().replace(/,$/,''));
fs.writeFileSync(p,L[0].trimEnd()+'\n'+[...keep,...I].join(',\n')+'\n]}\n');
