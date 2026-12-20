/* Hand-authored categories. node tools/write_features.js -> features/{skins,brows,details,aging,hair,beards,palettes}.json */
const fs=require('fs'),path=require('path'),R=path.join(__dirname,'..');
const save=(c,items,x={})=>fs.writeFileSync(`${R}/features/${c}.json`,`{"category":"${c}",${Object.entries(x).map(([k,v])=>JSON.stringify(k)+':'+JSON.stringify(v)+',').join('')}"items":[\n${items.map(i=>' '+JSON.stringify(i)).join(',\n')}\n]}\n`);

save('skins',[
 {id:'weathered',name:'Weathered (original male)',map:'skin-M'},
 {id:'warm',name:'Warm (original female)',map:'skin-F'},
 {id:'even',name:'Even',grain:.05,form:1},
 {id:'smooth',name:'Smooth',grain:.02,form:.6},
 {id:'coarse',name:'Coarse',grain:.13,form:1},
 {id:'defined',name:'Defined',grain:.06,form:2.1}]);

const B=(id,name,rows,y=0,x={})=>({id,name,y,rows,...x});
save('brows',[
 {id:'original-m',name:'Original male',y:0,q:{M:0,F:1},rows:['hHHjjHh']},
 {id:'original-f',name:'Original female',y:0,q:1,rows:['hHhH']},
 B('flat','Flat',['HHH']),B('short','Short',['HH']),B('thin','Thin',['hhhh']),B('wide','Wide',['HHHHH'],0,{q:{M:2,F:1}}),
 B('heavy','Heavy',['HHHH','hHHH'],-1),B('arched','Arched',['.HH.','H..H'],-1),B('high-arch','High arch',['HHH.','...H'],-1),
 B('angry','Angry',['HH..','..HH'],-1,{q:{M:2,F:1}}),B('fierce','Fierce',['HH..','jHHH'],-1,{q:{M:2,F:1}}),
 B('worried','Worried',['..HH','HH..'],-1),B('raised','Raised',['HHH'],-1),B('bushy','Bushy',['j.Hj','HHHH'],-1),
 B('sparse','Sparse',['H.Hh']),B('tapered','Tapered',['.hHH']),B('split','Slit',['H.HH']),
 B('unibrow','Unibrow',['HHHHH'],0,{q:0}),B('dots','Dots',['H']),
 {id:'raised-one',name:'One raised',y:0,layers:[{side:'L',anchor:'brow',y:-1,rows:['HHHH']},{side:'R',anchor:'brow',y:0,rows:['HHHH']}]}]);

