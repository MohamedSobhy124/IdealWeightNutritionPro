// After a build: gives every rendered page the shared event replay line (src/security-headers.ts), then
// fails when a page holds a script that the content security policy would block, or when the policy of
// the static site (web.config) and of the Node server (src/security-headers.ts) differ.
//
// Usage: node scripts/apply-csp.mjs <dist dir>
import { isEarlyEventType } from '@angular/core/primitives/event-dispatch';
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const dist = path.resolve(process.argv[2] ?? 'dist/ideal-weight-nutrition-web');
const read = (file) => fs.readFileSync(path.join(root, file), 'utf8');
const problems = new Set();

const policy = /name="Content-Security-Policy" value="([^"]+)"/.exec(read('deploy/smarterasp/web.config'))?.[1] ?? '';
const source = read('src/security-headers.ts');
const nodeList = /CONTENT_SECURITY_POLICY = \[([\s\S]*?)\]\.join/.exec(source)?.[1] ?? '';
const nodePolicy = [...nodeList.matchAll(/^\s*"([^"]+)",?\s*$/gm)].map((match) => match[1]).join('; ');
const eventReplay = /EVENT_REPLAY =\s*'([^']+)'/.exec(source)?.[1] ?? '';
const sharedEvents = new Set(eventReplay.match(/"[a-z]+"/g));

if (!policy || policy !== nodePolicy) {
  problems.add('web.config and src/security-headers.ts have different policies.');
}

// Browsers hash the text after turning Windows line ends into single ones.
const hash = (code) => createHash('sha256').update(code.replace(/\r\n?/g, '\n')).digest('base64');
const isAllowed = (code) => policy.includes(`'sha256-${hash(code)}'`);
function check(file, what, code) {
  if (!isAllowed(code)) problems.add(`${file}: ${what} is not in the policy (sha256-${hash(code)}): ${code.trim().slice(0, 80)}`);
}

check('src/security-headers.ts', 'EVENT_REPLAY', eventReplay);
const contract = 'node_modules/@angular/core/event-dispatch-contract.min.js';
check(contract, 'the event replay script', read(contract));

// The Node server renders pages later, so their events are looked up in the templates.
const app = path.join(root, 'src/app');
for (const file of fs.readdirSync(app, { recursive: true, encoding: 'utf8' })) {
  if (!/\.(html|ts)$/.test(file) || file.endsWith('.spec.ts')) continue;
  for (const [, event] of fs.readFileSync(path.join(app, file), 'utf8').matchAll(/\(([a-z]+)(?:\.[a-z.]+)?\)="/g)) {
    if (isEarlyEventType(event) && !sharedEvents.has(`"${event}"`)) {
      problems.add(`${file}: add "${event}" to EVENT_REPLAY in src/security-headers.ts, and its new hash to both policies.`);
    }
  }
}

let pages = 0;
for (const folder of ['browser', 'server']) {
  const start = path.join(dist, folder);
  if (!fs.existsSync(start)) continue;
  for (const file of fs.readdirSync(start, { recursive: true, encoding: 'utf8' })) {
    if (!file.endsWith('.html')) continue;
    pages++;
    const full = path.join(start, file);
    const before = fs.readFileSync(full, 'utf8');
    const html = before.replace(/window\.__jsaction_bootstrap\(document\.body,"ng",\[[a-z",]*\],\[[a-z",]*\]\);/, (line) =>
      line.slice(line.indexOf('[')).match(/"[a-z]+"/g)?.every((event) => sharedEvents.has(event)) ? eventReplay : line,
    );
    if (html !== before) fs.writeFileSync(full, html);

    for (const [, attributes, code] of html.matchAll(/<script\b([^>]*)>([\s\S]*?)<\/script>/g)) {
      const isData = /type="(application\/(ld\+)?json|text\/plain)"/.test(attributes);
      if (!isData && !/\bsrc=/.test(attributes)) check(file, 'an inline script', code);
    }
    // Data blocks can hold HTML of their own as text, so they are left out here.
    const markup = html.replace(/<script\b[\s\S]*?<\/script>/g, '');
    for (const [tag] of markup.matchAll(/<[a-z][^<>]*\son[a-z]+="[^<>]*>/g)) {
      for (const [, name, code] of tag.matchAll(/\s(on[a-z]+)="([^"]*)"/g)) check(file, name, code);
    }
  }
}

if (!pages) problems.add(`No pages found in ${dist}.`);
if (problems.size) {
  console.error(['[csp] The browser would block parts of the shop:', ...[...problems].slice(0, 20)].join('\n  '));
  process.exit(1);
}
console.log(`[csp] ${pages} page(s) checked against the content security policy`);
