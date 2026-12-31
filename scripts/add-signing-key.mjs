#!/usr/bin/env node
/**
 * Adds a random Jwt:SigningKey to appsettings.Production.local.json (git-ignored) when it has none.
 * It never shows the key. Upload the file next to appsettings.json on the API site afterwards.
 *
 *   node scripts/add-signing-key.mjs [file]
 */
import { randomBytes } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const file = process.argv[2] ?? join(root, 'backend/src/IdealWeightNutrition.Api/appsettings.Production.local.json');

const settings = JSON.parse(readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
if (settings.Jwt?.SigningKey) {
  console.log('There is already a key; nothing was changed.');
} else {
  settings.Jwt = { ...settings.Jwt, SigningKey: randomBytes(48).toString('base64') };
  writeFileSync(file, JSON.stringify(settings, null, 2) + '\n');
  console.log('Key added.');
}
console.log(`Upload this file to the API site: ${file}`);
