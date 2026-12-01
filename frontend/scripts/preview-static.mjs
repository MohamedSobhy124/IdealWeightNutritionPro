#!/usr/bin/env node
/**
 * Local preview of the SmarterASP static deployment (no dependencies).
 * Mirrors deploy/smarterasp/web.config routing so prerendered output can be checked before upload:
 *
 *   /path?culture=en  -> dist/ideal-weight-nutrition-web-en/browser/<path>/index.html (if built)
 *   /path             -> dist/ideal-weight-nutrition-web/browser/<path>/index.html
 *   /path/            -> 301 /path
 *   anything else     -> index.csr.html (client-rendered shell)
 *
 *   npm run build:smarterasp && npm run build:smarterasp:en && node scripts/preview-static.mjs [port]
 */
import { createReadStream, existsSync, statSync } from 'node:fs';
import { createServer } from 'node:http';
import { dirname, extname, join, normalize } from 'node:path';
import { fileURLToPath } from 'node:url';

const port = Number(process.argv[2] ?? process.env.PORT ?? 4300);
const frontendRoot = join(dirname(fileURLToPath(import.meta.url)), '..');
const arRoot = join(frontendRoot, 'dist/ideal-weight-nutrition-web/browser');
const enRoot = join(frontendRoot, 'dist/ideal-weight-nutrition-web-en/browser');
const types = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
  '.png': 'image/png', '.ico': 'image/x-icon', '.svg': 'image/svg+xml', '.webmanifest': 'application/manifest+json',
  '.xml': 'application/xml', '.txt': 'text/plain; charset=utf-8', '.woff2': 'font/woff2',
};

const isFile = (p) => existsSync(p) && statSync(p).isFile();
const safe = (root, rel) => {
  const full = normalize(join(root, rel));
  return full.startsWith(root) ? full : null;
};

function send(res, file, status = 200) {
  const ext = extname(file);
  res.writeHead(status, {
    'Content-Type': types[ext] ?? 'application/octet-stream',
    'Cache-Control': ext === '.html' ? 'no-cache' : 'public, max-age=31536000, immutable',
  });
  createReadStream(file).pipe(res);
}

createServer((req, res) => {
  const url = new URL(req.url ?? '/', 'http://localhost');
  const path = decodeURIComponent(url.pathname);
  const rel = path.replace(/^\/+/, '');

  if (/^_en(\/|$)/.test(rel)) {
    res.writeHead(404).end('Not Found');
    return;
  }
  if (rel.length > 0 && path.endsWith('/')) {
    res.writeHead(301, { Location: path.replace(/\/+$/, '') + url.search }).end();
    return;
  }

  // Static assets: Arabic build first, then English build (hashed bundles differ per build).
  for (const root of [arRoot, enRoot]) {
    const file = safe(root, rel);
    if (rel && file && isFile(file)) return send(res, file);
  }

  if (url.searchParams.get('culture') === 'en') {
    const enPage = safe(enRoot, join(rel, 'index.html'));
    if (enPage && isFile(enPage)) return send(res, enPage);
  }
  const arPage = safe(arRoot, join(rel, 'index.html'));
  if (arPage && isFile(arPage)) return send(res, arPage);

  send(res, join(arRoot, 'index.csr.html'));
}).listen(port, () => console.log(`Static prerender preview on http://localhost:${port}`));
