import test from 'node:test';
import assert from 'node:assert/strict';
import { emptyArrangement } from '../../../src/Platform/Shell/src/spatial/arrangement.ts';
import { loadSetup, saveSetup } from '../../../src/Platform/Shell/src/spatial/setups.ts';
import { zonesFor } from '../../../src/Platform/Shell/src/spatial/zones.ts';
import { opened } from './spatialFixtures.ts';

/** In-memory stand-in for the browser's localStorage. */
function memory(initial: Record<string, string> = {}) {
  const items = new Map(Object.entries(initial));
  return {
    getItem: (key: string) => items.get(key) ?? null,
    setItem: (key: string, value: string) => { items.set(key, value); },
    removeItem: (key: string) => { items.delete(key); },
    keys: () => [...items.keys()],
  };
}

const zones = zonesFor(3440, 1300, [{ left: 0, right: 3440, label: 'M1' }]);
const home = 'exact:External@2880x1620|External@2880x1620/Laptop@2560x1600';
const work = 'exact:Dell@3840x2160|Dell@3840x2160';

test('AC-1 each display setup keeps its own arrangement and zones', () => {
  const storage = memory();
  const atHome = opened(['a/main', 'b/main'], zones);
  const atWork = opened(['b/main'], zones);
  saveSetup(storage, home, atHome, zones);
  saveSetup(storage, work, atWork, zones);
  assert.deepEqual(loadSetup(storage, home), { arrangement: atHome, zones });
  assert.deepEqual(loadSetup(storage, work), { arrangement: atWork, zones });
});

test('AC-1 a setup seen for the first time starts empty, with no previous zones', () => {
  assert.deepEqual(loadSetup(memory(), home), { arrangement: emptyArrangement(), zones: null });
});

test('AC-14 the arrangement saved before display setups becomes the first setup\'s; later setups start empty', () => {
  const legacy = opened(['a/main', 'b/main'], zones);
  const storage = memory({ 'shell-spatial-arrangement': JSON.stringify(legacy), 'shell-spatial-zones': '[3440,1300]' });
  const first = loadSetup(storage, home);
  assert.deepEqual(first.arrangement, legacy);
  assert.equal(first.zones, null);
  assert.deepEqual(loadSetup(storage, work).arrangement, emptyArrangement());
  assert.deepEqual(loadSetup(storage, home).arrangement, legacy);
  assert.ok(!storage.keys().includes('shell-spatial-arrangement'));
});

test('anything unreadable starts the setup empty', () => {
  const storage = memory();
  saveSetup(storage, home, opened(['a/main'], zones), zones);
  const key = storage.keys()[0];
  storage.setItem(key, 'not json');
  assert.deepEqual(loadSetup(storage, home), { arrangement: emptyArrangement(), zones: null });
  storage.setItem(key, JSON.stringify({ arrangement: opened(['a/main'], zones), zones: { width: 'x' } }));
  assert.equal(loadSetup(storage, home).zones, null);
});
