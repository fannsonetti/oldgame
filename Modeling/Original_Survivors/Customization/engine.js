/* Rig evaluation, continuous aging and software rasteriser. Shared by the viewer and the offline checks. No DOM. */
(function(root){
const C=root.Compositor||require('./compositor.js').Compositor,{line,smooth}=C,{min,max}=Math,p=a=>max(a,0);
/* ---- age curves, one continuous range 20-90 ---- */
const AGE={
 spine:y=>line([[20,1.077],[34,1],[58,.868],[75,.79],[90,.715]],y),       // trunk length
 neck: y=>line([[20,1.084],[34,1],[58,.866],[75,.81],[90,.75]],y),
 shoulder:y=>line([[20,.0224],[34,0],[58,-.036],[75,-.039],[90,-.046]],y),
 frame:y=>line([[20,-.56],[34,0],[58,.96],[74,.95],[90,.7]],y),           // weight distribution key
 loss: y=>smooth(42,92,y),                                                // muscle loss
 bend: y=>smooth(44,96,y)};                                               // spinal curvature
const BEND={Spine:10,Chest:17,Neck:11,Head:-27};                          // degrees at full curvature
const LEG={M:[.997838,.065596,-.002583,.3673469,.0870032],F:[.858810,.045155,-.002017,.3325698,.0787665]};
/* v: 0-5 primary (height, weight, muscle, masculinity, femininity, age), 6-29 fine controls 01-24 */
const KEYS={
 '06  Neck thickness':v=>.42*v[11]+.36*p(v[11]),'Neck overlap':v=>p(v[11]),'Nape clearance':v=>min(v[7],0),
 '07  Shoulder width':v=>min(v[12],0)+.46*p(v[12]),'08  Chest width':v=>v[13],'09  Chest depth':v=>.34*v[14]+.39*p(v[14]),
 '11  Waist width':v=>.44*v[16]+.42*p(v[16]),'12  Hip width':v=>.20*v[17]+.22*p(v[17]),'Hip taper':v=>min(v[17],0),
 '14  Upper arm thickness':v=>.43*v[19]+.26*p(v[19])-.17*AGE.loss(v[5]),'16  Forearm thickness':v=>.43*v[21]+.26*p(v[21])-.13*AGE.loss(v[5]),
 'Axilla clearance':v=>min(v[18],0),'19  Thigh thickness':v=>.41*v[24]+.22*p(v[24])-.15*AGE.loss(v[5]),'21  Calf thickness':v=>.41*v[26]+.22*p(v[26])-.15*AGE.loss(v[5]),
 'Hem allowance':v=>min(v[24],0),'23  Muscularity':v=>v[28],'24  Body fat':v=>.33*v[29]+.67*p(v[29]),
 'Build | Fullness':v=>p((v[1]-50)/50),'Build | Lean':v=>p((50-v[1])/50),
 'Build | Muscle':v=>p((v[2]-50)/50)*(1-.6*AGE.loss(v[5])),'Build | Light frame':v=>min(1.25,p((50-v[2])/50)+.6*AGE.loss(v[5])),
 'Frame | Masculinity':v=>v[3]/100,'Frame | Femininity':v=>v[4]/100,'Frame | Adult age':v=>AGE.frame(v[5]),
 'Age | Settle Lark':(v,b)=>b==='Lark'?AGE.bend(v[5]):0,
 'Age | Settle Tor':(v,b)=>b==='Tor'?AGE.bend(v[5]):0,
 'Age | Settle Original':(v,b)=>b==='Original'?AGE.bend(v[5]):0,
 'Fit | Nape':v=>min(1,.005*v[3]+.009*p(v[2]-50)+.003*p(50-v[1])+.015*p(34-v[5]))};
function drive(v,sex,names){
 const s={},L=LEG[sex],set=(n,x=1,y=1,z=1,loc)=>s[names.indexOf(n)]=[x,y,z,...(loc||[0,0,0])];
 const len=(i,a,b)=>1+a*v[i]+b*p(v[i]),head=1+.43*v[7]+.46*p(v[7]);
 set('Spine',1,len(15,.66,.82)*AGE.spine(v[5]));set('Neck',1,len(10,.4,1.05)*AGE.neck(v[5]));
 set('Head',head*len(8,.34,.14),head*len(9,.3,.18),head);
 const sh=max(.36,len(12,.36,.56)+.32*v[13]+.155*p(v[28])+.23*p(v[29])+.07*p(v[19])+.0036*(v[2]-50)+.0048*p(v[1]-50)+.0016*min(v[1]-50,0)+.0036*v[3]-.00125*v[4]+AGE.shoulder(v[5])+.0012*p(50-v[2]));
 const hip=.009*v[17]+.057*p(v[17])+.047*p(v[24])+.041*p(v[26])+.042*p(v[27])+.01*p(v[28])+.015*p(v[29])+.00054*p(v[1]-50)+.00032*p(v[2]-50)+.00032*v[4]+.00004*v[3];
 const hand=len(22,.5,.75),foot=len(27,.4,.65),th=len(23,.39,.33),ca=len(25,.45,.38);
 for(const[S,g]of[['L',-1],['R',1]]){set('Shoulder.'+S,1,sh);set('UpperArm.'+S,1,len(18,.46,.39));set('LowerArm.'+S,1,len(20,.48,.51));set('Hand.'+S,hand,hand,hand);
  set('UpperLeg.'+S,1,th,1,[g*L[0]*hip,L[1]*hip,L[2]*hip]);set('LowerLeg.'+S,1,ca);set('Foot.'+S,foot,foot,foot)}
 const tall=(1+.39*v[6]+.11*p(v[6]))*(1+(v[0]-50)*.0046);
 return{s,scale:[1,1,tall],lift:tall*(L[3]*(th-1)+L[3]*(ca-1)+L[4]*(foot-1))}}
const row=(A,b,i)=>A[3*i]*b[0]+A[3*i+1]*b[1]+A[3*i+2]*b[2];
const mm=(A,B)=>A.map((_,k)=>row(A,[B[k%3],B[k%3+3],B[k%3+6]],k/3|0));
function pose(m,v,sex){
 const D=drive(v,sex,m.names),bend=AGE.bend(v[5]),B=[];
 m.bones.forEach(([parent,full,h,R],i)=>{
  const P=B[parent],s=D.s[i]||[1,1,1,0,0,0],a=(BEND[m.names[i]]||0)*bend*Math.PI/180,c=Math.cos(a),n=Math.sin(a);
  let M=Array(9).fill(0).map((_,j)=>{let q=0;for(let k=0;k<3;k++)q+=R[3*(j/3|0)+k]*R[3*(j%3)+k]*s[k];return q});
  if(a)M=mm([1,0,0,0,c,-n,0,n,c],M);
  const W=a?[1,0,0,0,c,-n,0,n,c]:null,Q=P?(W?mm(P.Q,W):P.Q):(W||[1,0,0,0,1,0,0,0,1]);
  const A=P?mm(full?P.A:P.Q,M):M,t=[0,1,2].map(r=>(P?row(P.A,h,r)+P.t[r]:h[r])+row(R,s.slice(3),r)-row(A,h,r));
  B.push({A,t,Q})});
 return{B,scale:D.scale,lift:D.lift,id:m.id}}
function skin(part,v,P){
 const a=part.base.slice();for(const k in part.keys){const w=KEYS[k]?KEYS[k](v,P.id):0;if(w){const d=part.keys[k];for(let j=0;j<d.length;j+=2)a[d[j]]+=w*d[j+1]}}
 const o=new Float64Array(a.length);part.weights.forEach((w,i)=>{const b=a.slice(3*i,3*i+3);
  for(let j=0;j<w.length;j+=2){const{A,t}=P.B[w[j]];for(let r=0;r<3;r++)o[3*i+r]+=w[j+1]*(row(A,b,r)+t[r])}
  for(let r=0;r<3;r++)o[3*i+r]*=P.scale[r];o[3*i+2]+=P.lift});return o}

/* draws one character. parts: [{part,tex(name)->{w,h,data}}], cam: {cx,cy,S,yaw,pitch,center,x0,x1} */
function draw(buf,z,W,H,list,cam){
 const ca=Math.cos(cam.yaw),sa=Math.sin(cam.yaw),ce=Math.cos(cam.pitch),se=Math.sin(cam.pitch),S=cam.S,Y=cam.centerY||0;
 for(const{part,pts:src,tex}of list){const q=new Float64Array(src.length);
  for(let i=0;i<src.length;i+=3){const x=src[i],y=src[i+1]-Y,h=src[i+2]-cam.center,dep=x*sa-y*ca;q[i]=cam.cx+S*(x*ca+y*sa);q[i+1]=cam.cy-S*(h*ce-dep*se);q[i+2]=S*(dep*ce+h*se)}
  for(const name in part.tris){const T=tex(name);if(!T)continue;const tw=T.w,th=T.h,td=T.data;
   for(const t of part.tris[name]){const a=t[0]*3,b=t[1]*3,c=t[2]*3,x=q[a],y=q[a+1],d=q[a+2],u=q[b]-x,l=q[b+1]-y,r=q[b+2]-d,U=q[c]-x,L=q[c+1]-y,R=q[c+2]-d,det=u*L-U*l;if(Math.abs(det)<1e-4)continue;
    const nx=l*R-r*L,ny=r*U-u*R,sg=det>0?1:-1,light=.70+.52*max(0,sg*(-.38*nx-.65*ny+.65*det)/Math.hypot(nx,ny,det));
    const X0=max(Math.ceil(cam.x0),Math.ceil(x+min(0,u,U))),X1=min(Math.ceil(cam.x1)-1,x+max(0,u,U)),Y0=max(0,Math.ceil(y+min(0,l,L))),Y1=min(H-1,y+max(0,l,L));
    for(let j=Y0;j<=Y1;j++)for(let i=X0;i<=X1;i++){const B=((i-x)*L-(j-y)*U)/det,G=((j-y)*u-(i-x)*l)/det,A=1-B-G;if(A<-1e-6||B<-1e-6||G<-1e-6)continue;
     let k=j*W+i;const e=d+r*B+R*G;if(e<=z[k])continue;
     const tx=min(tw-1,max(0,Math.floor(tw*(A*t[3]+B*t[5]+G*t[7])))),ty=min(th-1,max(0,Math.floor(th*(1-(A*t[4]+B*t[6]+G*t[8]))))),s=(ty*tw+tx)*4;
     z[k]=e;k*=4;buf[k]=td[s]*light;buf[k+1]=td[s+1]*light;buf[k+2]=td[s+2]*light;buf[k+3]=255}}}}}
root.Engine={AGE,BEND,KEYS,LEG,drive,pose,skin,draw};
})(typeof module!=='undefined'&&module.exports?module.exports:globalThis);
