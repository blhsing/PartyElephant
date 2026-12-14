// Santa's Workshop Run. East is +x, south is +z. Run from the repo root.
// The game fits chord-scaled Hermite splines through these surveyed points.
// Only two XZ intersections: u10/42 (timber) and u47/68 (stone).
import {mkdirSync,writeFileSync} from 'node:fs'
import {dirname} from 'node:path'
const round=x=>Math.round(x*1000)/1000
const road=()=>({points:[],sections:[],surfaceZones:[],ramps:[],gaps:[],checkpoints:[],respawns:[],itemBoxes:[]})
const t={version:1,id:"santa_workshop_run",nameEn:"Santa's Workshop Run",nameZh:"聖誕老公公的玩具工廠",
 startU:5,grid:{columns:3,rowSpacing:7.5,columnSpacing:5.5,firstRowGap:6},vergeMaxDistance:16,
 ...road(),elements:[],routes:[],landmarks:[]}

// Plan in groups of five. The final tangent enters the flat 110 m grid at u0.
const plan=[
 [0,0],[0,-22],[0,-44],[0,-66],[0,-88],
 [0,-110],[0,-122],[-1,-135],[-4,-147],[-7,-162],
 [-7,-177],[-4,-194],[1,-210],[5,-227],[7,-245],
 [5,-263],[0,-279],[-9,-292],[-21,-302],[-35,-309],
 [-52,-311],[-69,-310],[-86,-306],[-103,-299],[-120,-291],
 [-137,-286],[-154,-281],[-169,-275],[-182,-265],[-190,-251],
 [-191,-236],[-186,-221],[-175,-209],[-162,-202],[-145,-200],
 [-126,-201],[-108,-206],[-91,-211],[-74,-211],[-58,-206],
 [-42,-197],[-26,-188],[-8,-181],[10,-177],[29,-176],
 [48,-178],[66,-181],[84,-183],[102,-182],[120,-179],
 [136,-175],[151,-175],[164,-180],[175,-188],[183,-200],
 [187,-215],[186,-231],[181,-245],[171,-258],[158,-267],
 [143,-272],[126,-272],[112,-267],[100,-256],[92,-243],
 [89,-227],[87,-212],[85,-198],[84,-183],[84,-169],
 [85,-154],[89,-139],[98,-126],[111,-118],[126,-114],
 [143,-113],[158,-113],[174,-113],[195,-113],[233,-113],
 [255,-113],[271,-113],[286,-111],[301,-105],[314,-96],
 [325,-83],[332,-68],[335,-51],[334,-33],[330,-16],
 [325,-2],[319,11],[313,24],[308,36],[304,48],
 [302,59],[298,70],[292,89],[284,119],[279,143],
 [273,163],[263,179],[249,191],[232,197],[214,196],
 [198,189],[183,177],[170,161],[158,143],[147,123],
 [132,103],[112,88],[77,81],[56,83],[40,82],
 [26,77],[14,67],[5,54],[1,38],[0,19]
]
// Interpolate the profile by plan distance, so tighter knot spacing doesn't steepen a climb.
function profile(points,keys){
 const s=[0]
 for(let i=1;i<points.length;i++){
  const a=points[i-1], b=points[i]
  s.push(s[i-1]+Math.hypot(b.x-a.x,b.z-a.z))
 }
 for(let k=1;k<keys.length;k++){
  const [a,y]=keys[k-1], [b,h]=keys[k]
  for(let i=a;i<=b;i++)points[i].y=y+(h-y)*(s[i]-s[a])/(s[b]-s[a])
 }
}
// Exclusive last index and full paved width in metres.
const widths=[[7,22],[12,19],[25,18],[37,16],[50,18],[66,16],[75,18],[80,19],[91,17],[99,18],[114,17],[120,20]]
const P=t.points=plan.map(([x,z],i)=>{
 const w=widths.find(([end])=>i<end)[1]
 const a=plan.at(i-1), b=plan[(i+1)%plan.length]
 const h=Math.atan2(z-a[1],x-a[0]), k=Math.atan2(b[1]-z,b[0]-x)
 const bank=i<=6||i>=118?0:Math.max(-.21,Math.min(.21,-.6*Math.sin(k-h)))
 return {x,y:0,z,w,bank}
})
profile(P,[[0,5],[6,5],[10,2],[12,2],[20,14],[23,15],[26,15],[30,9],[32,9],
 [40,19],[44,19],[48,15],[50,15],[63,34],[67,35],[69,35],
 [76,24],[77,24],[78,16],[79,16],[81,16],[88,5],[89,5],[94,13],[95,13],
 [96,11],[98,11],[100,11],[105,3],[108,3],[112,8],[114,8],[118,5],[119,5]])