const side=(anchor,rows,o={})=>({anchor,rows,...o}),mid=(anchor,even,odd,o={})=>({anchor,even,odd,...o});
save('details',[
 {id:'freckles',name:'Freckles',group:'Skin',scatter:{h:[1.7,3.1],th:52,amount:.2,seed:31,token:'E'}},
 {id:'freckles-light',name:'Light freckles',group:'Skin',scatter:{h:[1.9,2.9],th:40,amount:.16,seed:32,token:'D'}},
 {id:'sunburn',name:'Sunburn',group:'Skin',scatter:{h:[1.5,4.2],th:60,amount:.62,seed:33,token:'r',alpha:.55},tokens:{r:['skin',1.16,.84,.80]}},
 {id:'pockmarks',name:'Pockmarks',group:'Skin',scatter:{h:[.6,2.7],th:70,amount:.12,seed:34,token:'D'}},
 {id:'dirt',name:'Dirt',group:'Skin',scatter:{h:[.2,4],th:85,amount:.24,seed:35,token:'d',alpha:.6},tokens:{d:['fixed',66,50,34]}},
 {id:'mole',name:'Mole',group:'Skin',layers:[side('mouth',['G'],{side:'R',y:-1,q:3})]},
 {id:'beauty-mark',name:'Beauty mark',group:'Skin',layers:[side('eye',['G'],{side:'L',y:2,q:4})]},
 {id:'cheekbones',name:'Cheekbones',group:'Face shape',layers:[side('eye',['BB.','.DD'],{y:2,q:{M:4,F:3}})]},
 {id:'hollow-cheeks',name:'Hollow cheeks',group:'Face shape',layers:[side('nose',['D.','DE','D.'],{y:0,q:{M:5,F:4}})]},
 {id:'dimples',name:'Dimples',group:'Face shape',layers:[side('mouth',['E'],{y:-1,q:{M:4,F:3}})]},
 {id:'chin-cleft',name:'Chin cleft',group:'Face shape',layers:[mid('chin',['EE'],['E'],{y:-2})]},
 {id:'tired-eyes',name:'Tired eyes',group:'Face shape',layers:[side('eye',['EE'],{y:1})]},
 {id:'scar-brow',name:'Brow scar',group:'Scars',layers:[side('brow',['.s','s.','s.'],{side:'L',y:-1})],tokens:{s:['skin',1.22,1.02,.98]}},
 {id:'scar-eye',name:'Eye scar',group:'Scars',layers:[side('brow',['s','s'],{side:'R',y:-2}),side('eye',['s','s'],{side:'R',y:1})],tokens:{s:['skin',1.24,1.0,.96]}},
 {id:'scar-cheek',name:'Cheek scar',group:'Scars',layers:[side('eye',['..s','.s.','s..'],{side:'L',y:2,q:{M:3,F:2}})],tokens:{s:['skin',.80,.56,.52]}},
 {id:'scar-nose',name:'Nose scar',group:'Scars',layers:[mid('nose',['ssss'],['sssss'],{y:-2})],tokens:{s:['skin',.78,.56,.52]}},
 {id:'claw-marks',name:'Claw marks',group:'Scars',layers:[side('eye',['s.s.s','s.s.s','.s.s.'],{side:'R',y:1,q:{M:3,F:2}})],tokens:{s:['skin',.80,.54,.50]}},
 {id:'paint-band',name:'Eye band',group:'Paint',layers:[side('eye',['XXXXXXXX','XxXXxXXX'],{y:0,q:0})]},
 {id:'paint-cheeks',name:'Cheek stripes',group:'Paint',layers:[side('eye',['XXX','...','XXX'],{y:2,q:{M:4,F:3}})]},
 {id:'paint-tears',name:'Tear lines',group:'Paint',layers:[side('eye',['X','X','x'],{y:1,q:{M:3,F:2}})]},
 {id:'paint-chin',name:'Chin lines',group:'Paint',layers:[mid('mouth',['X.X.','X.X.'].map(r=>'X..X'),['X.X.X','X.X.X'],{y:2})]},
 {id:'paint-forehead',name:'Forehead mark',group:'Paint',layers:[mid('brow',['.XX.','XxxX'],['..X..','.XxX.'],{y:-3})]},
 {id:'paint-half',name:'Split face',group:'Paint',scatter:null,layers:[side('brow',Array(9).fill('XXXXXXX'),{side:'R',y:-1,q:0,alpha:.8})]},
 {id:'paint-dots',name:'Dots',group:'Paint',layers:[side('eye',['X.X.X'],{y:2,q:{M:3,F:2}})]}
].map(d=>{if(d.scatter===null)delete d.scatter;return d}));

