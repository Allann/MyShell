import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { generateContractTypes, outputPath } from '../../../src/Platform/WidgetSdk/scripts/contract-types.mjs';

test('the committed TypeScript contract types are generated from the current schema', async () => {
  assert.equal(await readFile(outputPath, 'utf8'), await generateContractTypes(),
    'src/Platform/WidgetSdk/src/contract.ts is stale; run npm run contract:generate in src/Platform/WidgetSdk.');
});
