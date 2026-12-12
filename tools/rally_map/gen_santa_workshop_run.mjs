// Clockwise lap (x east, z south). Distances and heights in metres.
//       /------v---^---- launch ----. Floe Hop
//       |                           | lake
// works @                           | Santa
//       |                           | chimney
//  grid |                           | mill
//       '----- S ---- canal --------'
//           (oven)
import {writeFileSync} from 'node:fs'
const pi=Math.PI, rad=pi/180, {cos,sin,hypot}=Math
const round=x=>Math.round(x*1000)/1000
const road=()=>({points:[],sections:[],surfaceZones:[],ramps:[],gaps:[],checkpoints:[],respawns:[],itemBoxes:[]})
const t={version:1,id:"santa_workshop_run",nameEn:"Santa's Workshop Run",nameZh:"聖誕老公公的玩具工廠",startU:5,grid:{columns:3,rowSpacing:7.5,columnSpacing:5.5,firstRowGap:6},vergeMaxDistance:16,...road(),elements:[],routes:[],landmarks:[]}
let x=0,z=0,y=12,h=0,s=0,w=22
const P=t.points, S=[], u=()=>P.length-1
function put(bank=0){P.push({x,y,z,w,bank});S.push(s)}
put()
function line(d,n=Math.max(1,Math.round(d/21)),end=w){
 const W=w
 for(let i=1;i<=n;i++){s+=d/n;x+=sin(h)*d/n;z-=cos(h)*d/n;w=W+(end-W)*i/n;put()}
}
function turn(deg,r,n,b=.20){
 const da=deg*rad/n,sg=Math.sign(da)
 P.at(-1).bank=-sg*b*.45
 for(let i=1;i<=n;i++){
 x+=sg*r*(cos(h)-cos(h+da));z+=sg*r*(sin(h)-sin(h+da));h+=da;s+=Math.abs(da*r);put(-sg*b*(i===n?.45:1))
 }
}
function grade(a,b,Y){for(let i=a;i<=b;i++)P[i].y=y+(Y-y)*(S[i]-S[a])/(S[b]-S[a]);y=Y}
function zone(surface,u0,u1,latMin=-1,latMax=1,r=t){r.surfaceZones.push({u0,u1,surface,latMin,latMax})}
function el(kind,id,u0,values,latMin=-1,latMax=1,u1,route,note){t.elements.push({id,kind,u0,u1,latMin,latMax,values,route,note})}
function mark(id,kind,x,y,z,heading,height,note){t.landmarks.push({id,kind,x,y,z,heading,height,note})}
function section(id,nameEn,nameZh,vergeGround,kinds,surface='road',ceiling=0,lights='',vergeLimit=16,r=t){
 const dressing=kinds.map(([kind,side,spacing,offset,from=0,to=1,note])=>({kind,side,offset,depth:spacing?2:5,density:spacing ? .88 : .65,spacing,from,to,clearMargin:Math.min(7,offset),note}))
 r.sections.push({id,nameEn,nameZh,u0:r.sections.at(-1)?.u1??0,u1:r.points.length-1,surface,leftEdge:'verge',rightEdge:'verge',vergeLimit,vergeGround,dressing,ceiling,lights})
}
const L='left',R='right',B='both'
line(110,5);line(30,2,18)
section('parade','Midnight Send-Off','午夜歡送大道','snow',[
 ['crowd',B,0,10,0,.89],['flags',B,10,8],['bunting',B,20,9],['lampPosts',B,16,8],['garland',B,7,11]])
line(25,2,16);const F=u()
// First storey follows an oval around the loading floor. Second coil passes over it.
const coil=(rx,rz,n)=>{
 for(let i=1;i<=n;i++){
 const a=2*pi*i/n,xx=rx*(1-cos(a)),zz=-165-rz*sin(a)
 s+=hypot(x-xx,z-zz);x=xx;z=zz;h+=2*pi/n;put(-.19)
 }}