/* Each mark fades in across its own span of years, so no single year looks like a switch. */
save('aging',[
 {id:'eye-bags',age:[38,66],strength:.85,layers:[side('eye',['DE'],{y:1})]},
 {id:'smile-folds',age:[40,68],strength:.9,layers:[side('nose',['.E','E.'],{y:0,q:{M:3,F:3}})]},
 {id:'crows-feet',age:[44,70],strength:.8,layers:[side('eye',['E','.','E'],{y:-1,q:{M:6,F:5}})]},
 {id:'forehead-1',age:[42,66],strength:.75,layers:[mid('brow',['EE.EEE'],['EEE.EEE'],{y:-2})]},
 {id:'forehead-2',age:[54,78],strength:.7,layers:[mid('brow',['DDDDDDDD'],['.DDDDDDDDD.'],{y:-3})]},
 {id:'frown-lines',age:[50,74],strength:.8,layers:[mid('brow',['EE'],['E.E'],{y:0})]},
 {id:'cheek-hollow',age:[56,84],strength:.8,layers:[side('nose',['DD','DE','.D'],{y:-1,q:{M:5,F:4}})]},
 {id:'mouth-lines',age:[58,82],strength:.85,layers:[side('mouth',['E','E'],{y:0,q:{M:4,F:3}})]},
 {id:'lip-creases',age:[66,88],strength:.6,layers:[mid('mouth',['D..D'],['D.D.D'],{y:-1})]},
 {id:'lower-bags',age:[64,88],strength:.7,layers:[side('eye',['EE.'],{y:2,q:{M:3,F:2}})]},
 {id:'chin-folds',age:[62,86],strength:.7,layers:[mid('mouth',['D..D'],['D...D'],{y:2})]},
 {id:'thin-skin',age:[60,90],strength:.6,spots:.07,seed:8},
 {id:'age-spots',age:[52,80],strength:.75,spots:.035,seed:3}]);

/* ---- hair: cover = area rule on the scalp (azimuth degrees -> face height), mesh = modelled part ---- */
const LINE=[[0,4.15],[30,4.1],[48,3.95],[62,3.5],[74,2.5],[88,2.2],[104,1.9],[125,1.1],[180,.8]];
const up=(d,l=LINE)=>l.map(([a,h])=>[a,h+d]);
const all=(line,o={})=>({areas:[{bottom:line}],...o});
const T=(id,name,cover,mesh)=>({id,name,group:mesh?'Modelled':'Painted',cover,...(mesh?{mesh}:{})});
save('hair',[
 {...T('original-m','Original male',{map:'hair-M'}),nape:true},
 {...T('original-f-short','Original female, short',{map:'hair-F'}),nape:true},
 T('stubble','Shaved stubble',all(LINE,{pattern:'fuzz',alpha:.42,jag:.2})),
 T('buzz','Buzz cut',all(LINE,{pattern:'fuzz',alpha:.8,jag:.2})),
 T('cropped','Cropped',all(LINE)),
 T('straight-fringe','Straight fringe',all([[0,3.62],[46,3.62],[54,3.4],[66,2.6],[88,2.1],[104,1.8],[125,1],[180,.7]],{jag:.05})),
 T('ragged-fringe','Ragged fringe',all([[0,3.75],[46,3.7],[58,3.3],[70,2.3],[90,2],[125,1],[180,.6]],{jag:1.1})),
 T('widows-peak',"Widow's peak",all([[0,3.72],[8,3.9],[20,4.25],[42,4.35],[54,3.9],[66,3.1],[78,2.4],[104,1.9],[125,1.1],[180,.8]],{jag:.1})),
 T('receding','Receding',all([[0,4.2],[12,4.35],[28,4.75],[46,4.8],[60,4.2],[70,3.2],[82,2.4],[104,1.9],[125,1.1],[180,.8]],{jag:.2})),
 T('tonsure','Balding crown',{areas:[{th:[58,180],top:[[58,3.7],[90,4.0],[180,4.15]],bottom:LINE}],jag:.3}),
 T('centre-part','Centre parting',all(LINE,{skip:[{nx:[0,.075],h:[3.7,9],ny:[-9,.45]}]})),
 T('side-part','Side parting',all([[0,4.0],[35,3.95],[50,3.8],[62,3.3],[74,2.4],[104,1.9],[125,1.1],[180,.8]],{skip:[{side:-1,nx:[.34,.47],h:[3.8,9],ny:[-9,.5]}]})),
 T('high-fade','High fade',[all(LINE,{pattern:'fuzz',alpha:.38}),all(up(.0,[[0,4.1],[40,4.0],[60,3.95],[90,3.9],[180,3.7]]))]),
 T('undercut','Undercut',[all(LINE,{pattern:'fuzz',alpha:.65}),all([[0,4.05],[40,4],[60,4.25],[180,4.1]],{jag:.05})]),
 T('mohawk-flat','Mohawk strip',[all(LINE,{pattern:'fuzz',alpha:.3}),{areas:[{nx:[0,.27],bottom:[[0,3.95],[180,.9]]}],jag:.1}]),
 T('shaved-side','One side shaved',[all(LINE,{pattern:'fuzz',alpha:.4}),{areas:[{side:1,bottom:LINE},{side:-1,nx:[0,.3],bottom:LINE}],jag:.1}]),
 T('cornrows','Cornrows',all(LINE,{pattern:'rows',jag:.05})),
 T('tight-curls','Tight curls',all(LINE,{pattern:'curl',jag:.45})),
 T('patchy','Patchy',all(LINE,{density:.68,jag:.5})),
 {...T('original-f','Original female',{map:'hair-F'},'original-long'),nape:true},
 T('long-straight','Long and straight',all([[0,4.15],[18,4.0],[40,3.8],[56,3.2],[70,2.1],[180,.4]],{skip:[{nx:[0,.06],h:[3.9,9],ny:[-9,.3]}]}),'long-straight'),
 T('bob','Chin-length',all([[0,3.65],[44,3.62],[56,3.2],[70,2.1],[180,.4]],{jag:.05}),'bob'),
 T('ponytail','Low ponytail',all(LINE,{jag:.1}),'ponytail'),
 T('topknot','Topknot',all(LINE,{jag:.1}),'topknot'),
 T('low-bun','Low bun',all(LINE,{jag:.1}),'low-bun'),
 T('back-braid','Single braid',all(LINE,{jag:.1}),'back-braid'),
 T('twin-braids','Twin braids',all(LINE,{jag:.1,skip:[{nx:[0,.06],h:[3.7,9]}]}),'twin-braids'),
 T('mohawk','Mohawk',[all(LINE,{pattern:'fuzz',alpha:.3}),{areas:[{nx:[0,.24],bottom:[[0,3.95],[180,.9]]}],jag:.1}],'mohawk'),
 T('shaggy','Shaggy',all([[0,3.8],[46,3.75],[58,3.3],[70,2.3],[90,2],[180,.4]],{jag:.8}),'shaggy'),
 T('swept-back','Swept back',all([[0,4.25],[30,4.35],[48,4.2],[62,3.5],[74,2.5],[104,1.9],[125,1],[180,.6]],{jag:.1}),'swept-back'),
 T('afro','Rounded curls',all([[0,3.9],[46,3.8],[60,3.3],[74,2.3],[125,1],[180,.6]],{pattern:'curl'}),'afro'),
 T('locs','Locs',all(LINE,{jag:.1}),'locs')]);

