/* node tools/check_twins.js  Fails if two variants are identical on the head, with the original face around them. */
const S=require('./sheet.js'),{C,lib,frames}=S,slot={eyes:'eyes',noses:'nose',mouths:'mouth',brows:'brows',details:'details',hair:'hair',beards:'beard'};let found=0;
for(const c in slot){const im=lib[c].map(it=>[...'MF'].map(s=>{const o='original-'+s.toLowerCase();return C.compose(frames[s],lib,{skin:'even',eyes:o,nose:o,mouth:o,brows:o,hair:'',age:34,colours:{iris:[78,106,136]},[slot[c]]:c==='details'?[it.id]:it.id})}));
 for(let a=0;a<im.length;a++)for(let b=0;b<a;b++){if(lib[c][a].mesh!==lib[c][b].mesh)continue;const n=[0,1].map(f=>{let n=0;for(let i=0;i<32768;i+=4)if([0,1,2].some(k=>Math.abs(im[a][f][i+k]-im[b][f][i+k])>14))n++;return n});
  if(!Math.min(...n)){found++;console.log(c,lib[c][b].id,'~',lib[c][a].id,'texels M',n[0],'F',n[1])}}}
console.log(found,'identical pairs');process.exitCode=found?1:0;
