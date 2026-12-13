// Dev harness: acts as the TV (display client) of a local dev server so a desktop browser phone can drive Jingle Pop
// against the real sim with bots.   node web/test/pop-host.mjs [displayPort=47800] [cmd...]
//   dotnet run --project src/PartyElephant.Server -- --dev --bots 12 --no-network --fresh --data <dir>
//   commands: pop (select only Jingle Pop; popMinutes 2 for a short match), start, force (practice -> countdown), next, newgame, watch (stay connected, log phase changes)
const port = Number(process.argv[2]) || 47800;
const cmds = process.argv.slice(3);
const ws = new WebSocket(`ws://127.0.0.1:${port}/display`);
let settings = null, phase = '', n = 0;
const send = (o) => ws.send(JSON.stringify(o));
const host = (cmd, extra = {}) => send({ t: 'host', cmd, id: String(++n), ...extra });
ws.onmessage = (ev) => {
  const m = JSON.parse(ev.data);
  if (m.t === 'state' || m.t === 'session') { if (m.settings) settings = m.settings; if (m.phase && m.phase !== phase) { phase = m.phase; console.log('phase', phase, m.minigame ? m.minigame.id : ''); } }
  else if (m.t === 'reply') console.log('reply', m.cmd, m.ok, m.error || '');
};
ws.onopen = async () => {
  await new Promise((r) => setTimeout(r, 800));
  for (const c of cmds) {
    if (c === 'pop') host('settings', { settings: { ...(settings || {}), minigames: ['pop'], popMinutes: 3 } });
    else if (c.startsWith('bots')) host('addBots', { count: Number(c.slice(4)) || 12 });
    else if (c === 'start') host('start');
    else if (c === 'force') host('forceStart');
    else if (c === 'next') host('next');
    else if (c === 'newgame') host('newGame');
    else if (c === 'watch') { await new Promise((r) => setTimeout(r, 600000)); }
    await new Promise((r) => setTimeout(r, 900));
  }
  setTimeout(() => process.exit(0), 500);
};
ws.onerror = (e) => { console.log('ws error', e.message || e); process.exit(1); };
