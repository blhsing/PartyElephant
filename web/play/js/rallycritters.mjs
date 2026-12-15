// Santa's Workshop Run. Metres, glTF Y up, +Z nose. Left is the actor's left.
// Shared by Blender (via Node) and the low-poly phone renderer.
// swatch: sRGB tint, photo family, perceptual roughness, metalness, emission
export const swatches = {
  coal: ['181828','leather',.47,0,0], ink: ['152039','cloth',.72,0,0],
  fur: ['804429','fur',.81,0,0], umber: ['442325','fur',.79,0,0],
  cream: ['ffe4b4','fur',.76,0,.045], ice: ['d3eeff','fur',.8,0,.06],
  white: ['fff9e9','cloth',.66,0,.09], snow: ['effaff','snow',.7,0,.075],
  red: ['ce1433','cloth',.62,0,.065], green: ['078357','cloth',.72,0,.045],
  gold: ['ffbc32','metal',.27,.76,.2], brass: ['ad6324','metal',.36,.69,.03],
  silver: ['d4ebfa','metal',.24,.81,.07], orange: ['ff8714','leather',.42,0,.09],
  rose: ['e77561','leather',.6,0,.02], skin: ['f4b986','wood',.41,0,.03],
  wood: ['673521','wood',.59,0,0], antler: ['e7c088','wood',.63,0,.055],
  enamel: ['df092c','metal',.182,.37,.085], ruby: ['ff2019','metal',.23,.25,1.6],
  lamp: ['ffda64','metal',.26,.25,1.75], blue: ['4674ac','leather',.47,0,.02],
  plum: ['742394','cloth',.38,0,.08], mint: ['55ffeb','metal',.28,.18,.72]
};