const L='left',R='right',B='both'
function section(id,nameEn,nameZh,u1,vergeGround,support,note,bands,
 {surface='road',ceiling=0,lights='',vergeLimit=15,trail=''}={},r=t){
 const dressing=[{kind:support,side:B,offset:7,depth:22,density:1,clearMargin:7,note:'support: '+note}]
 for(const [kind,side,spacing,offset,from=0,to=1,hint] of bands){
  dressing.push({kind,side,offset,depth:spacing?3:8,density:spacing ? .9 : .72,spacing,from,to,clearMargin:7,note:hint})
 }
 r.sections.push({id,nameEn,nameZh,u0:r.sections.at(-1)?.u1??0,u1,surface,leftEdge:'verge',rightEdge:'verge',
  vergeLimit,vergeGround,dressing,ceiling,lights,...(trail?{trail}:{})})
}
function zone(surface,u0,u1,latMin,latMax,r=t){r.surfaceZones.push({u0,u1,surface,latMin,latMax})}
function el(kind,id,u0,values,latMin=-1,latMax=1,u1,route,note){t.elements.push({id,kind,u0,u1,latMin,latMax,values,route,note})}
function mark(id,kind,x,y,z,heading,height,note){t.landmarks.push({id,kind,x,y,z,heading,height,note})}
const gates=us=>us.map(u=>({u}))

section('parade','Midnight Send-Off','午夜歡送大道',7,'snow','embankment','Low packed meadow with soft snow shoulders. Keep the sightline through the start flags open.',[
 ['crowd',B,0,12,0,.92],['flags',B,10,9],['bunting',B,18,10],['lampPosts',B,16,8],['giftStacks',L,15,16,.2,.8]],{vergeLimit:19})
section('glen','Bellrope Glen','鈴索溪谷',12,'rock','cliffFace','Creek bed between granite cuts. Leave daylight under the timber span at u10.',[
 ['rocks',B,0,12],['lanterns',B,9,9],['bushes',R,0,14,0,.32],['treeLine',L,10,19,0,.24]])
section('blue','Blue Hour Bend','藍冰長彎',23,'frozen','iceLedge','Sweep up a glacier shoulder. Expose blue strata beyond the outer snow lip.',[
 ['iceShore',R,0,10],['lights',R,9,8],['boughs',R,14,12],['rocks',R,0,16],['flags',R,12,9,.55,1]],{vergeLimit:22})
section('falls','Behind the Falls','冰瀑迴音洞',28,'frozen','hillside','Bore a gallery through the icebound spur behind the frozen cascade.',[
 ['frozenWaterfall',R,0,10,0,.8,'Layer thin curtains over the skylights.'],['iceCaveMouth',B,0,8,.86,1],['lights',R,7,8],['rocks',R,0,13]],{vergeLimit:19,ceiling:8,lights:'cool'})
section('hook','Snowshoe Hairpin','雪鞋髮夾彎',35,'frozen','iceLedge','Glacial bench rounding a pool. Broken ice at the outside of the turn.',[
 ['iceShore',R,0,10],['snowmen',R,11,9],['snowBank',R,0,16],['lanterns',R,8,8]],{vergeLimit:14})
section('saddle','Reindeer Saddle','馴鹿鞍部',40,'snow','hillside','Cut the reverse bends into the snowy saddle, with the herd on the skyline.',[
 ['treeLine',L,8,16],['bushes',B,0,10],['snowBank',R,0,9],['flags',L,9,8]])