coil(50,44,18);const spiral=u()
grade(F,spiral,24)
section('works','Three-Deck Toy Works','三層玩具工坊','rock',[
 ['lights',B,6,8],['giftStacks',L,11,10,0,.47],['giftStacks',R,11,10,.52,.9],['boughs',B,13,9],['garland',B,8,8]],'road',6.5,'warm',14)
coil(44,50,18);const top=u()
grade(spiral,top,36)
section('tree','Treetop Corkscrew','星光聖誕樹螺旋坡','snow',[
 ['lights',B,6,8],['boughs',R,9,9],['garland',L,9,9],['giftStacks',L,14,11,0,.32],['lanterns',B,12,9]],'road',0,'',15)
mark('fir','christmasTree',48,10,-165,pi,49,'Hollow fir. Coil the road through a ribbon of lights around its trunk. Gold star aligns with finish.')
el('spinBlade','peppermint',spiral+4,{arms:2,omega:1.2,length:4.1,thick:.42},-1,-1)

line(65,4);const a0=u()
line(28,2,18);const D=u()
t.sections.at(-1).u1=D
mark('elves','workshop',0,12,-165,pi,36,'Glass cutaway. Triple crossing at 12 / 24 / 36. Stacked wrapping lines around the central fir.')
el('conveyor','intake',F-.9,{speed:6},-1,1,F+1.7)
el('rotatingDisc','sorter',F+14,{radius:6,omega:-.38})
el('conveyor','express',F+15,{speed:7,cross:-.6},-1,1,F+16.6)
el('trapdoor','rejects',F-1.25,{period:4,open:.16,warn:1,phase:.32},.54,1,F-.8)
el('conveyor','dispatch',top-.4,{speed:6},-1,1,top+1.4)
turn(150,43,8);turn(-120,43,6);turn(60,43,3)
const J=u(),a1=D+12
grade(D,J,10)
section('slalom','Snowman Switchbacks','雪人迴旋坡','snow',[
 ['snowmen',L,13,10,0,.45],['giftStacks',R,16,10,.53,.95],['snowBank',B,0,8,.55,1],['treeLine',L,9,15],['candyCanes',B,11,8,.57,1]])
zone('deepSnow',D+5,D+7,-1,-.76);zone('snow',D+10,D+13,.57,1)
el('snowballCannon','volley',D+5,{side:-1,period:8.5,speed:21,life:1.2,radius:.65,phase:.31})
line(17,1,20);line(17,1);line(30,1);line(15,1,17);line(15,1);const b0=u()
line(49,3,16);const K=u()
section('launch','Rocket Sleigh Ravine','火箭雪橇大峽谷','rock',[
 ['cliffLip',B,0,9,0,.25],['rocks',B,0,12,.36,.62],['flags',B,6,8,.36,.6],['lights',L,7,8],['bunting',B,12,10,0,.23]])
mark('sled','rocketSleigh',P[J+1].x,10,z-22,pi/2,14,'Sleigh runners frame the takeoff. Twin exhaust plumes point across the ravine.')
el('launchPad','liftoff',J+1.86,{vy:17.8,boost:1,boostSec:1.3},-1,1,J+2)
t.gaps.push({u0:J+2,u1:J+3})
for(const [i,d] of [-.45,.45].entries())el('boostRing','aurora'+i,J+3.04,{height:6,radius:5.4,boost:.86,boostSec:1.1},d,d)
turn(90,41,4,.24);line(54,3);const b1=u()
section('lake','Mirrorbell Lake','銀鈴冰湖','frozen',[
 ['iceShore',L,0,10],['lights',L,10,9],['treeLine',L,12,15],['snowmen',L,18,9],['lanterns',B,8,8,.88,1]],'ice',0,'',13)
