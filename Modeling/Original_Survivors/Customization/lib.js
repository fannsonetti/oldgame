/* Loads every definition into one library object. Used by the build, the bake and the checks. */
const fs=require('fs'),R=__dirname;
exports.load=()=>{const read=f=>JSON.parse(fs.readFileSync(`${R}/${f}`)),lib={};
 for(const c of['eyes','noses','mouths','brows','skins','details','aging','hair','beards'])if(fs.existsSync(`${R}/features/${c}.json`))lib[c]=read(`features/${c}.json`).items;
 const ex=read('data/exact.json');for(const c in ex)for(const k in ex[c]){const it=(lib[c]||[]).find(i=>i.id==='original-'+k.toLowerCase());if(it)it.exact={[k]:ex[c][k]}}
 const raw=read('data/maps.json');lib.maps={};for(const k in raw){const data=Array(8192).fill(null),p=raw[k].px;for(let i=0;i<p.length;i+=4)data[p[i]]=p.slice(i+1,i+4);lib.maps[k]={frame:raw[k].frame,data}}
 if(fs.existsSync(`${R}/data/anatomy.json`))lib.anatomy=read('data/anatomy.json');lib.drape=read('data/drape.json');lib.palettes=read('features/palettes.json');return lib};
exports.frames=(C,models)=>{const f={M:C.makeFrame('M',models.OriginalM.parts.Body),F:C.makeFrame('F',models.OriginalF.parts.Body)};f.M.maps={F:C.remap(f.F,f.M)};f.F.maps={M:C.remap(f.M,f.F)};return f};