section('timber','Bellrope Trestle','鈴索木棧橋',44,'rock','trestleBridge','Timber truss across Bellrope Glen. Trestle bents only at the two rock abutments, clear of the entire lower verge.',[
 ['garland',B,8,7,0,1,'Hang below the outer stringers.'],['lights',B,6,8],['flags',R,8,9,0,.18]])
section('roots','Under the Star','星光拱門下',50,'rock','hillside','Follow the notch in the foot of the fir hill. Leave the stone arch opening clear at u47.',[
 ['cliffFace',L,0,12],['lanterns',R,9,8],['rocks',L,0,9,0,.24],['bushes',R,0,12,.71,1]])
section('fir','Star Fir Spiral','星杉螺旋雪坡',66,'snow','embankment','One continuous carved snow ramp wrapped up the fir hill. Bank the inner slope up to the roots and scallop the outer snow face.',[
 ['lights',R,6,8],['treeLine',R,10,19,.2,.88],['boughs',L,10,10,.76,.91],['snowBank',R,0,12],['candyCanes',R,13,9,.45,.94]])
section('arch','Starstone Arch','星石拱橋',70,'rock','stoneArchBridge','Single broad masonry arch on bedrock across the lower notch. Seat the springings beyond both lower verges.',[
 ['garland',B,7,8,0,1,'Drape on the spandrels below the cornice.'],['lights',B,6,7]])
section('dive','Snowman Dive','雪人俯衝坡',75,'snow','cliffShelf','Descend the south face on a broad shelf of wind-packed snow above the gorge.',[
 ['cliffLip',R,0,10],['snowmen',L,10,11],['snowBank',L,0,9],['flags',R,8,8],['rocks',R,0,15]])
section('rocket','Rocket Sleigh Ravine','火箭雪橇大峽谷',81,'rock','cliffShelf','Two separated rock terraces. End both verges at u77 and resume eight metres lower at u78. Leave air across the full cleft.',[
 ['cliffLip',B,0,9,0,.33],['rocks',B,0,12,.51,.94],['lights',B,6,8,.52,.95],['flags',B,8,8,0,.31]],{vergeLimit:18})
section('lake','Mirrorbell Lake','銀鈴冰湖',89,'frozen','iceLedge','Descend a frozen spillway onto the level lake. Show the shoreline through clear ice.',[
 ['iceShore',L,0,9],['lanterns',L,10,8],['treeLine',L,12,18],['snowmen',L,16,11]],{vergeLimit:19})
section('sack','Through the Sack','禮物袋隧道',92,'snow','embankment','Packed drift climbing into the open mouth of the sack. Red felt lining and a stitched seam above the road.',[
 ['giftStacks',B,11,10,.25,1],['lights',B,7,8],['garland',B,9,9]],{ceiling:9,lights:'warm'})
section('santa','Santa’s Buckle Leap','聖誕老公公的金帶扣',98,'snow','embankment','Bank snow up to the belt and leave the split buckle open at u95–96. Catch the jump on a lower drift between the boots.',[
 ['boughs',B,8,10,0,.39],['lights',B,6,8,.7,1],['giftStacks',R,10,12,.7,1],['flags',R,7,8,0,.4]],{vergeLimit:17})
section('village','Gingerbread Crescent','薑餅村月牙灣',108,'snow','hillside','Follow the contour down to the market square. Terrace the bakery gardens into the outer bank.',[
 ['cottages',L,19,17],['bushes',L,0,10],['lampPosts',L,10,8],['candyCanes',L,9,12],['crowd',L,0,14,.45,.9]],{vergeLimit:18})
section('carol','Carolers’ Esses','頌歌連彎',114,'snow','embankment','Sweep over a snowy orchard mound. Stagger the carolers along the outside of each bend.',[
 ['cottages',L,20,16,0,.5],['crowd',L,0,10,0,.49],['crowd',R,0,12,.56,1],['lanterns',B,8,9],['giftStacks',R,13,10,.18,.5]])
section('home','Starlight Return','星光歸途',P.length,'snow','hillside','Ease down into the meadow through a shallow cut. Frame the grid with two stands of spruce.',[
 ['treeLine',L,10,17],['flags',B,9,8],['crowd',R,0,12],['bunting',B,15,10]],{vergeLimit:17})

