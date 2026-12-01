#!/usr/bin/env node
/**
 * Post-build SEO gate for the static prerender output.
 *
 *   node scripts/verify-prerender.mjs dist/ideal-weight-nutrition-web [ar|en]
 *
 * Fails (exit 1) when an indexable route was baked with an error state: missing title,
 * description or canonical, `noindex`, no H1, invalid JSON-LD, or a canonical on another host.
 */
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const distRoot = process.argv[2] ?? 'dist/ideal-weight-nutrition-web';
const lang = process.argv[3] ?? 'ar';
const expectedOrigin = 'https://idealweightnutrition.ae';

const manifest = JSON.parse(readFileSync(join(distRoot, 'prerendered-routes.json'), 'utf8'));
const routes = Object.keys(manifest.routes ?? manifest);
const problems = [];
const titles = new Map();

for (const route of routes) {
  const file = join(distRoot, 'browser', route === '/' ? '' : route, 'index.html');
  if (!existsSync(file)) {
    problems.push(`${route}: missing ${file}`);
    continue;
  }
  const html = readFileSync(file, 'utf8');
  const head = html.slice(0, html.indexOf('</head>'));
  const fail = (msg) => problems.push(`${route}: ${msg}`);

  const title = /<title>([^<]*)<\/title>/.exec(head)?.[1]?.trim();
  if (!title) fail('missing <title>');
  else titles.set(title, [...(titles.get(title) ?? []), route]);

  if (!/<meta name="description" content="[^"]{20,}"/.test(head)) fail('missing/short meta description');
  if (!/<meta name="robots" content="index,/.test(head)) fail('not indexable (robots meta)');
  if (!new RegExp(`<html[^>]*lang="${lang}"`).test(html)) fail(`html lang is not "${lang}"`);

  const canonical = /<link rel="canonical" href="([^"]+)"/.exec(head)?.[1];
  if (!canonical) fail('missing canonical');
  else if (!canonical.startsWith(expectedOrigin)) fail(`canonical on wrong host: ${canonical}`);

  for (const hreflang of ['ar', 'en', 'x-default']) {
    if (!head.includes(`hreflang="${hreflang}"`)) fail(`missing hreflang ${hreflang}`);
  }

  const h1 = html.match(/<h1[\s>]/g)?.length ?? 0;
  if (h1 !== 1) fail(`expected exactly one <h1>, found ${h1}`);

  for (const [, json] of html.matchAll(/<script type="application\/ld\+json"[^>]*>([\s\S]*?)<\/script>/g)) {
    try {
      JSON.parse(json);
    } catch (error) {
      fail(`invalid JSON-LD: ${error.message}`);
    }
  }
}

for (const [title, owners] of titles) {
  if (owners.length > 1) problems.push(`duplicate <title> "${title}" on ${owners.join(', ')}`);
}

if (problems.length) {
  console.error(`Prerender SEO check failed (${problems.length} problem(s)) in ${distRoot}:`);
  for (const p of problems) console.error(`  - ${p}`);
  process.exit(1);
}
console.log(`Prerender SEO check passed: ${routes.length} routes in ${distRoot} (${lang}).`);