export function shapes(kind, quality) {
  const full = quality === 'tv', phone = quality === 'phone', sides = [-1, 1];
  const objects = {};
  let dst;
  function part(name) { dst = objects[name] ??= []; }
  const lr = s => s > 0 ? '_L' : '_R';
  // Each surface is a loft along a segment. Rows are distance, two radii,
  // optional sideways and forward offsets, all relative to the segment frame.
  const loft = (m,a,b,rows,n=12) => dst.push({m,a,b,rows,n:phone ? Math.min(7,Math.ceil(n*.45)) : full ? n : Math.max(5,Math.ceil(n*.64))});
  function rod(m,a,b,r,t=r,n=10) {
    const f=full ? [[0,r*.88],[.055,r],[.945,t],[1,t*.88]] : [[0,r],[1,t]];
    loft(m,a,b,f,n);
  }
  function ball(m,x,y,z,w,h=w,d=w,n=16) {
    let rings=full ? Math.ceil(n*.625) : phone ? (n>=18?5:3) : (n>=16?6:4);
    const rows=[];
    for(let i=0;i<rings;i++) {
      const a=Math.PI*((i+.5)/rings-.5), f=Math.cos(a);
      rows.push([.5+.5*Math.sin(a)/Math.cos(Math.PI*.5/rings), w*f,d*f]);
    }
    loft(m,[x,y-h,z],[x,y+h,z],rows,n);
  }
  function box(m,x,y,z,w,h,d) {
    dst.push({m,box:[x,y,z,w,h,d]});
  }
  function band(m,y,z,xr,zr,h,x=0,n=18) {
    loft(m,[x,y-h/2,z],[x,y+h/2,z],[[0,xr,zr],[1,xr,zr]],n);
  }
  function sweep(m,points,n=9) {
    for(let i=1;i<points.length;i++) {
      const a=points[i-1],b=points[i];
      rod(m,a.slice(0,3),b.slice(0,3),a[3],b[3],n);
      if(full && i>1) ball(m,...a.slice(0,3),a[3],a[3],a[3],8);
    }
  }
  function eyes(x,y,z,r,material='coal') {
    for(const s of sides) {
      ball(material,x*s,y,z,r,r*1.24,r*.75,10);
      if(!phone) ball('white',x*s+r*.23,y+r*.47,z+r*.65,r*.28,r*.28,r*.19,8);
    }
  }
  function studs(y,z,n,gap,r,m='gold') {
    for(let i=0;i<n;i++)ball(m,0,y-i*gap,z,r,r,r*.65,9);
  }
  function stockingHat(y,w,z) {
    sweep('red',[[0,y,z,w],[-.045,y+w*.85,z-.04,w*.66],[w*.55,y+w*1.25,z-.06,w*.39],[w*1.12,y+w*.66,z-.05,.042]],14);
    band('white',y,z,w*1.07,w*1.05,.13,0,18);
    ball('white',w*1.12,y+w*.56,z-.05,w*.32);
    if(full)for(let i=0;i<16;i++){
      const a=i*Math.PI/8;
      ball('white',Math.cos(a)*w,y,z+Math.sin(a)*w,.067,.074,.061,8);
    }
  }
  function scarf(y,z,w,d) {
    band('red',y,z,w,d,.165);
    band('gold',y-.054,z,w+.005,d+.005,.017);
    ball('red',w*.66,y,z+d*.76,.106,.106,.085,12);
    sweep('red',[[w*.66,y,z+d*.76,.085],[w*.82,y-.19,z+d*.9,.079],[w*.97,y-.35,z+d*.93,.067]]);
    if(!phone)for(let i=0;i<4;i++)rod('gold',[w*.97+i*.028-.042,y-.33,z+d*.93],[w*.98+i*.034-.05,y-.42,z+d*.94],.012,.009,6);
  }
  if(kind==='reindeer') {
    part('Body');
    // Deep brisket, narrow waist, lighter shoulder and rump.
    loft('fur',[0,1.11,-.81],[0,1.11,.8],[[0,.13,.15],[.08,.286,.3],[.23,.331,.371],[.5,.298,.337],[.7,.338,.407],[.85,.36,.427],[.97,.22,.329],[1,.12,.19]],20);
    ball('cream',0,1.02,.595,.322,.345,.23);
    for(const z of [-.29,.31]){
      loft('red',[0,1.1,z-.055],[0,1.1,z+.055],[[0,.357,.4],[1,.357,.4]],18);
      for(const s of sides)box('gold',s*.35,1.11,z,.036,.134,.131);
    }
    part('Neck');
    loft('fur',[0,1.12,.5],[0,1.804,.85],[[0,.32,.34],[.32,.299,.32],[.65,.23,.247],[1,.18,.19]],18);
    ball('cream',0,1.41,.803,.201,.351,.152);
    rod('red',[0,1.456,.676],[0,1.569,.732],.305,.27,18);
    for(const s of [-1,0,1])ball(s?'gold':'lamp',s*.225,1.384,s?.858:.996,.066);
    part('Head');
    ball('fur',0,1.838,.946,.234,.244,.283,20);
    ball('cream',0,1.765,1.19,.158,.117,.229);
    ball('ruby',0,1.805,1.378,.105,.088,.091);
    for(const s of sides){
      ball('umber',s*.163,1.887,1.086,.065,.071,.078,10);
      ball('coal',s*.183,1.897,1.124,.043,.051,.048,10);
      if(!phone)ball('white',s*.199,1.921,1.152,.015);
      // Branches diverge both laterally and in profile.
      sweep('antler',[[s*.135,1.984,.89,.055],[s*.264,2.163,.763,.052],[s*.44,2.321,.65,.047],[s*.566,2.515,.471,.038],[s*.631,2.737,.394,.009]]);
      sweep('antler',[[s*.25,2.15,.773,.043],[s*.359,2.265,.975,.034],[s*.386,2.451,1.057,.007]]);
      sweep('antler',[[s*.438,2.32,.65,.041],[s*.483,2.556,.808,.026],[s*.47,2.68,.882,.008]]);
      rod('antler',[s*.548,2.49,.491],[s*.766,2.664,.581],.036,.008);
      if(!phone)rod('antler',[s*.309,2.222,.9],[s*.306,2.382,.88],.026,.005);
    }
    part('Jaw');ball('umber',0,1.676,1.175,.117,.066,.189);
    part('Tail');sweep('cream',[[0,1.24,-.7,.092],[0,1.29,-.897,.118],[0,1.185,-1.038,.031]]);
    for(const s of sides){
      part('Ear'+lr(s));sweep('fur',[[s*.14,1.902,.837,.066],[s*.32,1.993,.775,.089],[s*.443,2.041,.725,.017]]);
      if(!phone)rod('rose',[s*.21,1.968,.871],[s*.398,2.032,.789],.046,.012);
      for(const f of [true,false]){
        const key=(f?'F':'B')+lr(s),x=s*.205,z=f?.47:-.48,k=f?.49:-.59;
        part('Leg_'+key);
        loft('fur',[x,f?.55:.54,k],[x,1.225,z],[[0,.075],[.27,.093,.126,0,f?0:.122],[.63,.15,f?.164:.206],[.89,.143,.19],[1,.1,.11]],13);
        part('Shin_'+key);
        rod('umber',[x,.107,k],[x,.584,k],.057,.076);
        band('cream',.201,k,.068,.068,.086,x,10);
        ball('coal',x,.08,k+.029,.083,.081,.121,12);
        if(full)band('brass',.126,k+.015,.077,.095,.025,x,10);
      }
    }
  }
  if(kind==='penguin'){
    part('Body');
    loft('ink',[0,.115,0],[0,1.216,.045],[[0,.21,.215],[.09,.355,.317],[.29,.437,.375],[.49,.42,.361],[.73,.351,.3],[.93,.28,.245],[1,.208,.209]],20);
    ball('white',0,.615,.206,.355,.493,.217,20);
    rod('coal',[0,.33,-.205],[0,.168,-.506],.153,.026);
    scarf(1.004,.055,.352,.323);
    part('Head');ball('ink',0,1.244,.064,.344,.334,.326,20);
    for(const s of sides)ball('white',s*.14,1.232,.292,.15,.184,.099);
    eyes(.129,1.283,.386,.045);
    loft('orange',[0,1.185,.341],[0,1.147,.582],[[0,.116,.082],[.42,.136,.074],[1,.027,.014]]);
    stockingHat(1.467,.317,.057);
    for(const s of sides){
      part('Flipper'+lr(s));
      loft('ink',[s*.353,.971,.01],[s*.546,.311,-.139],[[0,.043,.084],[.23,.086,.178],[.57,.075,.142],[.89,.045,.081],[1,.016,.019]],12);
      if(!phone)rod('ice',[s*.393,.839,.149],[s*.536,.352,-.056],.032,.013);
      part('Foot'+lr(s));
      loft('orange',[s*.18,.081,-.105],[s*.205,.068,.396],[[0,.067,.048],[.41,.136,.081],[.85,.171,.059],[1,.14,.024]],12);
      if(full)for(let i=-1;i<=1;i++)ball('orange',s*.21+i*.092,.052,.368,.064,.046,.098,9);
    }
  }
  if(kind==='soldier'){
    part('Body');
    loft('red',[0,.791,0],[0,1.505,0],[[0,.306,.226],[.23,.254,.205],[.83,.313,.226],[1,.279,.2]],16);
    band('coal',.947,0,.284,.233,.109); box('gold',0,.947,.241,.163,.105,.032);
    band('gold',1.469,0,.229,.213,.086);
    for(let i=0;i<3;i++){
      const y=1.375-i*.123;
      box('gold',0,y,.221,.34,.031,.018);
      if(!phone)for(const s of sides)ball('gold',s*.164,y,.205,.036);
    }
    part('Head');band('skin',1.701,0,.222,.222,.422);
    eyes(.089,1.725,.204,.031);ball('rose',0,1.664,.234,.044,.058,.054);
    for(const s of sides){
      sweep('coal',[[0,1.619,.228,.032],[s*.114,1.601,.196,.043],[s*.19,1.652,.153,.012]]);
      if(!phone)box('coal',.207*s,1.733,.066,.041,.178,.063);
    }
    part('Hat');
    loft('coal',[0,1.824,0],[0,2.477,0],[[0,.245],[.19,.285],[.66,.329],[.87,.294],[.97,.199],[1,.087]],19);
    band('gold',1.882,0,.278,.279,.055);
    ball('coal',0,1.842,.213,.238,.034,.175);
    ball('gold',0,2.137,.312,.092,.124,.029);
    ball('ruby',0,2.143,.34,.04,.063,.018);
    sweep('red',[[.212,2.217,0,.04],[.331,2.464,0,.084],[.28,2.635,0,.019]]);
    if(full)for(let i=0;i<18;i++){
      const a=i*Math.PI/9;ball('coal',.29*Math.cos(a),2.222+.034*Math.cos(5*a),.29*Math.sin(a),.054,.124,.056,8);
    }
    for(const s of sides){
      const x=s*.14,ax=s*.376;
      part('Leg'+lr(s));rod('ink',[x,.435,0],[x,.895,0],.108,.135,12);
      box('gold',x+s*.105,.653,0,.029,.397,.032);
      part('Shin'+lr(s));band('coal',.281,0,.126,.129,.368,x,12);
      band('brass',.411,0,.135,.138,.052,x,12);
      ball('coal',x,.097,.071,.132,.097,.221,12);
      part('Arm'+lr(s));
      rod('red',[ax,.947,s<0?.16:0],[ax,1.42,0],.09,.116,12);
      band('gold',1.428,0,.145,.149,.084,ax,12);
      band('ink',.994,s<0?.147:0,.109,.112,.124,ax,12);
      band('gold',1.04,s<0?.13:0,.115,.114,.031,ax,12);
      ball('white',ax,.89,s<0?.216:0,.114,.125,.116,12);
    }
    // Single solid parade accessory, attached to the right mitten.
    part('Rifle');
    loft('wood',[-.471,.379,.242],[-.348,1.56,.25],[[0,.086,.057],[.17,.085,.055],[.34,.045],[.55,.057],[1,.042]],8);
    rod('silver',[-.365,1.396,.251],[-.294,2.172,.257],.036,.034,8);
    for(const y of [.431,1.211,1.547,2.106])band('gold',y,.252,y<.5?.092:.052,.061,.047,-.471+(y-.379)*.102,8);
  }
  if(kind==='snowman'||kind==='snowball'){
    part('Body');
    if(kind==='snowman'){
      ball('snow',0,.509,0,.644,.519,.588,22);
      part('Chest');ball('snow',0,1.133,0,.489,.446,.461,20);
      studs(1.31,.442,3,.162,.054,'coal');scarf(1.47,0,.407,.385);
      for(const s of sides){
        part('Arm'+lr(s));
        sweep('wood',[[s*.334,1.25,0,.065],[s*.687,1.175,.1,.054],[s*.971,1.485,.186,.032]]);
        rod('wood',[s*.818,1.319,.149],[s*1.087,1.38,.122],.037,.018);
        rod('wood',[s*.778,1.277,.131],[s*.769,1.524,.234],.038,.019);
        ball('red',s*.951,1.456,.166,.136,.145,.132,12);
        ball('red',s*.832,1.455,.24,.073,.081,.071,9);
        rod('white',[s*.797,1.299,.138],[s*.85,1.354,.148],.108,.11);
      }
      part('Hat');band('coal',1.99,0,.474,.469,.072,0,20);
      rod('ink',[0,1.99,0],[0,2.365,0],.307,.334,18);
      band('red',2.083,0,.318,.318,.113);
      band('gold',2.139,0,.321,.321,.019);
      for(const s of sides)rod('green',[.211,2.093,.235],[.211+s*.133,2.276,.269],.071,.015);
      ball('ruby',.208,2.091,.269,.059);
      part('Head');
    }
    const y=kind==='snowman'?1.741:0,r=kind==='snowman'?.374:.62;
    ball('snow',0,y,0,r,r*.987,r,22);
    if(kind==='snowman'){
      eyes(.346*r,y+.18*r,.929*r,r*.112);
      rod('orange',[0,y,r*.91],[.127*r,y+.102*r,1.921*r],.183*r,.022*r,12);
      for(let i=-2;i<=2;i++)ball('coal',i*r*.212,y-r*(.464-i*i*.041),r*(.899-i*i*.015),r*.068,r*.066,r*.074,8);
    } else {
      // A packed projectile rolls independently of the detachable head.
      // Exposed hardpack catches the rim light as the ball turns.
      for(let i=0;i<9;i++){
        const a=i*2.399,b=Math.asin((i+.5)/4.5-1);
        ball(i%3?'ice':'white',r*.806*Math.sin(a)*Math.cos(b),r*.806*Math.sin(b),r*.806*Math.cos(a)*Math.cos(b),.137,.142,.141,9);
      }
    }
    if(full)for(let i=0;i<21;i++){
      const a=i*2.399,b=Math.asin((i+.5)/10.5-1);
      if(Math.cos(a)<.52)ball('snow',r*.94*Math.sin(a)*Math.cos(b),y+r*.94*Math.sin(b),r*.94*Math.cos(a)*Math.cos(b),r*.098,r*.094,r*.107,8);
    }
  }
  if(kind==='elf'){
    part('Body');
    loft('green',[0,.477,0],[0,1.036,0],[[0,.337,.266],[.25,.27,.22],[.6,.254,.215],[.9,.268,.206],[1,.172,.156]],16);
    band('coal',.664,0,.283,.235,.089);box('gold',0,.664,.232,.114,.086,.029);
    studs(.891,.209,2,.099,.029);
    for(let i=0;i<8;i++){
      const a=i*.785398;
      rod('red',[.184*Math.cos(a),1.017,.174*Math.sin(a)],[.299*Math.cos(a),.872,.237*Math.sin(a)],.093,.011,7);
    }
    part('Head');ball('skin',0,1.246,0,.304,.283,.285,18);
    ball('wood',0,1.323,-.098,.327,.248,.251);
    eyes(.113,1.268,.265,.035);ball('rose',0,1.199,.289,.053,.043,.057);
    sweep('umber',[[-.064,1.134,.244,.011],[0,1.113,.251,.014],[.074,1.141,.245,.01]]);
    part('Hat');stockingHat(1.443,.333,0);
    if(!phone)ball('gold',.379,1.538,-.041,.053);
    for(const s of sides){
      part('Head');
      sweep('skin',[[s*.229,1.221,0,.096],[s*.377,1.277,0,.081],[s*.491,1.395,-.045,.012]]);
      ball('gold',s*.353,1.185,.013,.036);
      const x=s*.115;
      part('Leg'+lr(s));band('red',.456,0,.092,.098,.294,x,10);band('white',.397,0,.095,.103,.074,x,10);
      part('Shin'+lr(s));band('white',.236,0,.084,.081,.192,x,10);
      band('red',.268,0,.087,.087,.053,x,10);
      ball('green',x,.094,.046,.11,.095,.172,12);
      sweep('green',[[x,.078,.12,.09],[x,.088,.233,.066],[x,.179,.298,.022]]);
      ball('lamp',x,.184,.301,.036);
      part('Arm'+lr(s));
      rod('green',[s*.24,.978,0],[s*.365,.619,.106],.109,.086);
      band('white',.679,.088,.107,.102,.084,s*.344,10);
      ball('red',s*.37,.557,.121,.098,.119,.102,12);
      if(!phone)ball('red',s*.314,.587,.207,.052);
    }
  }
  if(kind==='present'){
    part('Body');box('plum',0,-.054,0,.694,.574,.694);
    box('gold',0,-.054,0,.11,.578,.703);box('gold',0,-.054,0,.704,.578,.11);
    if(!phone)for(const s of sides)for(const t of sides)for(let i=-1;i<2;i++){
      ball('mint',s*.199,i*.163-.049,t*.347,.035,.037,.012,8);
      ball('mint',s*.347,i*.163-.049,t*.199,.012,.037,.035,8);
    }
    part('Lid');box('plum',0,.273,0,.74,.119,.74);
    box('gold',0,.273,0,.118,.125,.753);box('gold',0,.273,0,.753,.125,.118);
    for(const s of sides)sweep('gold',[[0,.339,0,.037],[s*.222,.39,0,.044],[s*.261,.48,0,.045],[s*.177,.54,0,.039],[0,.379,0,.052]],7);
    ball('mint',0,.398,0,.081);
  }
  if(kind==='bauble'){
    part('Body');
    ball('enamel',0,0,0,.94,.94,.94,32);
    loft('gold',[0,-.124,0],[0,.124,0],[[0,.94],[.5,.949],[1,.94]],28);
    if(!phone){
      for(const s of sides)band('gold',s*.407,0,.857,.857,.029,0,28);
      for(let i=0;i<12;i++){
        const a=Math.PI*i/6;
        ball(i%2?'red':'lamp',.942*Math.cos(a),0,.942*Math.sin(a),.045,.084,.045,8);
        if(full)for(const s of sides){
          const p=[Math.cos(a)*.91,s*.268,Math.sin(a)*.91];
          for(let j=0;j<3;j++){
            const v=Math.sin(j*Math.PI/3)*.11,h=Math.cos(j*Math.PI/3)*.11;
            rod('gold',[p[0]-v*Math.sin(a),p[1]-h,p[2]+v*Math.cos(a)],[p[0]+v*Math.sin(a),p[1]+h,p[2]-v*Math.cos(a)],.011,.011,6);
          }
        }
      }
    }
    ball('white',-.36,.553,.673,.091,.117,.061,10);
    part('Cap');
    rod('brass',[0,.869,0],[0,1.138,0],.285,.213,18);
    band('gold',1.129,0,.24,.24,.061);
    for(let i=0;i<(phone?6:14);i++){
      const a=2*Math.PI*i/(phone?6:14);
      rod('gold',[.273*Math.cos(a),.879,.273*Math.sin(a)],[.211*Math.cos(a),1.123,.211*Math.sin(a)],.037,.023,7);
    }
    const ring=[];
    for(let i=0;i<=12;i++)ring.push([.127*Math.cos(i*Math.PI/6),1.249+.137*Math.sin(i*Math.PI/6),0,.032]);
    sweep('gold',ring,8);
  }
  if(kind==='gate_post'){
    part('Body');
    rod('green',[0,0,0],[0,1,0],.044,.035,14);
    for(let i=0;i<6;i++)band('white',.123+i*.146,0,.045-.001*i,.045-.001*i,.067,0,14);
    for(const y of [.048,.949])band('brass',y,0,.068,.068,.081);
    band('gold',.094,0,.062,.062,.018);
    ball('enamel',0,1.017,0,.067);
    if(!phone)for(const s of sides)sweep('red',[[0,.844,0,.024],[s*.128,.9,0,.031],[s*.142,.847,0,.032],[0,.84,0,.021],[s*.082,.692,0,.022]]);
  }
  if(kind==='yeti'){
    part('Body');
    loft('ice',[0,.777,0],[0,2.276,.066],[[0,.352,.321],[.18,.573,.436],[.52,.722,.499],[.77,.848,.466],[.91,.691,.42],[1,.387,.301]],22);
    ball('white',0,1.505,.239,.563,.634,.315,18);
    scarf(2.058,.187,.614,.495);
    part('Head');
    ball('ice',0,2.415,.226,.53,.526,.483,20);
    ball('blue',0,2.422,.548,.401,.342,.218,16);
    ball('ink',0,2.185,.703,.25,.169,.081);
    ball('ink',0,2.388,.749,.138,.089,.069);
    eyes(.173,2.516,.736,.061,'lamp');
    for(const s of sides){
      rod('white',[s*.022,2.556,.742],[s*.352,2.658,.598],.073,.091);
      rod('white',[s*.167,2.288,.761],[s*.161,2.162,.801],.048,.009);
      sweep('antler',[[s*.383,2.576,.176,.137],[s*.641,2.684,.12,.113],[s*.676,2.911,.19,.073],[s*.594,3.069,.355,.011]]);
      for(let j=0;j<(phone?1:3);j++)
        rod('white',[s*(.313+.056*j),2.513,.532-.124*j],[s*(.533+.038*j),2.187-.041*j,.47-.145*j],.133,.013);
    }
    part('Jaw');ball('blue',0,2.118,.661,.287,.139,.179);
    ball('rose',0,2.188,.751,.177,.065,.096);
    for(const s of sides){
      rod('white',[s*.2,2.142,.777],[s*.215,2.246,.811],.04,.009);
      part('Arm'+lr(s));
      rod('ice',[s*.661,1.945,0],[s*.936,1.267,.21],.313,.215,15);
      ball('white',s*.728,1.862,.024,.356,.384,.361,16);
      part('Forearm'+lr(s));
      rod('ice',[s*.939,1.337,.196],[s*1.026,.72,.421],.242,.296,15);
      ball('blue',s*1.017,.676,.448,.274,.324,.265,16);
      if(!phone)for(let j=0;j<4;j++)ball('ink',s*(.841+.107*j),.558,.611,.069,.148,.088,9);
      for(const [piece,x,y,z] of [['Arm',.784,1.833,0],['Forearm',1.017,1.037,.281],['Leg',.346,.873,0]]){
        part(piece+lr(s));
        const n=phone?3:full?12:6;
        for(let i=0;i<n;i++){
          const a=i*Math.PI*2/n,c=Math.cos(a),b=Math.sin(a);
          rod(i%2?'white':'ice',[s*x+.206*c,y,z+.208*b],[s*(x+.106)+.301*c,y-.33-(i%3)*.046,z+.299*b],.107,.015,7);
        }
      }
      part('Leg'+lr(s));rod('ice',[s*.323,1.136,0],[s*.34,.517,.105],.292,.211,14);
      part('Shin'+lr(s));rod('ice',[s*.34,.579,.105],[s*.357,.137,.039],.226,.243,12);
      ball('blue',s*.357,.156,.169,.265,.158,.384,14);
      if(!phone)for(let j=-1;j<=1;j++)ball('ink',s*.357+.135*j,.107,.466,.082,.097,.121,9);
    }
  }
  return objects;
}

