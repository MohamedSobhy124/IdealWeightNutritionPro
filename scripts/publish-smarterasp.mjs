#!/usr/bin/env node
/**
 * Builds the two upload folders for SmarterASP: publish/smarterasp/api and publish/smarterasp/web.
 * It uploads nothing. The shop pages are rendered from the API named in environment.prod.ts, so that
 * API must be live and reachable: publish the API first.
 *
 *   node scripts/publish-smarterasp.mjs [--skip-api] [--skip-web] [--skip-english] [--skip-seo-files]
 *                                       [--out <folder>] [--front <frontend folder>]
 */
import { execSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, extname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const args = process.argv.slice(2);
const has = (name) => args.includes(name);
const value = (name, fallback) => (has(name) ? resolve(args[args.indexOf(name) + 1]) : fallback);

const out = value('--out', join(root, 'publish', 'smarterasp'));
const front = value('--front', join(root, 'frontend'));
const api = join(out, 'api');
const web = join(out, 'web');

const run = (command, cwd, tries = 1) => {
  for (let attempt = 1; ; attempt++) {
    console.log(`\n> ${command}`);
    try {
      execSync(command, { cwd, stdio: 'inherit' });
      return;
    } catch {
      if (attempt >= tries) stop(`"${command}" failed, see above.`);
      // One page that waits too long for the live API fails the whole build. The API's request limit starts afresh after a minute.
      console.log(`\n"${command}" failed. Trying again in 65 seconds (${attempt + 1} of ${tries}) ...`);
      Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 65_000);
    }
  }
};
function stop(message) {
  console.error(`\nSTOPPED: ${message}`);
  process.exit(1);
}

if (!has('--skip-api')) {
  rmSync(api, { recursive: true, force: true });
  run(`dotnet publish backend/src/IdealWeightNutrition.Api/IdealWeightNutrition.Api.csproj -c Release -o "${api}" /p:UseAppHost=false`, root);
  const leaked = readdirSync(api, { recursive: true, encoding: 'utf8' }).filter((file) => /\.local\.json$|\.zip$|(^|[\\/])key-.*\.xml$/i.test(file));
  if (leaked.length) stop(`these files must not be uploaded: ${leaked.join(', ')}`);
}

if (!has('--skip-web')) {
  const settings = readFileSync(join(front, 'src/environments/environment.prod.ts'), 'utf8');
  const apiHost = /apiBaseUrl:\s*'(https?:\/\/[^/']+)/.exec(settings)?.[1];
  if (!apiHost) stop('apiBaseUrl in environment.prod.ts must be a full address: the static shop has no /api of its own.');
  console.log(`\nThe shop will use the API at ${apiHost}`);

  if (!existsSync(join(front, 'node_modules'))) run('npm ci', front);

  run('npm run build:smarterasp', front, 3);
  run('npm run verify:prerender', front);
  const arabic = join(front, 'dist/ideal-weight-nutrition-web/browser');
  if (!existsSync(join(arabic, 'index.csr.html'))) stop('the build has no index.csr.html.');

  rmSync(web, { recursive: true, force: true });
  mkdirSync(web, { recursive: true });
  cpSync(arabic, web, { recursive: true });
  cpSync(join(front, 'deploy/smarterasp/web.config'), join(web, 'web.config'));

  if (!has('--skip-english')) {
    run('npm run build:smarterasp:en', front, 3);
    run('npm run verify:prerender:en', front);
    const english = join(front, 'dist/ideal-weight-nutrition-web-en/browser');
    for (const file of readdirSync(english, { recursive: true, encoding: 'utf8' })) {
      // Bundles are named after their content, so both languages share the root. Pages go under _en.
      const isBundle = dirname(file) === '.' && ['.js', '.css'].includes(extname(file));
      const isPage = /(^|[\\/])index\.html$/.test(file);
      if (isBundle) cpSync(join(english, file), join(web, file), { force: false });
      else if (isPage) cpSync(join(english, file), join(web, '_en', file));
    }
  }

  if (!existsSync(join(web, 'index.html'))) stop('there is no index.html, so IIS would answer 403.');

  if (!has('--skip-seo-files')) {
    for (const file of ['sitemap.xml', 'robots.txt']) {
      const response = await fetch(`${apiHost}/${file}`).catch((error) => stop(`${apiHost}/${file}: ${error.message}`));
      if (!response.ok) stop(`${apiHost}/${file} answered ${response.status}.`);
      writeFileSync(join(web, file), await response.text());
    }
    if (!readFileSync(join(web, 'robots.txt'), 'utf8').includes('Sitemap: https://idealweightnutrition.ae/sitemap.xml')) {
      stop('robots.txt does not name https://idealweightnutrition.ae/sitemap.xml. Check SiteSettings:BaseUrl on the API.');
    }
  }
}

console.log('\nDone. Upload the contents of:');
if (!has('--skip-api')) console.log(`  API site   <= ${api}`);
if (!has('--skip-web')) console.log(`  Shop site  <= ${web}`);
