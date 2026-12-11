import test from 'node:test';
import assert from 'node:assert/strict';
import { execSync } from 'node:child_process';
import { readdir, stat } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const sdk = fileURLToPath(new URL('../../../src/Platform/WidgetSdk/', import.meta.url));
const dist = path.join(sdk, 'dist');

async function outputTimes() {
  const files = (await readdir(dist)).filter((file) => file.endsWith('.js')).sort();
  return Object.fromEntries(await Promise.all(files.map(async (file) => [file, (await stat(path.join(dist, file))).mtimeMs])));
}

// Widgets bundle dist/*.js and their static asset manifests record its modification times, so rewriting
// an unchanged SDK changes every widget image and the Default scenario resets every widget's data.
test('building an unchanged SDK again leaves its output untouched', async () => {
  execSync('npm run build', { cwd: sdk, stdio: 'ignore' });
  const before = await outputTimes();
  assert.ok(Object.keys(before).length > 0, 'the SDK build produced no output');

  execSync('npm run build', { cwd: sdk, stdio: 'ignore' });

  assert.deepEqual(await outputTimes(), before);
});