mark('falls','frozenWaterfall',-148,4,-315,2.9,34,'A fan of frozen spray hangs off the ridge. A blue side vein leads into the cut.')
mark('herd','reindeerTeam',-87,16,-243,2.9,6,'Bells on brass harnesses, tracks crossing the snowy skyline.')
mark('fir','christmasTree',135,36,-224,Math.PI,61,'Giant living fir rooted in the hilltop. Gold star visible from both passes through the notch.')
mark('sled','rocketSleigh',159,24,-139,Math.PI/2,14,'Runners parallel the lip. Twin plumes draw the eye to the floating ring.')
mark('chalet','lakeLodge',365,5,-65,-Math.PI/2,17,'Silver bells and a moonlit skating pond below the chalet.')
mark('nick','santa',302,-2,59,.322,43,'Face uphill along the incoming road. Stretch the sack back to u89. Arch the coat above the lane and leave 7 m outside each edge to the boots. Swing the left-edge mitten at u92.35 and split the gold belt at the lip.')
mark('bakery','gingerbreadVillage',230,3,230,0,21,'Gumdrop clock tower, sugar-dusted gables and gingerbread stalls on a crescent.')

// Patches never close the road (validator rule "clear lane"): each leaves a lane of plain road (the hazards in the road take 25..60 % of the
// width, the drifts at the verge less), so the line through them is a choice: alternate sides, clip the racing line, or go around.
zone('snow',16,18,.66,1)
zone('slush',29,31,.6,1)
zone('deepSnow',37,38.7,-1,-.65)
zone('snow',70,72.8,-1,.15)
zone('deepSnow',72.8,74,.68,1)
// Mirrorbell Lake: spillway slush on the left, then black ice on the right, then on the left (a syrup strip on the right between them)
zone('slush',80.4,82.1,-1,-.15)
zone('ice',82.3,84.9,-.1,1)
zone('ice',85.1,88.8,-1,-.1)
// Gingerbread Crescent: a drift over the right half, jelly spilled on the left; the clean lane is between them
zone('snow',99.7,105.5,-.05,1)
zone('jelly',102,103.2,-1,-.6)
zone('snow',110,112,.55,1)
el('icicle','spray',26.3,{period:4.3,warn:1.3,radius:1.6,phase:.22},.57,.57)
el('snowballCannon','volley',38.1,{side:-1,period:9,speed:21,life:1.3,radius:.65,phase:.31})
el('spinBlade','peppermint',58.6,{arms:2,omega:1.2,length:4.1,thick:.42},1,1)
el('launchPad','liftoff',76.8,{vy:16,boost:1,boostSec:1.3},-1,1,77)
t.gaps.push({u0:77,u1:78})
el('boostRing','aurora',78.05,{height:12,radius:5.5,boost:.86,boostSec:1.1},0,0)
el('trapdoor','thinIce',88.45,{period:5,open:.16,warn:1.1,phase:.42},-1,-.59,88.77,undefined,'Outer ice pan cracks over a spring. Signal with blue fissures.')
el('swingArm','mitten',92.35,{length:5.4,amp:1.55,baseAngle:Math.PI/2,period:4.8,thick:.85,phase:.14},-1,-1)
t.ramps.push({u0:94,u1:95,pitch:.28})
t.gaps.push({u0:95,u1:96})
el('giftBox','bonbon',101.3,{radius:1.2,respawn:6},-.65,-.65)
el('giftBox','truffle',111.8,{radius:1.1,respawn:7},.63,.63)
t.checkpoints=gates([1,8,10.6,17,20.9,36.05,41,46,50,65,70,76,78.7,89.3,90,94,97.6,108.6,115])
t.respawns=gates([5.5,10,17,23,29,35,41,48,54,60,66,71,75,79,84,89,93,98,104,109,115])
for(const u of [6.2,14,21,32,39,45,51,62,72,80,88.5,93,100,107,116]){
 for(const lateral of [-.57,0,.57])t.itemBoxes.push({u,lateral,risky:false})
}

