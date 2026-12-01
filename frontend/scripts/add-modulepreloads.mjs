// Post-build: add <link rel="modulepreload"> for every chunk the app needs at start-up.
//
// Angular's build adds preload hints for at most 10 initial chunks. This app's main bundle
// statically imports ~20, so the rest (including the large framework chunks) are only
// discovered after main.js has downloaded and run, a second request wave that adds
// seconds on a slow host. This script walks main.js's static imports and adds the
// missing hints to every HTML file in the build output.
//
// Usage: node scripts/add-modulepreloads.mjs <dist dir> [more dist dirs...]
import fs from 'node:fs';
import path from 'node:path';

const STATIC_IMPORT = /(?:\bfrom|\bimport)\s*"\.\/((?:chunk|main|polyfills)-[A-Za-z0-9]+\.js)"/g;
const SCRIPT_SRC = /<script[^>]+src="([^"]*?(main-[A-Za-z0-9]+\.js))"/;
const PRELOAD_HREF = /<link[^>]+rel="modulepreload"[^>]+href="([^"]+)"/g;

function staticClosure(browserDir, entry) {
  const seen = new Set();
  const queue = [entry];
  while (queue.length) {
    const file = queue.shift();
    if (seen.has(file)) continue;
    seen.add(file);
    const full = path.join(browserDir, file);
    if (!fs.existsSync(full)) continue;
    for (const match of fs.readFileSync(full, 'utf8').matchAll(STATIC_IMPORT)) {
      if (!seen.has(match[1])) queue.push(match[1]);
    }
  }
  seen.delete(entry); // main itself is already loaded by its <script> tag
  return [...seen];
}

function htmlFiles(dir) {
  const out = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) out.push(...htmlFiles(full));
    else if (entry.name.endsWith('.html')) out.push(full);
  }
  return out;
}

function processDist(distDir) {
  const browserDir = fs.existsSync(path.join(distDir, 'browser')) ? path.join(distDir, 'browser') : distDir;
  if (!fs.existsSync(browserDir)) {
    console.error(`[modulepreload] not found: ${browserDir}`);
    process.exitCode = 1;
    return;
  }

  const closures = new Map();
  let filesChanged = 0;
  let hintsAdded = 0;

  for (const file of htmlFiles(browserDir)) {
    let html = fs.readFileSync(file, 'utf8');
    const script = html.match(SCRIPT_SRC);
    if (!script) continue;

    const [, mainSrc, mainFile] = script;
    const prefix = mainSrc.slice(0, mainSrc.length - mainFile.length); // keep the page's existing URL style
    if (!closures.has(mainFile)) closures.set(mainFile, staticClosure(browserDir, mainFile));

    const existing = new Set([...html.matchAll(PRELOAD_HREF)].map((m) => path.posix.basename(m[1])));
    const missing = closures.get(mainFile).filter((chunk) => !existing.has(chunk));
    if (missing.length === 0) continue;

    const links = missing.map((chunk) => `<link rel="modulepreload" href="${prefix}${chunk}">`).join('');
    html = html.includes('</head>') ? html.replace('</head>', `${links}</head>`) : links + html;
    fs.writeFileSync(file, html);
    filesChanged += 1;
    hintsAdded += missing.length;
  }

  const counts = [...closures.entries()].map(([main, list]) => `${main}: ${list.length} start-up chunks`).join(', ');
  console.log(`[modulepreload] ${browserDir}: ${counts || 'no main bundle found'}; added ${hintsAdded} hints to ${filesChanged} HTML files`);
}

const dirs = process.argv.slice(2);
if (dirs.length === 0) {
  console.error('Usage: node scripts/add-modulepreloads.mjs <dist dir> [...]');
  process.exit(1);
}
dirs.forEach(processDist);
