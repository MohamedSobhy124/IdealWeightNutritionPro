#!/usr/bin/env node
/**
 * Builds and uploads to SmarterASP. Works in cmd. The sign-in comes from the publish settings files of the
 * hosting panel (keep them outside the repository); it is never shown.
 *
 *   node scripts/deploy-smarterasp.mjs api <site1.publishSettings> [--with-settings] [--what-if]
 *   node scripts/deploy-smarterasp.mjs web <site3.publishSettings> [--what-if]
 *
 * --with-settings also replaces appsettings.Production.local.json on the server with the one from here.
 * --what-if only lists what would change. Nothing on the server is ever deleted.
 */
import { spawnSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const [part, settingsFile, ...flags] = process.argv.slice(2);
const SITES = { api: 'idealweight-001-site1', web: 'idealweight-001-site3' };
const MSDEPLOY = 'C:\\Program Files\\IIS\\Microsoft Web Deploy V3\\msdeploy.exe';

const stop = (message) => {
  console.error(`\nSTOPPED: ${message}`);
  process.exit(1);
};

const site = SITES[part];
if (!site || !settingsFile) stop('use: node scripts/deploy-smarterasp.mjs api|web <file.publishSettings>');
if (!existsSync(settingsFile)) stop(`${settingsFile} was not found.`);
if (!existsSync(MSDEPLOY)) stop('Microsoft Web Deploy is not installed.');
if (!new RegExp(`msdeploySite="${site}"`, 'i').test(readFileSync(settingsFile, 'utf8'))) {
  stop(`that file is not for ${site}, where the ${part === 'api' ? 'API' : 'shop'} belongs.`);
}

function upload(from, to, ...rules) {
  console.log(`\nUploading ${from}\n       to ${to}`);
  const args = [
    '-verb:sync',
    `-source:contentPath="${from}"`,
    `-dest:contentPath="${to}",publishSettings="${resolve(settingsFile)}",authType="Basic"`,
    '-enableRule:DoNotDeleteRule',
    '-retryAttempts:3',
    ...rules,
    ...(flags.includes('--what-if') ? ['-whatif'] : []),
  ];
  const result = spawnSync(MSDEPLOY, args, { argv0: `"${MSDEPLOY}"`, stdio: 'inherit', windowsVerbatimArguments: true });
  if (result.error) stop(`the upload tool did not start: ${result.error.message}`);
  if (result.status !== 0) stop('the upload failed, see above. 401 means the password in the file is not right.');
}

const build = spawnSync(
  process.execPath,
  [join(root, 'scripts/publish-smarterasp.mjs'), part === 'api' ? '--skip-web' : '--skip-api'],
  { stdio: 'inherit' },
);
if (build.status !== 0) stop('the build failed, so nothing was uploaded.');

if (flags.includes('--with-settings')) {
  const file = 'appsettings.Production.local.json';
  const local = join(root, 'backend/src/IdealWeightNutrition.Api', file);
  if (!JSON.parse(readFileSync(local, 'utf8').replace(/^\uFEFF/, '')).Jwt?.SigningKey) {
    stop('that settings file has no key: run node scripts/add-signing-key.mjs first.');
  }
  upload(local, `${site}/${file}`);
}

// The API holds its files open, so it is taken offline while they are replaced.
upload(join(root, 'publish/smarterasp', part), site, ...(part === 'api' ? ['-enableRule:AppOffline'] : []));

const check = `https://${site}.ftempurl.com${part === 'api' ? '/api/health' : '/'}`;
for (let attempt = 1; !flags.includes('--what-if'); attempt++) {
  const status = await fetch(check, { signal: AbortSignal.timeout(20_000) }).then((r) => r.status, (e) => e.message);
  console.log(`${check}: ${status}`);
  if (status === 200) break;
  if (attempt === 8) stop('uploaded, but the site does not answer. See the newest stdout file in its logs folder.');
  await new Promise((done) => setTimeout(done, 5_000));
}
console.log('\nDone.');
