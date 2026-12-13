// Santa's Workshop Run v2. Natural terrain layering: hill-bore tunnel, carved snow spiral round the giant fir, ice-ledge ridge,
// snowman switchbacks, timber trestle crossing (figure-8 centre), ravine drop to a lower terrace, frozen lake, Santa, chimney tunnel, village canal.
// node gen_santa_workshop_run.mjs [out.json]
import {writeFileSync} from 'node:fs'
import {dense,at,pchip,round} from './gen2_lib.mjs'
import {plan} from './gen2_plan.mjs'
import {content} from './gen2_content.mjs'
const out=process.argv[2]||'.local/work/santa2.json'
const pi=Math.PI,{hypot,abs,sign,min,max,atan2}=Math
const T=plan()
const closedWp=T.wp.slice()
const D=dense(closedWp,true,1),L=D.total
const nameS={};{let i=0;for(const w of closedWp){const p=D.d.findIndex((q,j)=>j>=i&&hypot(q.x-w.x,q.z-w.z)<1e-6);if(p>=0){i=p;if(w.name)nameS[w.name]=D.d[p].s}}}
// self-crossing search (upper = rising order later in the lap is irrelevant: we find both)
let cross=null
{const d=D.d;for(let i=0;i<d.length;i+=2)for(let j=i+80;j<d.length;j+=2){if(d[j].s-d[i].s>L-80)continue;if(hypot(d[i].x-d[j].x,d[i].z-d[j].z)<2.2){cross={a:d[i].s,b:d[j].s};break}}if(cross)console.error('crossing at s',cross.a.toFixed(0),cross.b.toFixed(0))}
const A=(n,o=0)=>{if(!(n in nameS))throw Error('no anchor '+n);return nameS[n]+o}
const xa=cross.a,xb=cross.b

// ---------- hard pins and control point sampling
const SP=19
const GAP_LEN=27,BUCKLE=14,CANALGAP=14
const gapRavine=A('launch',8),gapBuckle=A('belly',2),gapCanal=A('canal',46)
const pins=[0,gapRavine,gapRavine+GAP_LEN,gapBuckle,gapBuckle+BUCKLE,gapCanal,gapCanal+CANALGAP,L].sort((a,b)=>a-b)
const SS=[]
for(let i=0;i<pins.length-1;i++){const a=pins[i],b=pins[i+1],n=max(1,Math.round((b-a)/SP));for(let k=0;k<n;k++)SS.push(a+(b-a)*k/n)}
const N=SS.length
const uOf=s=>{s=((s%L)+L)%L;let lo=0,hi=N-1;while(hi-lo>1){const m=(lo+hi)>>1;if(SS[m]<=s)lo=m;else hi=m};if(s>=SS[N-1])return N-1+(s-SS[N-1])/(L-SS[N-1]);return lo+(s-SS[lo])/(SS[lo+1]-SS[lo])}
const uI=s=>{const u=Math.round(uOf(s));return u>=N?N:u}   // integer snap (section bounds)
const S=(n,o=0)=>A(n,o)

// ---------- heights and widths
const yk=[['start',10],['portal',10],['boreEnd',14],['rampEnd',34],['ledge0',36],['ledgeEnd',33],['sbEnd',20],['x1pre',18]]
yk.push([null,15.5,xa+0]) // upper deck at the crossing
const yKeys=[['start',10],['portal',10],['boreEnd',14],['rampEnd',34],['ledge0',35.5],['ledgeEnd',33],['sbEnd',20],['x1pre',18],
 ['upper',18.5,xa],['launch',16.5],['land',10.5,A('land',0)],['lakeEnd',10.5],['santa',11],['belly',21],['flue0',19],['flue1',14],['lower',7.2,xb],['under',3],['canal',2],['canal2',2],['canal3',3],['home0',6]]
