// Legt das fertige Spiel in das Repository einer Webseite: node einbauen.mjs <Ordner des Repositorys>
// Vorher bauen: dotnet publish -c Release -o dist. Schreibt nur nach site/heart-of-the-sea/ und in tools/seitendateien.txt.
import { createHash } from 'node:crypto';
import { cp, mkdir, readFile, readdir, rm, writeFile } from 'node:fs/promises';
import { join, relative } from 'node:path';

const name = 'heart-of-the-sea', from = join(import.meta.dirname, 'dist', 'wwwroot'), repo = process.argv[2];
if (!repo) throw new Error('Ordner der Webseite fehlt.');
const list = join(repo, 'tools', 'seitendateien.txt'), to = join(repo, 'site', name);
const listed = await readFile(list, 'utf8');
const read = f => readFile(join(to, f), 'utf8');
const stamp = async f => createHash('sha256').update(await readFile(join(to, f))).digest('hex').slice(0, 8);
async function swap(file, pairs) {
  let text = (await read(file)).replaceAll('\r\n', '\n');
  for (const [a, b] of pairs) { if (text.split(a).length !== 2) throw new Error(`${file}: "${a}" steht nicht genau einmal darin.`); text = text.replace(a, () => b); }
  await writeFile(join(to, file), text);
}

const files = async at => (await readdir(at, { recursive: true, withFileTypes: true })).filter(f => f.isFile()).map(f => relative(at, join(f.parentPath, f.name)).replaceAll('\\', '/')).sort();
if ((await files(from)).some(f => /\.(cs|pdb|map)$/.test(f))) throw new Error('Im fertigen Spiel liegen Quelldateien.');
await rm(to, { recursive: true, force: true });
await mkdir(to, { recursive: true });
await cp(from, to, { recursive: true });

// Der Testmodus schickt Protokolle an den Server. Auf der echten Seite hat er nichts zu suchen.
await swap('host.js', [['const query = new URLSearchParams(location.search);', 'const query = new URLSearchParams();']]);
await swap('main.js', [["const test = new URLSearchParams(location.search).has('test');", 'const test = false;']]);

// Der Server lässt Browser Dateien ein Jahr lang behalten. Die Kennung wechselt mit dem Inhalt, dann laden sie neu.
await swap('main.js', [["'./_framework/dotnet.js'", `'./_framework/dotnet.js?v=${await stamp('_framework/dotnet.js')}'`], ["'./host.js'", `'./host.js?v=${await stamp('host.js')}'`]]);
await swap('index.html', [
  ['src="main.js"', `src="main.js?v=${await stamp('main.js')}"`],
  ['url(schrift.woff2)', `url(schrift.woff2?v=${await stamp('schrift.woff2')})`],
  ['</style>', `#fuss { grid-area: 1 / 1; align-self: end; z-index: 1; padding: 1.1rem; display: flex; flex-wrap: wrap; justify-content: center; gap: .3rem 1.6rem; font-size: 14px; }
.spielt #fuss { display: none; }
#fuss a { color: #cfe6ecb3; text-underline-offset: 3px; }
#fuss a:hover, #fuss a:focus-visible { color: #9af5ea; }
</style>`],
  ['</main>', '</main>\n<footer id="fuss"><a href="../#projekte">Zurück zur Webseite</a><a href="../impressum.html">Impressum</a><a href="../datenschutz.html">Datenschutz</a></footer>'],
]);

const mine = (await files(to)).map(f => `${name}/${f}`), eol = listed.includes('\r\n') ? '\r\n' : '\n';
const rest = listed.split(/\r?\n/).filter(l => l && !l.startsWith(name + '/'));
await writeFile(list, [...rest, ...mine].sort((a, b) => a < b ? -1 : a > b ? 1 : 0).join(eol) + eol);
console.log(`${mine.length} Dateien nach ${to}`);
