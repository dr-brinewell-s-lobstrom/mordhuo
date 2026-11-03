"""MORDHUO waves control panel: sliders for every knob in mordhuo-water.json, applied live.

With Randomize on (the default), the client makes every knob wander around the value set here, so the
sliders set the centre of the sea's moods rather than the sea itself; turn it off to see a value exactly.

    python -I tools/waterpanel.py [--port 8770] [--no-browser] [--client <client folder> ...]

Serves a page on http://127.0.0.1:<port>/ (loopback only) and opens it. Each slider writes the
settings file beside every MORDHUO client it knows (the local client, the dev build the stage camera
uses, and any folder given with --client: the one holding mordhuo.exe); a running client re-reads it within a tenth of a second (MordhuoWater.Poll), so the sea
changes as the slider moves. The file is overwritten in place, never through a temporary copy and a
rename (churn like that can look like ransomware to a malware scanner).

Live values: the client sends the values it is using (the randomizer's, not the file's) four times a
second as a datagram to 127.0.0.1:8771; the page shows each as an orange marker on its slider and a
readout beside the set value.

"Reset" deletes the files; a running client writes its built-in defaults straight back.
"Save preset" keeps the current settings under build-check/water/presets/, "Load" puts one back.
"""
import argparse
import json
import os
import re
import socket
import threading
import time
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TARGETS = [
    os.path.join(ROOT, "localclient", "mordhuo-water.json"),
    os.path.join(ROOT, "repos", "ClassicUO", "bin", "Release", "net10.0", "mordhuo-water.json"),
]
PRESETS = os.path.join(ROOT, "build-check", "water", "presets")
# Presets that ship with the tool (the default look, "nice"): listed and loaded beside one's own, which win by name.
SHIPPED = os.path.join(ROOT, "tools", "water-presets")
_lock = threading.Lock()
LIVE_PORT = 8771
_live = {"values": None, "at": 0.0}


def listen_live():
    """The client's live values, from its datagrams (MordhuoWater.SendLive)."""
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind(("127.0.0.1", LIVE_PORT))
    while True:
        data, _ = sock.recvfrom(65536)
        try:
            _live["values"] = json.loads(data.decode("utf-8"))
            _live["at"] = time.time()
        except ValueError:
            pass


def read_settings():
    for t in TARGETS:
        if os.path.exists(t):
            try:
                with open(t, encoding="utf-8") as f:
                    return json.load(f), t
            except (OSError, ValueError):
                continue
    return None, None


def write_settings(data):
    text = json.dumps(data, indent=2) + "\n"
    written = []
    with _lock:
        for t in TARGETS:
            if os.path.isdir(os.path.dirname(t)):
                with open(t, "w", encoding="utf-8", newline="\n") as f:
                    f.write(text)
                written.append(t)
    return written