const ykeys=[[0,10]]
for(const k of yKeys){const s=k[2]!==undefined?k[2]:A(k[0]);ykeys.push([s,k[1]])}
ykeys.push([L,10]);ykeys.sort((a,b)=>a[0]-b[0])
const fy=pchip(ykeys)
const wKeys=[['start',22],['portal',20],['boreEnd',14],['rampEnd',13],['ledgeEnd',16],['sbEnd',17],['x1pre',16],['x1post',15],['launch',20],['land',20],['lake',21],['santa',16],['belly',17],['flue0',15],['flue1',15],['under',17],['canal',18],['canal2',18],['canal3',20],['home0',22]]
const wk=[[0,22],...wKeys.map(([n,w])=>[A(n),w]),[L,22]].sort((a,b)=>a[0]-b[0])
const fw=pchip(wk)
// bank from curvature
const kap=s=>{const e=6,a=at(D,s-e,true),b=at(D,s,true),c=at(D,s+e,true);const h1=atan2(b.x-a.x,-(b.z-a.z)),h2=atan2(c.x-b.x,-(c.z-b.z));let d=h2-h1;while(d>pi)d-=2*pi;while(d<-pi)d+=2*pi;return d/(2*e)}
const bank=s=>{let t=0;for(let o=-24;o<=24;o+=8)t+=kap(s+o);t/=7;return -Math.max(-.2,Math.min(.2,8*t))}

const t={version:1,id:'santa_workshop_run',nameEn:"Santa's Workshop Run",nameZh:'聖誕老公公的玩具工廠',startU:0,grid:{columns:3,rowSpacing:7.5,columnSpacing:5.5,firstRowGap:6},vergeMaxDistance:16,
 points:[],sections:[],surfaceZones:[],ramps:[],gaps:[],checkpoints:[],respawns:[],itemBoxes:[],elements:[],routes:[],landmarks:[]}
for(const s of SS){const p=at(D,s,true);t.points.push({x:p.x,y:fy(s),z:p.z,w:fw(s),bank:bank(s)})}
const lineS=0+80 // the start line is 80 m after the spline start (the grid wraps behind it)
t.startU=uOf(lineS)

// ---------- helpers
const u=uOf
function section(id,en,zh,from,ground,kinds,surface='road',ceiling=0,lights='',vergeLimit=15,edges={}){
 const dressing=kinds.map(([kind,side,spacing,offset,f=0,to=1,note])=>({kind,side,offset,depth:spacing?2:5,density:spacing?.88:.65,spacing,from:f,to,clearMargin:Math.min(7,offset),note}))
 t.sections.push({id,nameEn:en,nameZh:zh,u0:from,u1:0,surface,leftEdge:edges.left||'verge',rightEdge:edges.right||'verge',vergeLimit,vergeGround:ground,dressing,ceiling,lights})
}
const zone=(surface,s0,s1,latMin=-1,latMax=1,r=t)=>r.surfaceZones.push({u0:u(s0),u1:u(s1),surface,latMin,latMax})
const el=(kind,id,s0,values,latMin=-1,latMax=1,s1,route,note)=>t.elements.push({id,kind,u0:u(s0),u1:s1===undefined?undefined:u(s1),latMin,latMax,values,route,note})
const mark=(id,kind,x,y,z,heading,height,note)=>t.landmarks.push({id,kind,x:round(x),y,z:round(z),heading,height,note})
const L_='left',R_='right',B='both'
const G={t,u,uI,A,S,L,SS,N,D,fy,fw,section,zone,el,mark,xa,xb,at,GAP_LEN,BUCKLE,CANALGAP,gapRavine,gapBuckle,gapCanal,L_,R_,B,round,pchip,dense,lineS}
content(G);finish()
function finish(){
 // close sections
 t.sections.sort((a,b)=>a.u0-b.u0)
 for(let i=0;i<t.sections.length;i++)t.sections[i].u1=i+1<t.sections.length?t.sections[i+1].u0:N
 writeFileSync(out,JSON.stringify(t,(k,v)=>typeof v==='number'?round(v):v,2)+'\n')
 console.error('lap',L.toFixed(0),'m',N,'points')
}