/* ---- beards: areas between an upper and a lower line; nx limits width ---- */
const JAW={th:[0,86],top:[[0,1.15],[26,1.2],[42,1.35],[58,1.75],[74,2.4],[86,2.6]]};
const TACHE=(w=.36,lo=1.1)=>({nx:[0,w],th:[0,48],bottom:[[0,lo]],top:[[0,1.86]]});
const BD=(id,name,cover,mesh)=>({id,name,group:mesh?'Modelled':'Painted',cover,...(mesh?{mesh}:{})});
save('beards',[
 {...BD('original-m','Original male',{map:'beard-M'}),nape:true},
 BD('shadow','Shadow',{areas:[JAW,TACHE()],pattern:'fuzz',alpha:.26,jag:.3}),
 BD('stubble','Stubble',{areas:[JAW,TACHE()],pattern:'fuzz',alpha:.55,density:.8,jag:.3}),
 BD('short','Short beard',{areas:[JAW,TACHE()],jag:.12}),
 BD('patchy','Patchy',{areas:[JAW,TACHE()],density:.55,jag:.5}),
 BD('moustache','Moustache',{areas:[TACHE(.36)],jag:0}),
 BD('thin-moustache','Pencil moustache',{areas:[{nx:[0,.34],th:[0,48],bottom:[[0,1.1]],top:[[0,1.4]]}],jag:0}),
 BD('walrus','Walrus moustache',{areas:[TACHE(.44,1.1),{nx:[.27,.44],th:[0,50],bottom:[[0,.6]],top:[[0,1.5]]}],jag:.1}),
 BD('goatee','Goatee',{areas:[{nx:[0,.26],th:[0,40],top:[[0,.8]]}],jag:.1}),
 BD('circle','Circle beard',{areas:[TACHE(.36),{nx:[.24,.38],th:[0,48],top:[[0,1.5]]},{nx:[0,.3],th:[0,40],top:[[0,.72]]}],jag:0}),
 BD('soul-patch','Soul patch',{areas:[{nx:[0,.09],th:[0,30],bottom:[[0,.35]],top:[[0,.82]]}],jag:0}),
 BD('jawline','Jawline',{areas:[{th:[0,86],top:[[0,.4],[30,.5],[48,.8],[62,1.5],[74,2.3],[86,2.6]]}],jag:.1}),
 BD('chops','Side whiskers',{areas:[{th:[46,86],top:[[46,1.5],[58,1.9],[74,2.4],[86,2.6]],bottom:[[46,.5],[86,-9]]}],jag:.15}),
 BD('friendly-chops','Whiskers and moustache',{areas:[TACHE(.4),{th:[34,86],nx:[.3,9],top:[[34,1.5],[58,1.8],[74,2.4],[86,2.6]],bottom:[[34,.7],[86,-9]]}],jag:.1}),
 BD('full','Full beard',{areas:[JAW,TACHE()],jag:.12},'beard-full'),
 BD('long','Long beard',{areas:[JAW,TACHE()],jag:.12},'beard-long'),
 BD('braided','Braided beard',{areas:[JAW,TACHE()],jag:.12},'beard-braided'),
 BD('forked','Forked beard',{areas:[JAW,TACHE()],jag:.12},'beard-forked'),
 BD('pointed','Pointed goatee',{areas:[TACHE(.36),{nx:[0,.3],th:[0,40],top:[[0,.78]]}],jag:0},'beard-pointed'),
 BD('bushy','Wild beard',{areas:[JAW,TACHE(.42)],jag:.5},'beard-bushy'),
 BD('drooping','Drooping moustache',{areas:[TACHE(.4)],jag:0},'moustache-drooping')]);

