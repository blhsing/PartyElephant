namespace PartyElephant.Server.DevLink;

/// <summary>
/// Bare-bones developer phone at http://localhost:47801/__dev (not the real phone UI, which lives in web/play).
/// Keys: arrows/WASD = stick, Space = A, Shift = B. Several tabs = several players (each tab gets its own key
/// unless ?key= is given).
/// </summary>
internal static class DevPage
{
    public const string Html = """
<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Party Elephant dev phone</title>
<style>body{font:14px system-ui;margin:12px;max-width:720px}input,button{font:inherit;margin:2px}
#log{height:280px;overflow:auto;background:#111;color:#ddd;font:12px monospace;padding:6px;white-space:pre-wrap}
#state{background:#eef;padding:6px;font:12px monospace;white-space:pre-wrap;max-height:260px;overflow:auto}</style></head>
<body><h3>Party Elephant — dev phone</h3>
<div>name <input id="name" size="12"> avatar <input id="avatar" size="10" value="a01">
<button onclick="hello()">connect / hello</button><button onclick="send({t:'setName',name:val('name')})">setName</button>
<button onclick="send({t:'setAvatar',avatarId:val('avatar')})">setAvatar</button></div>
<div><button onclick="ready=!ready;send({t:'ready',ready})">toggle ready</button>
<button onclick="send({t:'quit'})">quit</button><button onclick="send({t:'rejoin'})">rejoin</button>
<button onclick="vis=!vis;send({t:'vis',visible:vis})">toggle visible</button>
<label><input type="checkbox" id="vib" checked onchange="send({t:'prefs',vibration:this.checked})">vibration</label></div>
<div>WE: <button onclick="send({t:'we',act:'unwrap'})">unwrap</button> steal gift <input id="gift" size="22">
<button onclick="send({t:'we',act:'steal',giftId:val('gift')})">steal</button>
photo <input type="file" id="file" accept="image/*" onchange="upload(this.files[0])"></div>
<div id="state"></div><div id="log"></div>
<script>
const qs=new URLSearchParams(location.search);
let key=qs.get('key')||sessionStorage.getItem('peKey');
if(!key){key=crypto.randomUUID().replaceAll('-','');sessionStorage.setItem('peKey',key);}
let ws,ready=false,vis=true,seq=0;const keys=new Set();
const val=id=>document.getElementById(id).value;
const log=s=>{const l=document.getElementById('log');l.textContent=(s+'\n'+l.textContent).slice(0,20000);};
function send(m){if(ws&&ws.readyState==1)ws.send(JSON.stringify(m));}
function hello(){if(ws)ws.close();ws=new WebSocket(`ws://${location.host}/ws`);
 ws.onopen=()=>send({t:'hello',playerKey:key,name:val('name')||null,avatarId:val('avatar')||null,lang:navigator.language.startsWith('zh')?'zh-TW':'en',client:'browser',ua:navigator.userAgent,vibration:document.getElementById('vib').checked});
 ws.onmessage=e=>{const m=JSON.parse(e.data);if(m.t==='state'){document.getElementById('state').textContent=JSON.stringify({phase:m.phase,paused:m.paused,round:m.round+'/'+m.rounds,you:m.you,playing:m.playing,phaseEndsIn:m.phaseEndsIn},null,1);}
  else if(m.t==='fb'){if(m.haptic){log('haptic '+m.haptic+' '+m.strength);if(navigator.vibrate)navigator.vibrate(30);}}
  else log(e.data.slice(0,400));};
 ws.onclose=e=>log('closed '+e.reason);}
addEventListener('keydown',e=>keys.add(e.key.toLowerCase()));addEventListener('keyup',e=>keys.delete(e.key.toLowerCase()));
setInterval(()=>{const k=x=>keys.has(x)?1:0;const sx=k('arrowright')+k('d')-k('arrowleft')-k('a');const sy=k('arrowup')+k('w')-k('arrowdown')-k('s');
 const b=(k(' ')?1:0)|(k('shift')?2:0);send({t:'in',sx,sy,b,tx:sx,ty:sy,f:k('f')*2,seq:++seq});},33);
async function upload(f){if(!f)return;const buf=new Uint8Array(await f.arrayBuffer());let s='';for(let i=0;i<buf.length;i++)s+=String.fromCharCode(buf[i]);
 const b64=btoa(s),upId=crypto.randomUUID(),N=48*1024;for(let i=0,q=0;i<b64.length;i+=N,q++)send({t:'photo',upId,seq:q,last:i+N>=b64.length,data:b64.slice(i,i+N)});}
document.addEventListener('visibilitychange',()=>send({t:'vis',visible:!document.hidden}));
</script></body></html>
""";
}