// A seam column and separate cap rings keep the photographed grain continuous
// around the sides and the planar ends crisp. Phone omits the seam and end UVs.
const sub=(a,b)=>a.map((v,j)=>v-b[j]);
const unit=a=>{const d=Math.hypot(...a); if(!(d>0))throw Error('Zero-length vector'); return a.map(v=>v/d);};
const cross=([x,y,z],[a,b,c])=>[y*c-z*b,z*a-x*c,x*b-y*a];

function meshPart(pivot, surfaces, phone) {
  const positions=[], indices=[], normals=[], colors=[], uvs=[], materials=[], seams=[];
  function vertex(p,u,v,m) {
    const i=positions.length/3;
    positions.push(...sub(p,pivot));
    normals.push(0,0,0);
    if(phone){
      const [hex,,,,glow]=swatches[m];
      for(let j=0;j<6;j+=2)colors.push(Math.min(1,parseInt(hex.slice(j,j+2),16)/255*(1+glow*.29)));
    } else uvs.push(u,v);
    return i;
  }
  const pos=i=>positions.slice(i*3,i*3+3);
  function tri(a,b,c,m) {
    indices.push(a,b,c);
    if(!phone)materials.push(m);
    const v=cross(sub(pos(b),pos(a)),sub(pos(c),pos(a)));
    if(!(Math.hypot(...v)>1e-11)) throw Error('Degenerate '+m);
    for(const i of [a,b,c])for(let j=0;j<3;j++)normals[i*3+j]+=v[j];
  }
  for(const {m,a,b,rows,n,box} of surfaces){
    if(box){
      const origin=box.slice(0,3);
      for(let d=0;d<3;d++)for(const s of [-1,1]){
        const i=(d+1)%3,j=(d+2)%3,start=positions.length/3;
        for(const [u,v] of [[0,0],[1,0],[1,1],[0,1]]){
          const p=origin.slice();
          p[d]+=box[d+3]*s/2;p[i]+=(u-.5)*box[i+3]*s;p[j]+=(v-.5)*box[j+3];
          vertex(p,u,v,m);
        }
        tri(start,start+1,start+2,m);tri(start,start+2,start+3,m);
      }
      continue;
    }
    const axis=sub(b,a),h=unit(axis),x=unit(cross(Math.abs(h[1])>.8?[0,0,-1]:[0,1,0],h)), z=cross(h,x);
    const rings=[];
    for(let t=0;t<rows.length;t++){
      const [f,w,d=w,ox=0,oz=0]=rows[t],ring=[];
      for(let i=0;i<(phone?n:n+1);i++){
        const angle=i%n*2*Math.PI/n;
        const p=a.map((v,j)=>v+f*axis[j]+(w*Math.cos(angle)+ox)*x[j]+(d*Math.sin(angle)-oz)*z[j]);
        ring.push(vertex(p,i/n,f,m));
      }
      if(!phone)seams.push([ring[0],ring[n]]);
      if(t){
        const prev=rings[t-1];
        for(let i=0;i<n;i++){
          const j=phone?(i+1)%n:i+1;
          tri(prev[i],prev[j],ring[j],m);
          tri(prev[i],ring[j],ring[i],m);
        }
      }
      rings.push(ring);
    }
    for(const top of [false,true]){
      let ring=rings[top?rings.length-1:0].slice(0,n);
      if(!phone){
        // Planar projection for both circular caps.
        ring=ring.map((id,i)=>vertex(pos(id).map((v,j)=>v+pivot[j]),0.5+0.5*Math.cos(2*Math.PI*i/n),0.5+0.5*Math.sin(2*Math.PI*i/n),m));
      }
      if(!top)ring.reverse();
      for(let i=1;i<n-1;i++)tri(ring[0],ring[i],ring[i+1],m);
    }
  }
  for(const [a,b] of seams)for(let j=0;j<3;j++){
    normals[a*3+j]+=normals[b*3+j];normals[b*3+j]=normals[a*3+j];
  }
  for(let i=0;i<normals.length;i+=3){
    const n=unit(normals.slice(i,i+3));
    for(let j=0;j<3;j++)normals[i+j]=n[j];
  }
  if(!phone)return {positions,indices,normals,uvs,materials};
  return {pivot,positions:new Float32Array(positions),normals:new Float32Array(normals),
          colors:new Float32Array(colors),indices:new Uint16Array(indices)};
}