const c=o=>Object.entries(o).map(([name,rgb])=>({name,rgb}));
fs.writeFileSync(R+'/features/palettes.json',JSON.stringify({
 skin:c({'Umber (original)':[140,92,60],'Porcelain':[214,174,148],'Fair':[200,154,122],'Rosy':[196,142,116],'Sand':[186,138,100],'Olive':[164,122,80],'Honey':[170,116,72],'Tan':[154,104,68],'Copper':[146,86,58],'Chestnut':[118,74,48],'Brown':[100,62,42],'Deep brown':[80,50,36],'Dark':[64,42,32],'Ebony':[48,33,27]}),
 hair:c({'Dark brown (original)':[52,36,22],'Black':[26,22,22],'Blue-black':[26,28,36],'Brown':[78,52,30],'Chestnut':[92,48,28],'Auburn':[112,46,24],'Copper':[146,70,30],'Ginger':[168,92,40],'Dark blond':[128,98,56],'Blond':[170,136,78],'Straw':[196,168,108],'Ash':[112,100,86],'Grey':[132,126,118],'White':[200,195,185]}),
 iris:c({'Near black (original)':[58,40,26],'Dark brown':[74,46,26],'Brown':[104,64,32],'Amber':[158,104,38],'Hazel':[116,98,48],'Green':[78,112,62],'Grey-green':[98,118,100],'Blue':[70,108,152],'Pale blue':[124,158,180],'Grey':[112,120,126]}),
 lip:c({'Natural':null,'Original male':[98,56,44],'Original female':[72,26,24],'Rose':[150,76,70],'Pale':[168,116,98],'Berry':[104,38,48],'Ochre':[142,66,36],'Charcoal':[46,32,30]}),
 paint:c({'Red ochre':[122,44,30],'Yellow ochre':[170,120,44],'Chalk':[200,192,174],'Charcoal':[36,31,30],'Clay':[150,92,62],'Woad blue':[48,74,104]})},null,1));