// Each fork has open aprons at the ends. Only the inner run can have a roof.
// Coordinates are absolute x,z,width. The profile shares the main road's two endpoint heights.
// Shortcuts are never paved: each is an unexpectedly drivable path (surface 'trail', a little less grip and top speed than
// asphalt) whose look is the trail style: dirt (rutted logging track), snowmobile (packed sled track), creek (frozen creek bed), gravel.
// cave: the control points [a, b] the roof spans (default [2, n - 2]: open aprons of two spans at the ends).
function fork(id,nameEn,nameZh,kind,sign,fromU,toU,risk,coords,ground,support,note,bands,ceiling=0,lights='cool',trail='dirt',cave){
 const r={...road(),id,nameEn,nameZh,kind,sign,fromU,toU,risk,gainMin:1,gainMax:4}
 r.points=coords.map(([x,z,w=9])=>({x,y:0,z,w,bank:0}))
 const n=r.points.length-1
 // Keep both surfaces level until they separate to avoid switching roads over a step.
 profile(r.points,[[0,P[fromU].y],[2,P[fromU].y],[n,P[toU].y]])
 // A shortcut rejoins 6 m beside the main road: its last point takes the main road's surface height and bank there, so a kart crossing
 // over does not meet a step (Rally step limit). The veil meets the main road climbing at 7 %: its last span climbs with it.
 if(id==='veil'){r.points[n-1].y=13.75;r.points[n].y=14.11;r.points[n].bank=0}
 if(id==='floe'){r.points[n].y=4.31;r.points[n].bank=-.102}
 // Wherever a shortcut already lies over the main road's lane (the last or first ~15 m of a mouth) it is flush with it (within 0.42 m: the
 // validator's mouth rule). Before this the floe and sugar exits came down onto the main road 1.7 m above its kerb: a slab of trail the
 // karts on the main road drove under. Each override [point, y, bank] follows the main road's surface (and its bank) under the shortcut.
 const flush={veil:[[0,14.322,.08],[1,13.9,.06],[n-2,13.5,0],[n-1,13.18,-.05]],floe:[[n-3,8.6,0],[n-2,6.1,0],[n-1,4.55,-.09]],
  sugar:[[1,10.97,0],[n-4,7.72,0],[n-3,5.87,0],[n-2,4.14,0],[n-1,2.5,0]]}[id]??[]
 for(const [k,y,bank] of flush){r.points[k].y=y;r.points[k].bank=bank}
 const opts={vergeLimit:11,surface:'trail',trail}
 if(ceiling){
  const [ca,cb]=cave??[2,n-2]
  section(id+'In',nameEn+' Approach',nameZh+'入口',ca,ground,support,note,[
   ['flags',id==='sugar'?R:L,7,9,.65,1],['snowBank',B,0,10,.65,1]],opts,r)
  section(id,nameEn,nameZh,cb,ground,support,note,bands,{...opts,ceiling,lights},r)
  section(id+'Out',nameEn+' Exit',nameZh+'出口',n,ground,support,note,[
   ['lanterns',id==='sugar'?R:L,7,9,0,.35],['bushes',B,0,10,0,.28]],opts,r)
 }else section(id,nameEn,nameZh,n,ground,support,note,bands,opts,r)
 r.checkpoints=gates([1.6,n-1.6])
 r.respawns=gates([.8,n-1.2])
 r.itemBoxes.push({u:n-2.4,lateral:.44,risky:true})
 t.routes.push(r)
 return r
}
const veil=fork('veil','Silver Veil','銀瀑密道','frozenWaterfall','VEIL • ICE CAVE',21,36,.98,[
 [-69,-310,10],[-83,-297],[-92,-281],[-106,-270],[-121,-261],[-133,-251],[-136,-238],[-133,-226],[-125,-219],[-116,-214],[-108,-212,11]
],'snow','hillside','Follow the frozen creek that feeds the falls: a glassy creek bed over pebbles, snowy banks with frozen reeds, then a blue ice cave behind the inner frozen curtain. Leave open aprons on both sides of the bore.',[
 ['frozenWaterfall',R,0,9],['iceCaveMouth',B,0,8],['lights',L,8,9]],6,'cool','creek',[6,8])
