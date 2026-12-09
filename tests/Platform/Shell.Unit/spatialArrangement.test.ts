import test from 'node:test';
import assert from 'node:assert/strict';
import { arrange, bringToCentre, close, defaultSize, emptyArrangement, raise, retidy, shake, viewState, type Arrangement } from '../../../src/Platform/Shell/src/spatial/arrangement.ts';
import { zonesFor } from '../../../src/Platform/Shell/src/spatial/zones.ts';
import type { Segment } from '../../../src/Platform/Shell/src/spatial/screens.ts';

const single = zonesFor(3440, 1300, [{ left: 0, right: 3440, primary: false, label: 'M1' }]);
const triple = zonesFor(5760, 1080, Array.from({ length: 3 }, (_, i): Segment => ({ left: i * 1920, right: (i + 1) * 1920, primary: false, label: `M${i + 1}` })));
const keys = ['cal/calendars', 'cal/jurisdictions', 'cal/definitions', 'calc/main'];
const states = (a: Arrangement) => Object.fromEntries(Object.entries(a.windows).map(([key, w]) => [key, viewState(w)]));

test('first arrangement: the first view is centred in the work area at the default size; the rest are stacked in the side bands', () => {
  const a = arrange(emptyArrangement(), keys, single);
  const first = a.windows['cal/calendars'];
  assert.deepEqual([first.tier, first.w, first.h, first.scale], ['focus', defaultSize.w, defaultSize.h, 1]);
  assert.equal(first.x, (single.focusLeft + single.focusRight - defaultSize.w) / 2);
  assert.deepEqual(states(a), { 'cal/calendars': 'centre', 'cal/jurisdictions': 'left side', 'cal/definitions': 'right side', 'calc/main': 'left side' });
  assert.ok(Object.values(a.windows).filter(w => w.tier === 'side').every(w => w.scale === 0.42));
});

test('views of a newly installed widget appear stacked in a side band; existing windows stay where they are', () => {
  const before = arrange(emptyArrangement(), keys, single);
  const after = arrange(before, [...keys, 'org/tree'], single);
  assert.equal(after.windows['org/tree'].tier, 'side');
  for (const key of keys) assert.deepEqual(after.windows[key], before.windows[key]);
  // Placed below the windows already in that band, not on top of them.
  const band = Object.values(before.windows).filter(w => w.tier === 'side' && w.side === after.windows['org/tree'].side);
  assert.ok(band.every(w => after.windows['org/tree'].y > w.y || after.windows['org/tree'].x !== w.x));
});

test('a removed widget\'s windows disappear', () => {
  const a = arrange(arrange(emptyArrangement(), keys, single), ['cal/calendars', 'cal/jurisdictions', 'cal/definitions'], single);
  assert.equal(a.windows['calc/main'], undefined);
});

test('a closed view stays closed until brought back, which centres it at its previous work-area place', () => {
  let a = arrange(emptyArrangement(), keys, single);
  a = close(a, 'cal/jurisdictions');
  assert.equal(viewState(a.windows['cal/jurisdictions']), 'closed');
  a = arrange(a, keys, single);
  assert.equal(viewState(a.windows['cal/jurisdictions']), 'closed');
  a = bringToCentre(a, 'cal/jurisdictions', single);
  const w = a.windows['cal/jurisdictions'];
  assert.deepEqual([viewState(w), w.scale], ['centre', 1]);
  assert.ok(w.x >= single.focusLeft && w.x + w.w <= single.focusRight);
  assert.equal(w.z, Math.max(...Object.values(a.windows).map(other => other.z)));
});

test('raising a window puts it above every other', () => {
  const a = raise(arrange(emptyArrangement(), keys, single), 'calc/main');
  assert.equal(a.windows['calc/main'].z, Math.max(...Object.values(a.windows).map(w => w.z)));
});

test('shake sends every other work-area window to its nearer side band, tidied into columns; the shaken one stays', () => {
  let a = arrange(emptyArrangement(), keys, single);
  a = bringToCentre(bringToCentre(a, 'cal/jurisdictions', single), 'cal/definitions', single);
  a = { ...a, windows: { ...a.windows, 'cal/jurisdictions': { ...a.windows['cal/jurisdictions'], x: single.focusLeft + 10 }, 'cal/definitions': { ...a.windows['cal/definitions'], x: single.focusRight - 930 } } };
  const shaken = shake(a, 'cal/calendars', single);
  assert.deepEqual(states(shaken), { 'cal/calendars': 'centre', 'cal/jurisdictions': 'left side', 'cal/definitions': 'right side', 'calc/main': 'left side' });
  const left = Object.values(shaken.windows).filter(w => w.tier === 'side' && w.side === 'left').sort((p, q) => p.y - q.y);
  assert.ok(left[1].y > left[0].y + defaultSize.h * 0.42);
});

test('re-tidying for new zones keeps each window\'s state and moves it into the new zones', () => {
  const a = retidy(arrange(emptyArrangement(), keys, single), triple);
  assert.deepEqual(states(a), { 'cal/calendars': 'centre', 'cal/jurisdictions': 'left side', 'cal/definitions': 'right side', 'calc/main': 'left side' });
  const centre = a.windows['cal/calendars'];
  assert.ok(centre.x >= triple.focusLeft && centre.x + centre.w <= triple.focusRight);
  for (const w of Object.values(a.windows).filter(w => w.tier === 'side')) {
    const right = w.x + w.w * w.scale;
    assert.ok(w.side === 'left' ? right <= triple.focusLeft && w.x >= triple.iconLeft : w.x >= triple.focusRight && right <= triple.width - triple.iconRight);
  }
});

test('re-tidying onto two monitors moves windows from the missing side to the other side', () => {
  const two = zonesFor(3840, 1080, [{ left: 0, right: 1920, primary: false, label: 'A' }, { left: 1920, right: 3840, primary: false, label: 'B' }]);
  const a = retidy(arrange(emptyArrangement(), keys, single), two);
  assert.ok(Object.values(a.windows).filter(w => w.tier !== 'focus').every(w => w.side === 'right'));
});
