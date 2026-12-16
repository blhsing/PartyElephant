// Party Elephant Online, browser TV view: the hosts' voice and captions. Each `say` line ({seat, clip, text, ms}) plays its cached clip
// (GET api/online/speech/{clip}.ogg) unless muted, and its caption shows for the clip's length (or `ms`). Lines queue (at most 3 waiting;
// older ones are dropped, as the TV drops stale calls); the other host's answer hands over at once. Mute is stored in `pe.tvmute`.
//   const v = createVoice({ clipUrl, onCaption(line|null), audio: () => new Audio() });  v.say(line); v.setMuted(b); v.muted; v.destroy()

const MUTE_KEY = 'pe.tvmute';
export function loadMuted() { try { return localStorage.getItem(MUTE_KEY) === '1'; } catch { return false; } }
function saveMuted(m) { try { localStorage.setItem(MUTE_KEY, m ? '1' : '0'); } catch { /* private mode */ } }

export function createVoice(opts = {}) {
  const clipUrl = opts.clipUrl || ((c) => 'api/online/speech/' + encodeURIComponent(c) + '.ogg');
  const mkAudio = opts.audio || (() => (typeof Audio === 'function' ? new Audio() : null));
  const now = opts.now || (() => performance.now());
  let muted = loadMuted(), cur = null, queue = [], timer = 0, audio = null, destroyed = false, blocked = false;
  const caption = (l) => { if (opts.onCaption) opts.onCaption(l); };
  let speakingNow = false;
  const speaking = (on) => { if (on !== speakingNow) { speakingNow = on; if (opts.onSpeaking) opts.onSpeaking(on); } };

  function next() {
    clearTimeout(timer);
    if (audio) { try { audio.pause(); } catch { /* */ } audio = null; }
    cur = queue.shift() || null;
    caption(cur);
    if (!cur) { speaking(false); return; }
    cur.at = now();
    let ms = cur.ms;
    if (muted || !cur.clip) speaking(false);
    if (!muted && cur.clip) {
      const a = mkAudio();
      if (a) {
        audio = a;
        a.src = clipUrl(cur.clip);
        a.onended = () => { if (audio === a) next(); };
        a.onerror = () => { /* no clip: the caption stays for its time */ };
        a.onloadedmetadata = () => { if (audio === a && Number.isFinite(a.duration) && a.duration > 0) { clearTimeout(timer); timer = setTimeout(() => { if (audio === a) next(); }, a.duration * 1000 + 700); } };
        const p = a.play && a.play();
        if (p && p.then) p.then(() => { if (audio === a) speaking(true); }, () => { blocked = true; speaking(false); if (opts.onBlocked) opts.onBlocked(); });
      }
    }
    timer = setTimeout(next, ms + 400);
  }
  return {
    say(line) {
      if (destroyed || !line || !(line.text || line.clip)) return;
      // a line that cuts the one before it (the service's `cut`), or the other host answering while one speaks: hand over at once; the
      // same host's next line waits its turn
      if (cur && (line.cut || (line.seat !== cur.seat && now() - cur.at > 600))) { queue = [line]; next(); return; }
      queue.push(line);
      while (queue.length > 3) queue.shift();
      if (!cur) next();
    },
    setMuted(m) { muted = !!m; saveMuted(muted); if (muted && audio) { try { audio.pause(); } catch { /* */ } audio = null; speaking(false); } },
    get muted() { return muted; },
    get current() { return cur; },
    /** The browser refused to play before a click (autoplay policy): true until a play succeeds after a user gesture. */
    get blocked() { return blocked; },
    unblock() { blocked = false; },
    destroy() { destroyed = true; clearTimeout(timer); if (audio) { try { audio.pause(); } catch { /* */ } } queue = []; cur = null; speaking(false); },
  };
}