zone('slush',3.5,5.6,.43,1,veil)
el('icicle','veilShard',6.4,{period:3.2,warn:1.1,radius:1.6,phase:.4},.64,.64,undefined,veil.id)

const floe=fork('floe','Floe Hop','浮冰跳台','jump','FLOE • JUMP',79,88,.96,[
 [233,-111,11],[252,-99],[271,-87],[286,-74],[296,-65],[307,-57],[317,-49],[324,-41],[328,-31,11]
],'frozen','iceLedge','The ice fishers\' snowmobile track across the lake: packed sled ruts and marker poles out to a timber jetty that kicks off over the open lead, two jagged floes with open water from u3 to u4. Keep the entire gap clear.',[
 ['iceShore',R,0,8,.19,.37],['flags',R,7,8,.21,.36],['iceShore',R,0,9,.52,.76],['lights',R,6,8,.54,.73]],0,'cool','snowmobile')
floe.ramps.push({u0:2.2,u1:3,pitch:.31})
floe.gaps.push({u0:3,u1:4})
zone('slush',1.7,2.3,.5,1,floe)
zone('ice',4.3,6,-1,-.35,floe)

const alley=fork('sugar','Sugar Snow Alley','糖雪小巷','alley','SUGAR • HILL TUNNEL',98,108,.87,[
 [284,122,10],[271,135],[256,141],[240,146],[222,147],[205,148],[189,147],[174,146],[159,139,11]
],'snow','hillside','An old woodcutters\' track: a rutted dirt lane between the orchard gardens (mud ruts, frozen puddles, roots and logs), bored through the sugar hill as a timber-propped adit.',[
 ['tunnelPortal',B,0,8],['lanterns',R,7,8],['rocks',L,0,10]],7,'cool','dirt')
zone('snow',2.2,4.7,-1,-.65,alley)
zone('jelly',4.3,5.1,-1,-.66,alley)
el('giftBox','toffee',3.6,{radius:1.2,respawn:6},-.69,-.69,undefined,alley.id)

// The wind carries loose snow along the ice chute and through the narrow pass.
el('conveyor','flurry',5.25,{speed:8},-1,1,8,floe.id,'Tailwind off the lake, drawn with spindrift.')
el('conveyor','wind',0,{speed:11.6},-1,1,8,alley.id,'Downhill gust through the pass, drawn with snow streaks.')
el('conveyor','mist',6,{speed:11},-1,1,10,veil.id,'Wind at the ice tunnel exit.')
const dest=process.argv[2]??'.local/work/santa2.json'
mkdirSync(dirname(dest),{recursive:true})
// Speed strips (shared strip element): placements from the design note.
const STRIPS=[['main',12.4,12.9,-.35,.55,'boost'],['veil',1.15,1.45,-.65,-.05,'boost'],['main',25.1,25.55,.1,.95,'slow'],['main',33.1,33.6,-.55,.25,'boost'],['main',51.4,51.9,-.55,.35,'boost'],
 ['main',56.8,57.2,.35,1,'slow'],['main',70.25,70.75,-.95,-.05,'slow'],['main',75.4,75.9,-.55,.55,'boost'],['floe',.9,1.2,-.55,.1,'boost'],['main',86.7,87.1,.45,1,'slow'],
 ['main',92.2,92.85,-.35,.55,'boost'],['sugar',1.15,1.45,.05,.65,'boost'],['main',109.3,109.8,-.5,.25,'boost']]
STRIPS.forEach(([road,a,b,lo,hi,k],i)=>t.elements.push({id:k+'Strip'+i,kind:k+'Strip',route:road==='main'?'':road,u0:a,u1:a+Math.max(b-a,.65),latMin:lo,latMax:hi,values:k==='boost'?{mult:(i===7||i===8||i===10)?1.25:1.3,dir:1}:{mult:.65,dir:1},note:'speed strip'}))
writeFileSync(dest,JSON.stringify(t,(_,v)=>typeof v==='number'?round(v):v,2)+'\n')