// Build once after loading critter_anims.json. Positions are relative to each
// part's pivot. The optional upload hook is invoked once per part, never per frame.
export function buildCritterMeshes(rigs, upload = mesh=>mesh, quality='phone') {
  const result={};
  for(const [kind,{parts}] of Object.entries(rigs)){
    const model=shapes(kind,quality),meshes={};
    if(Object.keys(model).length!==Object.keys(parts).length)throw Error(kind+' rig mismatch');
    for(const [name,pivot] of Object.entries(parts)){
      if(!model[name]?.length)throw Error(kind+'.'+name+' missing');
      meshes[name]=upload(meshPart(pivot,model[name],quality==='phone'),kind,name);
    }
    result[kind]=meshes;
  }
  return result;
}

// All matrices are column major. Keys are intrinsic local offsets in radians,
// applied to column vectors as Rz * Ry * Rx. Preserve unwrapped revolutions.
function writeLocal(out, keys, t, x, y, z, root) {
  let rx=0,ry=0,rz=0;
  if(keys){
    let i=1;
    while(i<keys.length-1 && keys[i][0]<t)i++;
    const a=keys[i-1], b=keys[i], f=(t-a[0])/(b[0]-a[0]), g=1-f;
    if(root){
      x+=g*a[1]+f*b[1];y+=g*a[2]+f*b[2];z+=g*a[3]+f*b[3];
    }
    const j=root?4:1;
    rx=g*a[j]+f*b[j];ry=g*a[j+1]+f*b[j+1];rz=g*a[j+2]+f*b[j+2];
  }
  const a=Math.cos(rx),b=Math.sin(rx),c=Math.cos(ry),d=Math.sin(ry),e=Math.cos(rz),f=Math.sin(rz);
  out[0]=e*c;out[1]=f*c;out[2]=-d;out[3]=0;
  out[4]=e*d*b-f*a;out[5]=f*d*b+e*a;out[6]=c*b;out[7]=0;
  out[8]=e*d*a+f*b;out[9]=f*d*a-e*b;out[10]=c*a;out[11]=0;
  out[12]=x;out[13]=y;out[14]=z;out[15]=1;
}
function prepend(parent,out){
  for(let i=0;i<16;i+=4){
    const x=out[i],y=out[i+1],z=out[i+2],w=out[i+3];
    for(let j=0;j<4;j++)out[i+j]=parent[j]*x+parent[j+4]*y+parent[j+8]*z+parent[j+12]*w;
  }
}

