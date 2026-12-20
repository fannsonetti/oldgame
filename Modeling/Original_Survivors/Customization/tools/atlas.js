/* node tools/atlas.js <M|F> <out.png> '<json config>'  one composed 128x64 head atlas, for a Blender material */
const S=require('./sheet.js'),[,,s,out,cfg]=process.argv,o='original-'+s.toLowerCase();
S.P.write(out,{w:128,h:64,data:S.C.compose(S.frames[s],S.lib,Object.assign({skin:s==='M'?'weathered':'warm',eyes:o,brows:o,nose:o,mouth:o,age:34},JSON.parse(cfg||'{}')))});
