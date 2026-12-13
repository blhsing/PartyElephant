import {TREE} from './gen2_plan.mjs'
export function content(G){
if(process.env.ANCH)console.error(JSON.stringify({L:G.L,xa:G.xa,xb:G.xb,a:Object.fromEntries(["portal","boreEnd","rampMid","rampEnd","ledge0","ledgeEnd","sbEnd","x1pre","x1","x1post","launch","land","lake","lakeEnd","santa","belly","flue0","flue1","under","canal","canal2","canal3","home0"].map(n=>[n,Math.round(G.A(n))]))}))
const {t,u,uI,A,L,N,section,zone,el:el0,mark,xa,xb,at,D,fy,gapRavine,gapBuckle,gapCanal,GAP_LEN,BUCKLE,CANALGAP,L_,R_,B,lineS}=G
const HZ=new Set(["spinBlade","swingArm","snowballCannon","icicle","giftBox","trapdoor","drawbridge","movingPlatform"]);const hz=[];
const el=(kind,id,s0,...r)=>{if(HZ.has(kind))hz.push(s0);return el0(kind,id,s0,...r)}
const hd=s=>{const p=at(D,s,true);return Math.atan2(p.hx,-p.hz)}
const P=s=>at(D,s,true)
// ---------------- sections (start anchors; ends follow the next start)
const sup=(kind,side,from,to,note,offset=0,depth=10)=>[kind,side,0,offset,from,to,note]
section('parade','Midnight Send-Off','午夜歡送大道',0,'snow',[
 ['crowd',B,0,10,0,.9],['flags',B,10,8],['bunting',B,20,9],['lampPosts',B,16,8],['garland',B,7,11],['snowBank',B,0,8,0,1,'meadow, flat, no structure']])
section('bore','Pine Hill Bore','松丘隧道',uI(A('portal')),'rock',[
 ['tunnelPortal',B,0,0,0,.12,'support: rock portal cut into the foot of the fir hill, snow cap, bunting arch, lit lanterns'],
 ['hillside',B,0,6,0,1,'support: the road is bored through the hill; the hill (about 30 m) sits above; show its slope beyond the portal'],
 ['lights',B,6,6],['tunnelPortal',B,0,0,.88,1,'exit portal on the north side, icicles on the lintel']],'road',7,'warm',12)
section('ramp','Treetop Snow Ramp','星光聖誕樹雪坡',uI(A('boreEnd')),'snow',[
 ['hillside',R_,0,5,0,1,'support: clockwise spiral carved into the fir hill; the INSIDE (right) is the hill wall, snow-covered rock, firs on terraces'],
 ['embankment',L_,0,6,0,1,'support: the OUTSIDE (left) is a packed-snow embankment with a soft lip, plain snow slope down to the meadow, NO pillars, no deck, no building'],
 ['lights',B,6,8],['boughs',R_,9,9],['garland',L_,9,9],['lanterns',B,12,9],['giftStacks',L_,14,11,0,.3],['treeLine',L_,10,14,.1,1]],'road',0,'',12)
section('ledge','Aurora Ice Ledge','極光冰岸',uI(A('rampEnd')),'frozen',[
 ['cliffShelf',L_,0,5,0,1,'support: the road runs on a rock shelf; left side is a real cliff drop of about 20 m to the snow bowl, with ice-blue rock face and icicle fringe'],
 ['iceLedge',B,0,6,0,1,'support: ice ledge: frozen shelf, blue ice lip'],
 ['hillside',R_,0,6,0,1,'support: right side climbs back into the hill, firs and boulders'],
 ['lights',R_,8,8],['rocks',L_,0,9,.2,.7],['flags',R_,12,8,.1,.5],['lanterns',R_,10,8,.5,1]],'road',0,'',15,{left:'open'})
section('slalom','Snowman Switchbacks','雪人迴旋坡',uI(A('ledgeEnd')),'snow',[
 ['hillside',B,0,6,0,1,'support: switchbacks cut into a snowy hillside; uphill side hill wall, downhill side snow embankment'],
 ['snowmen',L_,13,10,0,.45],['giftStacks',R_,16,10,.53,.95],['snowBank',B,0,8,.55,1],['treeLine',L_,9,15],['candyCanes',B,11,8,.57,1]],'road',0,'',15)
section('trestle','Candy Trestle Crossing','糖枝木橋',uI(A('sbEnd')),'snow',[
 ['embankment',B,0,5,0,.62,'support: the road comes down on a snow embankment'],
 ['trestleBridge',B,0,0,.62,1,'support: ONE timber trestle bridge (candy-striped rail posts are NOT guardrails: use low fence-posts only at the ends) carrying the road about 10 m over the lower road; 2 or 3 plain timber bents, snow banked up the abutments; the lower road passes beneath'],
 ['firs',B,0,10,0,1],['lanterns',B,9,8],['bunting',B,14,9,.5,1]],'road',0,'',13)
section('ravine','Rocket Sleigh Ravine','火箭雪橇大峽谷',uI(xa+32),'rock',[
 ['cliffLip',B,0,9,.18,.5,'support: natural rock lip; the ravine is a real cliff gap, the landing is a lower snow terrace about 5 m down'],
 ['cliffFace',B,0,12,.2,.6,'ravine walls: rock faces with ice streaks'],
 ['rocks',B,0,12,.36,.62],['flags',B,6,8,.36,.6],['lights',L_,7,8],['bunting',B,12,10,0,.23]],'road',0,'',14)
section('lake','Mirrorbell Lake','銀鈴冰湖',uI(A('land',36)),'frozen',[
 ['iceShore',L_,0,10],['lights',L_,10,9],['treeLine',L_,12,15],['snowmen',L_,18,9],['lanterns',B,8,8,.88,1],['hillside',R_,0,6,0,1,'support: low frozen shore, road on natural ground']],'ice',0,'',13)
section('santa','Santa’s Buckle Leap','聖誕老公公的金帶扣',uI(A('lakeEnd',10)),'snow',[
 ['hillside',B,0,6,0,.8,'support: the road climbs the hill Santa sits on (snow slope under the sack ramp), NOT a deck'],
 ['giftStacks',B,11,11,0,.36],['boughs',B,8,9,.35,.6],['lights',B,6,8,.4,1],['garland',B,9,10,.77,1]],'road',0,'',15)
section('flue','Chimney Express','煙囪快線',uI(A('belly',30)),'rock',[
 ['tunnelPortal',B,0,0,0,.1,'brick chimney-flue portal, snow cap, a wreath'],
 ['hillside',B,0,6,0,1,'support: tunnel bored through the hill below Santa; hill slope above the portals'],
 ['lanterns',L_,8,8],['lights',B,6,9],['garland',L_,12,10],['boughs',B,16,10,0,.26]],'road',7,'cool',13)
section('village','Gingerbread Quays','薑餅糖霜港',uI(A('flue1',10)),'grass',[
 ['cottages',L_,18,14,0,.56],['bushes',L_,0,9,0,.56],['candyCanes',L_,9,8,0,.56],['lampPosts',R_,10,8,.52,1],['cottages',R_,17,13,.57,1],['garland',R_,9,10,.64,1],
 ['trestleBridge',B,0,0,.08,.2,'the lower road passes UNDER the Candy Trestle here: abutments and bents of the timber trestle, snowbanks, nothing else; the road bed is natural ground'],
 ['iceShore',B,0,12,.45,.62,'canal banks: frozen candy canal, gingerbread quay wall (low, not a rail)']],'road',0,'',14)
section('home','Carol Corner','頌歌彎道',uI(A('canal3')),'snow',[['crowd',R_,0,10],['lanterns',R_,9,8],['flags',B,12,9,.72,1],['treeLine',R_,10,12],['embankment',B,0,6,0,1,'support: road rises on a gentle snow embankment back onto the meadow']],'road',0,'',15)

// ---------------- strips are data in the design note (shared strip element not on main yet)
// ---------------- zones and elements
zone('deepSnow',A('ledgeEnd',50),A('ledgeEnd',62),-1,-.76);zone('snow',A('ledgeEnd',100),A('ledgeEnd',125),.57,1)
el('spinBlade','peppermint',A('boreEnd',190),{arms:2,omega:1.2,length:4.1,thick:.42},-1,-1)
el('snowballCannon','volley',A('ledgeEnd',45),{side:-1,period:8.5,speed:21,life:1.2,radius:.65,phase:.31})
el('launchPad','liftoff',gapRavine-4,{vy:17.8,boost:1,boostSec:1.3},-1,1,gapRavine)
t.gaps.push({u0:u(gapRavine),u1:u(gapRavine+GAP_LEN)})
for(const [i,d] of [-.45,.45].entries())el('boostRing','aurora'+i,gapRavine+GAP_LEN+1,{height:6,radius:5.4,boost:.86,boostSec:1.1},d,d)
zone('icing',A('land',50),A('land',64),-1,-.2);zone('icing',A('land',80),A('land',92),.4,1)
for(let i=0;i<3;i++)zone('boost',A('lake',8+i*14),A('lake',14+i*14),-.34,.34)
el('swingArm','mitten',gapBuckle-32,{length:6.8,amp:1.55,baseAngle:Math.PI/2,period:4.8,thick:.85,phase:.14},-1,-1)
t.ramps.push({u0:u(gapBuckle-12.5),u1:u(gapBuckle),pitch:.32})
t.gaps.push({u0:u(gapBuckle),u1:u(gapBuckle+BUCKLE)})
el('icicle','frost',A('flue1',-20),{period:3.6,warn:1.3,radius:1.8,phase:.52},-.58,-.58)
el('giftBox','bonbon',A('under',20),{radius:1,respawn:6},-.68,-.68)
t.gaps.push({u0:u(gapCanal),u1:u(gapCanal+CANALGAP)})
el('launchPad','waferHop',gapCanal-4,{vy:11,boost:.5,boostSec:.6},-1,1,gapCanal)
el('drawbridge','wafer',gapCanal,{period:4.8,down:.85,phase:.08},-1,1,gapCanal+CANALGAP)
zone('oil',gapCanal+30,gapCanal+55,.46,1);zone('jelly',gapCanal+80,gapCanal+104,-1,-.75)
el('giftBox','truffle',A('canal3',-25),{radius:1.2,respawn:7},.72,.72)
// ---------------- gates, respawns, item boxes
const gates=ss=>ss.map(s=>({u:u(s)}))
const gaps=[[gapRavine,gapRavine+GAP_LEN],[gapBuckle,gapBuckle+BUCKLE],[gapCanal,gapCanal+CANALGAP]]
const bad=c=>gaps.some(([a,b])=>c>a-3&&c<b+3)||hz.some(h=>h>c&&h<c+24)
const pick=c=>{for(let d=0;d<60;d+=2)for(const sg of [1,-1]){const x=c+sg*d;if(!bad(x))return x}return c}
const rs=[];for(let c=100;c<L-60;c+=80){rs.push(pick(c))}
t.respawns=gates(rs).map(r=>({...r,lateral:0}))
const cps=[];for(let c=lineS+75;c<L-10;c+=150)cps.push(c)
t.checkpoints=gates(cps)
for(let c=40;c<L;c+=120){let x=c;for(let d=0;d<30;d+=3){if(!gaps.some(([a,b])=>x+d>a-8&&x+d<b+8)){x=x+d;break}}for(const lateral of [-.57,0,.57])t.itemBoxes.push({u:u(x),lateral,risky:false})}
// ---------------- landmarks
const C=TREE
mark('fir','christmasTree',C.x,38,C.z,Math.PI,49,'Giant illuminated fir crowning the snow hill; the carved ramp spirals up the hill around it. Gold star aligns with the finish.')
{const p=P(A('belly',8));mark('nick','santa',p.x,6,p.z+0,hd(A('belly',8))+Math.PI,43,'Giant Santa sits on the hill the road climbs, facing the oncoming karts. Open sack, striped belt ramp, red coat, split gold buckle, round belly, boots flanking the void; long sleeve ends at the swinging mitten pivot.')}
{const p=P(gapRavine+10);mark('sled','rocketSleigh',p.x+22,fy(gapRavine)-1,p.z,hd(gapRavine)+Math.PI/2,14,'Rocket sleigh frames the takeoff; twin exhaust plumes point across the ravine. Set on the rock rim, not a platform.')}
{const p=P(A('lake',70));mark('chalet','lakeLodge',p.x+30,9,p.z,-Math.PI/2,17,'Music box chalet with a silver bell on each gable, on the outer shore of the frozen lake.')}
{const p=P(A('canal',80));mark('bakery','gingerbreadVillage',p.x,2,p.z+38,0,21,'Gingerbread village on the canal shore: gumdrop roofs, clockwork oven, the wafer drawbridge beside it.')}
{const p=P(xa+10);mark('trestle','trestleBridge',p.x,fy(xa)-5,p.z,hd(xa),12,'Timber trestle crossing: the upper road over the lower one (figure-8 centre). 2-3 plain bents, no concrete.')}
}