zone('icing',K+.5,K+1.8,-1,-.2);zone('icing',K+2.6,K+3.6,.4,1)
for(let i=0;i<3;i++)zone('boost',K+4.25+i*.72,K+4.54+i*.72,-.34,.34)
mark('chalet','lakeLodge',x+33,9,z-62,-pi/2,17,'Music box chalet with a silver bell on each gable.')
line(62,4);grade(b1,u(),21);const belly=u()
line(16,1);line(13,1);line(32,2)
section('santa','Santa’s Buckle Leap','聖誕老公公的金帶扣','snow',[
 ['giftStacks',B,11,11,0,.36],['boughs',B,8,9,.35,.6],['lights',B,6,8,.4,1],['garland',B,9,10,.77,1]])
mark('nick','santa',x,6,P[belly+1].z,0,43,'Facing north. Open sack feeds a striped belt ramp. Left mitten waves over east edge. Split buckle on round belly. Boots frame the space below the jump.')
el('swingArm','mitten',belly-1.7,{length:6.8,amp:1.55,baseAngle:pi/2,period:4.8,thick:.85,phase:.14},-1,-1)
t.ramps.push({u0:belly+.16,u1:belly+1,pitch:.32})
t.gaps.push({u0:belly+1,u1:belly+2})
const tunnel=u()
line(15,1);const c0=u()
line(56,3);const V=u()
grade(tunnel,V,10)
section('flue','Chimney Express','煙囪快線','rock',[
 ['lanterns',L,8,8],['lights',B,6,9],['garland',L,12,10],['boughs',B,16,10,0,.26]],'road',7,'cool')
el('icicle','frost',V-1.5,{period:3.6,warn:1.3,radius:1.8,phase:.52},-.58,-.58)
turn(90,41,4);line(64,3);const c1=u()
grade(V,c1,3)
line(46,2);const bridge=u();line(10,1);line(14,1)
turn(38,41,2);turn(-76,41,4);turn(38,41,2)
const T=u()
grade(bridge+1,T,0)
section('village','Gingerbread Quays','薑餅糖霜港','grass',[
 ['cottages',L,18,14,0,.56],['bushes',L,0,9,0,.56],['candyCanes',L,9,8,0,.56],['lampPosts',R,10,8,.52,1],['cottages',R,17,13,.57,1],['garland',R,9,10,.64,1]])
mark('bakery','gingerbreadVillage',P[bridge].x,2,z+35,0,21,'Canal runs north–south underneath hinged wafer deck. Clockwork ovens and gumdrop roofs.')
el('giftBox','bonbon',V+3,{radius:1,respawn:6},-.68,-.68)
t.gaps.push({u0:bridge,u1:bridge+1})
el('launchPad','waferHop',bridge-.22,{vy:9.8,boost:.2,boostSec:.45},-1,1,bridge)
el('drawbridge','wafer',bridge,{period:4.8,down:.85,phase:.08},-1,1,bridge+1)
zone('oil',bridge+2,bridge+3.2,.46,1);zone('jelly',bridge+5,bridge+6,-1,-.75)
el('giftBox','truffle',T-2.2,{radius:1.2,respawn:7},.72,.72)
line(x-29,undefined,18);const home=u()
turn(90,29,4,.22);grade(T,u(),12)
section('home','Carol Corner','頌歌彎道','snow',[['crowd',R,0,10],['lanterns',R,9,8],['flags',B,12,9,.72,1],['treeLine',R,10,12]])
if(hypot(x,z)>1e-6)throw Error([x,z])
P.pop();P[0].w=20
console.log({F,top,a0,D,a1,J,b0,K,b1,belly,tunnel,c0,V,c1,bridge,T,spiral,N:u()+1,s})

const gates=us=>us.map(u=>({u}))
t.checkpoints=gates([8,16,26,37,a0-.5,D+5,a1+.5,J+1,b0-.4,b1+.4,c0-.4,c1+.4,105.7,118,1].sort((a,b)=>a-b))
t.respawns=gates([5.5,12,18,29,36,44,D,D+8,D+10.6,J-.6,J+4,K+1,b1+.5,belly-.7,tunnel+.2,V+1,V+5.9,c1,T-3,home])

