/* Offline renders with the same engine as the viewer. module: shot(specs, options) -> image */
const fs=require('fs'),path=require('path'),R=path.join(__dirname,'..'),C=require('../compositor.js').Compositor,E=require('../engine.js').Engine,P=require('./png.js'),L=require('../lib.js');
const models=JSON.parse(fs.readFileSync(R+'/data/models.json')),lib=L.load(),frames=L.frames(C,models);
const meshes=fs.existsSync(R+'/data/hair_meshes.json')?JSON.parse(fs.readFileSync(R+'/data/hair_meshes.json')):{};
const img={};for(const f of fs.readdirSync(R+'/textures'))if(/^body_/.test(f))img[f]=P.read(R+'/textures/'+f);
const REF=[50,50,50,0,0,34].concat(Array(24).fill(0));
exports.lib=lib;exports.frames=frames;exports.models=models;exports.C=C;exports.E=E;exports.P=P;exports.meshes=meshes;exports.REF=REF;
exports.shot=({model='OriginalM',cfg={},v=REF,W=200,H=200,yaw=0,pitch=0,view='face',zoom=1,drop=0,bg=[74,82,79]})=>{
 const m=models[model],sex=model.slice(-1);cfg=Object.assign({},cfg,{age:v[5]});const head={w:128,h:64,data:C.compose(frames[sex],lib,cfg)},P0=E.pose(m,v,sex),list=[];
 for(const n in m.parts){const part=m.parts[n],cache={};list.push({part,pts:E.skin(part,v,P0),tex:t=>t==='head'?head:n==='Body'?cache[t]??={w:128,h:128,data:C.tintBody(img[t].data,cfg,(m.neck??=C.neckHair(part,m.names,img))[t],lib,{model:m,part,sex,tex:t})}:img[t]})}
 for(const[cat,id]of[['hair',cfg.hair],['beards',cfg.beard]]){const it=lib[cat].find(i=>i.id===id),h=it&&it.mesh&&meshes[it.mesh]&&meshes[it.mesh][sex];if(h)list.push({part:h,pts:E.skin(h,v,P0),tex:()=>head})}
 const o={w:W,h:H,data:new Uint8ClampedArray(W*H*4)};for(let i=0;i<W*H;i++)o.data.set([...bg,255],i*4);
 const b=list[0].pts,hi=m.names.indexOf('Head');let lo=9,up=-9,y0=9,y1=-9;m.parts.Body.weights.forEach((w,i)=>{if(w[0]===hi&&w[1]>.9){lo=Math.min(lo,b[i*3+2]);up=Math.max(up,b[i*3+2]);y0=Math.min(y0,b[i*3+1]);y1=Math.max(y1,b[i*3+1])}});
 const face=view!=='body';E.draw(o.data,new Float32Array(W*H).fill(-Infinity),W,H,list,{cx:W/2,cy:H/2,S:(face?H/(view==='bust'?.75:.40)*(sex==='F'&&view!=='bust'?1.22:1):H/2.0)*zoom,yaw,pitch,center:face?(lo+up)/2-drop-(view==='bust'?.12:0):.93,centerY:face?(y0+y1)/2:0,x0:0,x1:W});return o};
