import { dotnet } from './_framework/dotnet.js';
import * as host from './host.js';

const page = document.body, bar = document.getElementById('balken'), says = document.getElementById('meldung');
const test = new URLSearchParams(location.search).has('test');
const wait = ms => new Promise(r => setTimeout(r, ms));
const paint = () => new Promise(r => requestAnimationFrame(() => setTimeout(r, 0)));

document.getElementById('nochmal').onclick = () => location.reload();

function fail(e) {
  console.error(e);
  page.className = 'kaputt';
  says.textContent = host.ready ? 'Das Spiel ließ sich nicht starten. Lade die Seite neu oder probiere einen anderen Browser.' : 'Dein Browser unterstützt hier kein WebGL 2. Probiere Chrome, Edge oder Firefox, oder schalte dort die Hardwarebeschleunigung ein.';
}

// Am Handy fehlen Tastatur und Maus. Dort lädt das Spiel erst, wenn man es ausdrücklich will.
if (!test && matchMedia('(hover: none) and (pointer: coarse)').matches) {
  const loading = says.textContent;
  page.className = 'handy';
  says.textContent = 'Heart of the Sea spielt man mit Tastatur und Maus. Öffne die Seite am besten an einem Computer.';
  await new Promise(go => { document.getElementById('trotzdem').onclick = go; });
  page.className = '';
  says.textContent = loading;
}

try {
  if (!host.ready) throw new Error('kein WebGL 2');
  const font = document.fonts.load('600 20px Schrift');
  const runtime = await dotnet.withModuleConfig({ onDownloadResourceProgress: (done, all) => { bar.style.transform = `scaleX(${all ? done / all * 0.9 : 0})`; } }).create();
  runtime.setModuleImports('host', host);
  const game = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Godot.Host;
  host.bind(runtime, game);
  await font;
  host.begin();
  says.textContent = 'Das Meer stimmt sich ein …';
  bar.style.transform = 'scaleX(0.95)';
  await paint(); await wait(30);
  const from = performance.now();
  game.Start();
  host.log(`Aufgebaut in ${Math.round(performance.now() - from)} ms`);
  bar.style.transform = 'scaleX(1)';
  if (test) { page.className = 'spielt'; host.run(); }
  else {
    // Wer schon einen Durchgang hat, sieht, wo er weitergeht.
    const saved = game.Resume(), full = document.getElementById('voll'), small = document.getElementById('fenster');
    if (saved) [document.getElementById('wo').textContent, full.textContent, small.textContent] = [saved, 'Im Vollbild weiterspielen', 'Im Fenster weiterspielen'];
    page.className = saved ? 'bereit weiter' : 'bereit';
    const dive = async big => { if (big) await host.goFull(); await host.wake(); page.className = 'spielt'; document.getElementById('spiel').focus(); host.run(); };
    full.onclick = () => dive(true);
    small.onclick = () => dive(false);
  }
} catch (e) { fail(e); }