// One sampler per actor. Reuses output buffers. 'world' already contains kart
// knock, heading and tumble. Detached matrices are absolute part pivot poses.
export function createCritterPose(rig){
  const order=[], output={}, root=new Float32Array(16), zero=[0,0,0];
  function visit(p){
    if(output[p])return;
    const parent=rig.chains[p];
    if(parent)visit(parent);
    const offset=sub(rig.parts[p],parent?rig.parts[parent]:zero);
    const target=output[p]=new Float32Array(16);
    order.push({p,offset,parent:parent?output[parent]:root,target});
  }
  Object.keys(rig.parts).forEach(visit);
  return function pose(name,elapsed,world,detached){
    const {length,tracks,loop}=rig.clips[name];
    const t=loop?((elapsed%length)+length)%length:Math.min(length,Math.max(0,elapsed));
    writeLocal(root,tracks.root,t,0,0,0,true);
    if(world)prepend(world,root);
    for(const {p,offset,parent,target} of order){
      if(detached?.[p])target.set(detached[p]);
      else{
        writeLocal(target,tracks[p],t,offset[0],offset[1],offset[2],false);
        prepend(parent,target);
      }
    }
    return output;
  };
}

export async function loadCritterCast() {
  const response=await fetch(new URL('../critter_anims.json',import.meta.url));
  if(!response.ok)throw Error('critter_anims.json HTTP '+response.status);
  const rigs=await response.json();
  return {rigs, meshes:buildCritterMeshes(rigs), createPose:createCritterPose};
}