function fork(id,nameEn,nameZh,kind,sign,fromU,toU,risk,coords,ground,kinds,ceiling=0){
 const r={...road(),id,nameEn,nameZh,kind,sign,fromU,toU,risk,gainMin:1,gainMax:({chute:1.5,floe:3.5,mill:3.1})[id]}
 const start=P[fromU],end=P[toU]
 r.points=coords.map(([dx,dz,w=9],i)=>({x:start.x+dx,y:start.y+(end.y-start.y)*i/(coords.length-1),z:start.z+dz,w}))
 section(id,nameEn,nameZh,ground,kinds,'road',ceiling,ceiling?'warm':'',id==='chute'?13:11,r)
 r.checkpoints=gates([1.5,coords.length-2.5]);r.respawns=gates([.65,coords.length-2])
 r.itemBoxes.push({u:coords.length-2.3,lateral:.1,risky:true})
 t.routes.push(r);return r
}
const a=fork('chute','Oven Express','烤箱快線','tunnel','EXPRESS',106,117,.86,[
 [0,-1,12],[-20,8.5],[-41,17],[-64,21],[-88,25],[-111,26],[-132,23],[-153,12.6],[-172,1,12]],'rock',
 [['lights',L,6,7,.21,.8],['giftStacks',L,10,9,.25,.75],['lanterns',L,8,7,.21,.8]],6)
zone('mud',2.25,3.1,-1,-.55,a)
el('conveyor','oven',0,{speed:12},-1,1,8,'chute')
zone('boost',1,2,-1,1,a)
zone('boost',4,5,-1,1,a)
zone('boost',6,7,-1,1,a)
zone('slush',5.48,5.645,-1,1,a)
const b=fork('floe','Floe Hop','浮冰跳台','jump','THIN ICE',b0,b1,.91,[
 [0,1,12],[18,12],[34,28],[46,41],[55,51],[68,66],[81,80],[90,95,12]],'frozen',
 [['iceShore',B,0,7,.24,.7],['flags',B,6,7,.27,.43],['lights',B,5,7,.63,.8]])
b.ramps.push({u0:2.15,u1:3,pitch:.29});b.gaps.push({u0:3,u1:4})
zone('slush',1.4,2.1,.35,1,b)
zone('slush',5.02,5.126,-1,1,b)
const c=fork('mill','Molasses Mill','糖蜜水車','factory','SYRUP',c0,c1,.82,[
 [-6,0,9],[-17,17],[-31,33],[-46,47],[-58,59],[-74,71],[-89,81,8],[-105,91,8]],'grass',
 [['bunting',B,8,7,.28,.71],['cottages',R,12,8,.34,.7],['candyCanes',B,8,7,.27,.74]])
el('conveyor','rollers',2,{speed:10.8},-1,1,5,'mill')
zone('jelly',2.1,2.8,-1,-.2,c)
c.points.forEach((p,i)=>p.y=[P[c0].y,15,11,7,4,3,3,3][i])
el('launchPad','millhop',4.6,{vy:11,boost:.3},-1,1,4.85,'mill')
t.gaps.unshift({u0:47,u1:48})
el('movingPlatform','shuttle',47,{length:15.5,period:3.3,phase:.5},-1,1,48)
el('launchPad','loading',46.7,{vy:13.4,boost:.8},-1,1,47)
// Add belts last to preserve stable seeded hazard indices.
el('conveyor','wrap',11,{speed:7.7},-1,1,17)
el('conveyor','ribbon',32,{speed:7.7},-1,1,39)
for (const u of [6.2,18,28,40,53,61,72.4,80.2,84,94,100,112,119]) {
 for(const lateral of [-.57,0,.57])t.itemBoxes.push({u,lateral,risky:false})
}
writeFileSync(new URL('./santa_workshop_run.json',import.meta.url),JSON.stringify(t,(k,v)=>typeof v==='number'?round(v):v,2)+'\n')