PAGE = r"""<!doctype html>
<html><head><meta charset="utf-8"><title>MORDHUO waves</title>
<style>
 body { background:#0d1b26; color:#cfe3f0; font:13px/1.35 Segoe UI, sans-serif; margin:0; }
 header { position:sticky; top:0; background:#0a1520; padding:8px 14px; border-bottom:1px solid #234; z-index:2;
          display:flex; gap:10px; align-items:center; flex-wrap:wrap; }
 h1 { font-size:16px; margin:0 12px 0 0; color:#7fc6ff; }
 main { display:grid; grid-template-columns:repeat(auto-fill, minmax(420px, 1fr)); gap:12px; padding:12px; }
 section { background:#112433; border:1px solid #23435a; border-radius:6px; padding:8px 12px; }
 h2 { font-size:13px; margin:2px 0 8px; color:#9fd4ff; text-transform:uppercase; letter-spacing:.05em; }
 .row { display:grid; grid-template-columns:150px 1fr 58px 58px; gap:8px; align-items:center; margin:3px 0; }
 .track { position:relative; } .track input { width:100%; display:block; }
 .mark { position:absolute; top:-2px; bottom:-2px; width:3px; background:#ffa040; border-radius:2px; pointer-events:none; display:none; }
 .live { text-align:right; font-variant-numeric:tabular-nums; color:#ffb060; }
 .row label { color:#b8d2e3; } .row .val { text-align:right; font-variant-numeric:tabular-nums; color:#fff; }
 .help { grid-column:1 / -1; color:#6f8ea3; font-size:11px; margin:-2px 0 4px; }
 input[type=range] { width:100%; }
 button, select, input[type=text] { background:#1c3a50; color:#dff; border:1px solid #3a6a8a; border-radius:4px; padding:4px 9px; }
 button:hover { background:#285070; }
 .wave { border-top:1px dashed #2a4d66; padding-top:6px; margin-top:6px; }
 #status { color:#8fb; margin-left:auto; font-size:12px; }
</style></head><body>
<header>
 <h1>MORDHUO waves</h1>
 <button onclick="reset()">Reset to built-in defaults</button>
 <input id="preset" type="text" placeholder="preset name" size="14">
 <button onclick="savePreset()">Save preset</button>
 <select id="presets"></select><button onclick="loadPreset()">Load</button>
 <span id="livestate" style="color:#ffb060"></span>
 <span id="status">connecting…</span>
</header>
<main id="main"></main>
<script>
const G = [
 ["Randomizer", [
  ["Randomize","bool",null,null,null,"Every knob below wanders on its own around the value set here (the wind stays locked)"],
  ["RandomizeAmount","num",0,3,0.01,"How far they wander (0 = sit exactly on the values set)"],
  ["RandomizeRate","num",0.1,5,0.01,"How fast they wander"],
  ["Chaos","num",0,5,0.01,"How often a gust throws a knob somewhere unexpected, and how often the rare switches flip"],
 ]],
 ["Ocean (the FFT sea)", [
  ["Model","choice",["ocean","waves"],null,null,"ocean: thousands of waves from a wind-sea spectrum, with foam; waves: the hand-set swell and chop below"],
  ["Ocean.HeightZ","num",0,40,0.1,"Significant wave height, in Z (4 px each)"],
  ["Ocean.PeakWavelengthTiles","num",2,60,0.1,"Size of the dominant waves: the scale of the whole pattern"],
  ["Ocean.Choppiness","num",0,8,0.01,"Sideways bunching toward crests: sharper crests, more foam"],
  ["Ocean.SpreadPower","num",0,16,0.1,"How closely waves follow the wind: low = confused, short-crested sea; high = long, orderly crests"],
  ["Ocean.AgainstWind","num",0,1,0.01,"How much travels against the wind"],
  ["Ocean.SmallCutoffTiles","num",0,4,0.01,"Damps waves shorter than this"],
  ["Ocean.TimeScale","num",0.1,0.5,0.01,"Speed of everything (held to 0.1-0.5: faster is messy)"],
  ["Ocean.Evolve","num",0,0.5,0.001,"How fast the sea turns into a different sea (radians/s)"],
  ["Ocean.DetailGain","num",0,3,0.01,"Strength of the fine chop (the small patch)"],
  ["Ocean.PatchTiles","num",8,200,0.1,"Big patch size (it repeats over this many tiles)"],
  ["Ocean.DetailPatchTiles","num",2,60,0.1,"Small patch size"],
  ["Ocean.SplitWavelengthTiles","num",1,20,0.1,"Where the big patch's waves end and the small patch's begin"],
  ["Ocean.FoamThreshold","num",-1,1.5,0.01,"Squeeze where foam begins: higher = more foam"],
  ["Ocean.FoamWidth","num",0.01,2,0.01,"How gradually it builds"],
  ["Ocean.FoamSeconds","num",0,20,0.1,"How long it lingers"],
  ["Ocean.FoamStrength","num",0,2,0.01,"How white it gets"],
  ["Ocean.LightGain","num",0,8,0.01,"Light and shade on the ocean's slopes (on top of LightGain): the dark troughs"],
 ]],
 ["Both models: surface", [
  ["Enabled","bool",null,null,null,"Waves on or off (off: classic flat water)"],
  ["AmplitudeScale","num",0,4,0.01,"All wave heights x this"],
  ["WavelengthScale","num",0.2,4,0.01,"All wavelengths x this: bigger = seen from lower down (speeds follow, as real water)"],
  ["SpeedScale","num",0,4,0.01,"All motion x this (time)"],
  ["SteepnessScale","num",0,2,0.01,"Crest sharpness x this (sideways bunching)"],
  ["LightGain","num",0,6,0.01,"How strongly slopes light and shade"],
 ]],
 ["Drawing", [
  ["Subdivisions","int",1,8,1,"Quads per tile edge: 1 = UO hill facets; more = rounder crests and finer chop, more cost"],
  ["StepMs","int",0,400,10,"0 = smooth; else the waves move in steps this long (hand-animated look)"],
  ["VaryTiles","bool",null,null,null,"Mirror each tile's art by position: breaks the repeating speckle"],
 ]],
 ["Wind patches", [
  ["Patchiness","num",0,1,0.01,"How much rougher and calmer stretches of sea differ"],
  ["PatchTiles","num",4,200,1,"Size of the patches"],
  ["PatchSpeed","num",0,5,0.01,"How fast they drift (tiles/s)"],
 ]],
 ["Coast", [
  ["ShoreTiles","num",0,12,0.1,"Waves ease to nothing over this many tiles from land"],
  ["CalmUnderStatics","bool",null,null,null,"Docks and other statics over water calm it too"],
 ]],
 ["Waves model: spectrum (chop)", [
  ["Spectrum.Count","int",0,32,1,"How many generated waves"],
  ["Spectrum.Seed","int",0,999,1,"Another seed, another sea"],
  ["Spectrum.WindDegrees","locked",null,null,null,"Wind direction: locked at -70 (the Captain, 2026-11-02)"],
  ["Spectrum.SpreadDegrees","num",0,180,1,"How far either side of the wind they spread"],
  ["Spectrum.MinWavelengthTiles","num",0.5,20,0.1,"Shortest (too short for the grid fades out: raise Subdivisions)"],
  ["Spectrum.MaxWavelengthTiles","num",0.5,60,0.1,"Longest"],
  ["Spectrum.AmplitudeZ","num",0,6,0.01,"Height of the longest, in Z (4 px)"],
  ["Spectrum.AmplitudePower","num",0,3,0.01,"How much smaller the shorter ones are (1 = in proportion)"],
  ["Spectrum.SpeedAtMax","num",0,8,0.01,"Speed of the longest, tiles/s (shorter ones slower, as real water)"],
  ["Spectrum.Steepness","num",0,1,0.01,"Their crest sharpness"],
 ]],
];
const W = [
 ["DirectionDegrees",-180,180,1,"dir °"],["WavelengthTiles",0.5,80,0.1,"length"],["AmplitudeZ",0,8,0.01,"height Z"],
 ["SpeedTilesPerSecond",0,10,0.01,"speed"],["Steepness",0,1,0.01,"steepness"],["Phase",0,6.283,0.01,"phase"],
];
let S = null, timer = null;
const get = (o,p) => p.split('.').reduce((a,k)=> a==null?undefined:a[k], o);
const set = (o,p,v) => { const ks=p.split('.'); let a=o; for (let i=0;i<ks.length-1;i++){ a[ks[i]] = a[ks[i]]||{}; a=a[ks[i]]; } a[ks.at(-1)] = v; };
const fmt = (v,step) => step>=1 ? String(Math.round(v)) : Number(v).toFixed(step<0.1?2:1);
const LIVE = {};
function row(container, key, kind, min, max, step, help, obj, liveKey) {
  liveKey = liveKey || key;
  const d = document.createElement('div'); d.className='row';
  const lab = document.createElement('label'); lab.textContent = key.split('.').at(-1); d.appendChild(lab);
  if (kind==='choice') {
    const sel=document.createElement('select'); for (const o of min) { const op=document.createElement('option'); op.textContent=o; sel.appendChild(op); }
    sel.value=get(obj,key)||min[0]; sel.onchange=()=>{ set(obj,key,sel.value); push(); }; d.appendChild(sel); d.appendChild(document.createElement('span')); d.appendChild(document.createElement('span'));
  } else if (kind==='locked') {
    const t=document.createElement('span'); t.textContent='-70 (locked)'; t.style.color='#fc8'; d.appendChild(t); d.appendChild(document.createElement('span')); d.appendChild(document.createElement('span'));
  } else if (kind==='bool') {
    const c=document.createElement('input'); c.type='checkbox'; c.checked=!!get(obj,key);
    c.onchange=()=>{ set(obj,key,c.checked); push(); }; d.appendChild(c); d.appendChild(document.createElement('span'));
    const lv=document.createElement('span'); lv.className='live'; d.appendChild(lv); LIVE[liveKey]={out:lv, bool:true};
  } else {
    const r=document.createElement('input'); r.type='range'; r.min=min; r.max=max; r.step=step;
    const v=get(obj,key); r.value = v ?? min; const out=document.createElement('span'); out.className='val'; out.textContent = v==null?'–':fmt(v,step);
    r.oninput=()=>{ const n = kind==='int'?parseInt(r.value):parseFloat(r.value); set(obj,key,n); out.textContent=fmt(n,step); push(); };
    const tr=document.createElement('div'); tr.className='track'; tr.appendChild(r);
    const mk=document.createElement('div'); mk.className='mark'; tr.appendChild(mk);
    const lv=document.createElement('span'); lv.className='live';
    d.appendChild(tr); d.appendChild(out); d.appendChild(lv);
    LIVE[liveKey]={out:lv, mark:mk, min:+min, max:+max, step:+step};
  }
  container.appendChild(d);
  if (help) { const h=document.createElement('div'); h.className='help'; h.textContent=help; container.appendChild(h); }
}
function build() {
  for (const k in LIVE) delete LIVE[k];
  const m=document.getElementById('main'); m.innerHTML='';
  for (const [title, rows] of G) {
    const s=document.createElement('section'); s.innerHTML='<h2>'+title+'</h2>';
    for (const r of rows) row(s, r[0], r[1], r[2], r[3], r[4], r[5], S);
    m.appendChild(s);
  }
  const s=document.createElement('section'); s.innerHTML='<h2>Swell (hand-set waves)</h2>';
  (S.Waves||[]).forEach((w,i)=>{
    const d=document.createElement('div'); d.className='wave';
    const b=document.createElement('button'); b.textContent='remove wave '+(i+1); b.onclick=()=>{ S.Waves.splice(i,1); push(); build(); };
    d.appendChild(b);
    for (const [k,mn,mx,st,lab] of W) row(d, k, 'num', mn, mx, st, null, w, 'Waves.'+i+'.'+k);
    s.appendChild(d);
  });
  const add=document.createElement('button'); add.textContent='add a wave';
  add.onclick=()=>{ S.Waves=S.Waves||[]; S.Waves.push({DirectionDegrees:0,WavelengthTiles:10,AmplitudeZ:1,SpeedTilesPerSecond:1.7,Steepness:0.3,Phase:0}); push(); build(); };
  s.appendChild(add); m.appendChild(s);
}
function status(t){ document.getElementById('status').textContent=t; }
function push(){ clearTimeout(timer); timer=setTimeout(async()=>{
  const r=await fetch('/api/settings',{method:'POST',body:JSON.stringify(S)}); const j=await r.json();
  status('applied to '+j.written+' client'+(j.written==1?'':'s')+' · '+new Date().toLocaleTimeString()); }, 50); }
async function load(){ const r=await fetch('/api/settings'); const j=await r.json();
  if (!j.settings){ status('no settings file yet: start a MORDHUO client (it writes its defaults)'); setTimeout(load,1000); return; }
  S=j.settings; build(); status('loaded from '+j.from); }
async function reset(){ await fetch('/api/reset',{method:'POST'}); status('reset: waiting for the client to write its defaults…'); setTimeout(load,600); }
async function presets(){ const r=await fetch('/api/presets'); const j=await r.json(); const sel=document.getElementById('presets');
  sel.innerHTML=j.map(n=>'<option>'+n+'</option>').join(''); }
async function savePreset(){ const n=document.getElementById('preset').value.trim(); if(!n) return;
  await fetch('/api/presets/'+encodeURIComponent(n),{method:'POST',body:JSON.stringify(S)}); presets(); status('saved preset '+n); }
async function loadPreset(){ const n=document.getElementById('presets').value; if(!n) return;
  const r=await fetch('/api/presets/'+encodeURIComponent(n)); S=await r.json(); build(); push(); status('loaded preset '+n); }
async function live(){
  try {
    const r=await fetch('/api/live'); const j=await r.json(); const fresh = j.values && j.age < 2;
    for (const k in LIVE) {
      const e=LIVE[k]; const v = fresh ? j.values[k] : undefined;
      if (v===undefined) { e.out.textContent=''; if (e.mark) e.mark.style.display='none'; continue; }
      if (e.bool) { e.out.textContent = v ? 'on' : 'off'; continue; }
      e.out.textContent = fmt(v, e.step);
      const f=Math.min(1,Math.max(0,(v-e.min)/(e.max-e.min)));
      e.mark.style.display='block'; e.mark.style.left='calc('+(f*100)+'% - 1px)';
    }
    document.getElementById('livestate').textContent = fresh ? 'live: client connected' : 'live: no client';
  } catch (err) {}
  setTimeout(live, 250);
}
load(); presets(); live();
</script></body></html>"""


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def reply(self, code, body, kind="application/json"):
        data = body.encode("utf-8") if isinstance(body, str) else body
        self.send_response(code)
        self.send_header("Content-Type", kind)
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(data)

    def body(self):
        n = int(self.headers.get("Content-Length", 0))
        return self.rfile.read(n).decode("utf-8") if n else ""

    def do_GET(self):
        if self.path == "/":
            return self.reply(200, PAGE, "text/html; charset=utf-8")
        if self.path == "/api/settings":
            s, src = read_settings()
            return self.reply(200, json.dumps({"settings": s, "from": src}))
        if self.path == "/api/live":
            age = time.time() - _live["at"] if _live["at"] else 1e9
            return self.reply(200, json.dumps({"values": _live["values"], "age": age}))
        if self.path == "/api/presets":
            os.makedirs(PRESETS, exist_ok=True)
            names = sorted({f[:-5] for d in (PRESETS, SHIPPED) if os.path.isdir(d) for f in os.listdir(d) if f.endswith(".json")})
            return self.reply(200, json.dumps(names))
        m = re.fullmatch(r"/api/presets/([\w .-]+)", self.path.replace("%20", " "))
        if m:
            p = os.path.join(PRESETS, m.group(1) + ".json")
            if not os.path.exists(p):
                p = os.path.join(SHIPPED, m.group(1) + ".json")
            if os.path.exists(p):
                with open(p, encoding="utf-8") as f:
                    return self.reply(200, f.read())
        return self.reply(404, "{}")

    def do_POST(self):
        if self.path == "/api/settings":
            data = json.loads(self.body())
            return self.reply(200, json.dumps({"written": len(write_settings(data))}))
        if self.path == "/api/reset":
            with _lock:
                for t in TARGETS:
                    if os.path.exists(t):
                        os.remove(t)
            return self.reply(200, "{}")
        m = re.fullmatch(r"/api/presets/([\w .-]+)", self.path.replace("%20", " "))
        if m:
            data = json.loads(self.body())
            os.makedirs(PRESETS, exist_ok=True)
            with open(os.path.join(PRESETS, m.group(1) + ".json"), "w", encoding="utf-8", newline="\n") as f:
                f.write(json.dumps(data, indent=2) + "\n")
            return self.reply(200, "{}")
        return self.reply(404, "{}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=8770)
    ap.add_argument("--no-browser", action="store_true")
    ap.add_argument("--client", action="append", default=[], help="a client folder (where mordhuo.exe is)")
    a = ap.parse_args()
    for c in a.client:
        TARGETS.insert(0, os.path.join(os.path.abspath(c), "mordhuo-water.json"))
    server = ThreadingHTTPServer(("127.0.0.1", a.port), Handler)
    threading.Thread(target=listen_live, daemon=True).start()
    url = f"http://127.0.0.1:{a.port}/"
    print(f"MORDHUO waves panel: {url}  (Ctrl-C to stop)")
    for t in TARGETS:
        print("  writes", t)
    if not a.no_browser:
        threading.Timer(0.5, lambda: webbrowser.open(url)).start()
    server.serve_forever()


if __name__ == "__main__":
    main()
