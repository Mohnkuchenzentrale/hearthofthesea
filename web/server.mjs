// Kleiner Server zum Ausprobieren: node server.mjs <Ordner> [Port] [Ablage]. Mit Ablage nimmt er Bilder und Protokolle der Testläufe an.
import { createServer } from 'node:http';
import { spawn } from 'node:child_process';
import { readFile, writeFile, appendFile, mkdir } from 'node:fs/promises';
import { join, normalize, extname, basename } from 'node:path';
const [root = 'dist', port = 8123, box] = process.argv.slice(2);
const kinds = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.wasm': 'application/wasm', '.json': 'application/json', '.woff2': 'font/woff2', '.css': 'text/css' };
if (box) await mkdir(box, { recursive: true });
createServer(async (q, a) => {
  const path = decodeURIComponent(new URL(q.url, 'http://x').pathname);
  if (q.method === 'POST') {
    const parts = []; for await (const p of q) parts.push(p);
    const body = Buffer.concat(parts);
    if (box && path === '/log') await appendFile(join(box, 'log.txt'), body + '\n');
    else if (box && path.startsWith('/bild/')) await writeFile(join(box, basename(path)), body);
    a.writeHead(204).end(); return;
  }
  try {
    const file = join(root, normalize(path === '/' ? '/index.html' : path));
    const data = await readFile(file);
    a.writeHead(200, { 'content-type': kinds[extname(file)] ?? 'application/octet-stream', 'cache-control': 'no-cache' }).end(data);
  } catch { a.writeHead(404).end('fehlt'); }
}).on('error', e => {
  if (e.code !== 'EADDRINUSE') throw e;
  console.log(`Anschluss ${port} ist belegt. Laeuft das Spiel schon in einem anderen Fenster?`); process.exit(1);
}).listen(+port, '127.0.0.1', () => {
  console.log(`http://localhost:${port}`);
  // Erst jetzt nimmt der Server Anfragen an, früher zeigte der Browser einen Fehler.
  if (process.env.OPEN_BROWSER) spawn('cmd', ['/c', 'start', '', `http://localhost:${port}`], { stdio: 'ignore' });
});
