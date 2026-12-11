import test from 'node:test';
import assert from 'node:assert/strict';
import { ShakeDetector, nearerSide, settle, sideScaleAt, stackSide, thumbnailScale, tierAt, zonesFor } from '../../../src/Platform/Shell/src/spatial/zones.ts';
import type { Segment } from '../../../src/Platform/Shell/src/spatial/screens.ts';

const monitors = (count: number, width = 1920, overlaps: number[] = []): Segment[] =>
  Array.from({ length: count }, (_, i) => ({ left: i * width, right: (i + 1) * width, overlap: overlaps[i] ?? 1, label: `M${i + 1}` }));

test('one display: the work area is the centre half, with icon strips at both edges', () => {
  const zones = zonesFor(3440, 1440, monitors(1, 3440));
  assert.deepEqual([zones.focusLeft, zones.focusRight], [860, 2580]);
  assert.ok(zones.iconLeft > 0 && zones.iconRight > 0);
  assert.deepEqual(zones.bezels, []);
});

test('three monitors: the middle one is the work area; outer monitors are side bands with icon strips at the outer edges', () => {
  const zones = zonesFor(5760, 1080, monitors(3));
  assert.deepEqual([zones.focusLeft, zones.focusRight, zones.iconLeft, zones.iconRight], [1920, 3840, 96, 96]);
  assert.deepEqual(zones.bezels, [1920, 3840]);
});

test('AC-5 an even count uses the monitor the window is mostly on', () => {
  const right = zonesFor(3840, 1080, monitors(2, 1920, [5, 9]));
  assert.deepEqual([right.focusLeft, right.focusRight, right.iconLeft, right.iconRight], [1920, 3840, 96, 0]);
  const left = zonesFor(3840, 1080, monitors(2, 1920, [9, 5]));
  assert.deepEqual([left.focusLeft, left.iconRight], [0, 96]);
  assert.equal(zonesFor(7680, 1080, monitors(4, 1920, [1, 1, 1, 9])).focusLeft, 5760);
});

test('AC-5 an exact tie goes to the monitor nearest left of centre; an odd count always uses the middle one', () => {
  const tie = zonesFor(3840, 1080, monitors(2));
  assert.deepEqual([tie.focusLeft, tie.focusRight, tie.iconLeft, tie.iconRight], [0, 1920, 0, 96]);
  assert.equal(zonesFor(7680, 1080, monitors(4)).focusLeft, 1920);
  assert.equal(zonesFor(7680, 1080, monitors(4, 1920, [1, 1, 3, 3])).focusLeft, 3840);
  assert.equal(zonesFor(5760, 1080, monitors(3, 1920, [9, 1, 1])).focusLeft, 1920);
});

test('the work area sits between the menu bar and the dock', () => {
  const zones = zonesFor(3440, 1440, monitors(1, 3440));
  assert.ok(zones.top > 0 && zones.bottom < 1440 && zones.bottom > zones.top);
});

test('the pointer decides the zone: icon strip, side band or work area', () => {
  const zones = zonesFor(5760, 1080, monitors(3));
  assert.deepEqual(tierAt(50, zones), { tier: 'icon', side: 'left' });
  assert.deepEqual(tierAt(1000, zones), { tier: 'side', side: 'left' });
  assert.deepEqual(tierAt(2800, zones), { tier: 'focus', side: 'left' });
  assert.deepEqual(tierAt(4500, zones), { tier: 'side', side: 'right' });
  assert.deepEqual(tierAt(5700, zones), { tier: 'icon', side: 'right' });
});

test('side scale shrinks logarithmically from 1 at the work area to the 96 px thumbnail at the icon strip', () => {
  const zones = zonesFor(3440, 1300, monitors(1, 3440));
  const band = zones.focusLeft - zones.iconLeft;
  const widthAt = (fraction: number) => Math.round(920 * sideScaleAt(zones.focusLeft - fraction * band, 'left', zones, 920));
  assert.deepEqual([0, 0.25, 0.5, 0.75, 1].map(widthAt), [920, 523, 297, 169, 96]);
  // The right band mirrors the left.
  assert.equal(Math.round(920 * sideScaleAt(zones.focusRight + 0.5 * band, 'right', zones, 920)), 297);
});

test('a larger window still reaches the same thumbnail width; the thumbnail scale is limited to 0.05–1', () => {
  assert.equal(Math.round(1600 * thumbnailScale(1600)), 96);
  assert.equal(thumbnailScale(60), 1);
  assert.equal(thumbnailScale(5000), 0.05);
});

test('a drop is nudged back inside its zone so it never crosses the work-area edge or a bezel', () => {
  const zones = zonesFor(5760, 1080, monitors(3));
  const size = { w: 900, h: 600 };
  const focus = settle({ x: 3500, y: 100, tier: 'focus', side: 'left', scale: 1 }, size, zones);
  assert.ok(focus.x + 900 <= 3840 && focus.x >= 1920);
  const side = settle({ x: 1700, y: 100, tier: 'side', side: 'left', scale: 0.5 }, size, zones);
  assert.ok(side.x + 450 <= 1920 && side.x >= 96);
  const right = settle({ x: 3800, y: 100, tier: 'side', side: 'right', scale: 0.5 }, size, zones);
  assert.ok(right.x >= 3840);
});

test('sending a window away from the work area skips a side that has no monitor', () => {
  const two = zonesFor(3840, 1080, monitors(2));
  assert.equal(nearerSide(100, two), 'right');
  const three = zonesFor(5760, 1080, monitors(3));
  assert.equal(nearerSide(2000, three), 'left');
  assert.equal(nearerSide(3700, three), 'right');
});

test('stacked side windows form columns beside the work area at scale 0.42, growing outwards', () => {
  const zones = zonesFor(3440, 900, monitors(1, 3440));
  const stacked = stackSide([1, 2, 3].map(i => ({ key: `w${i}`, w: 920, h: 640 })), 'left', zones);
  assert.equal(stacked.w1.scale, 0.42);
  assert.ok(stacked.w1.x + 920 * 0.42 <= zones.focusLeft);
  assert.ok(stacked.w2.y > stacked.w1.y);
  // The third no longer fits under the first two, so it starts a new column further out.
  assert.ok(stacked.w3.x < stacked.w1.x);
  assert.equal(stacked.w3.y, stacked.w1.y);
});

test('a shake is three rapid direction reversals within 700 ms; it fires once per drag', () => {
  const shake = new ShakeDetector();
  // Out, back (1), out (2), back (3): the third reversal arrives with the fifth sample; a sixth does not fire again.
  const xs = [0, 60, 0, 60, 0, 60];
  const fired = xs.map((x, i) => shake.add(x, i * 100));
  assert.deepEqual(fired, [false, false, false, false, true, false]);
  const slow = new ShakeDetector();
  assert.deepEqual(xs.map((x, i) => slow.add(x, i * 400)), [false, false, false, false, false, false]);
  const small = new ShakeDetector();
  assert.deepEqual([0, 20, 0, 20, 0].map((x, i) => small.add(x, i * 100)), [false, false, false, false, false]);
});

// A 3440×1440 ultrawide beside a 1920×1080 monitor, tops aligned: the page area is 1440 tall, so the lower 360 px
// beside the ultrawide are off every monitor.
const unequal: Segment[] = [
  { left: 0, right: 3440, top: 0, bottom: 1440, overlap: 3440 * 1440, label: 'Ultrawide' },
  { left: 3440, right: 5360, top: 0, bottom: 1080, overlap: 1920 * 1080, label: 'Side' },
];

test('AC-6 the work area, menu bar and dock lie within the visible part of the work-area monitor', () => {
  const onShort = zonesFor(5360, 1440, [unequal[0], { ...unequal[1], overlap: 1e9 }]);
  assert.deepEqual([onShort.focusLeft, onShort.top, onShort.bottom], [3440, 44, 1080 - 104]);
  const lowered = zonesFor(5360, 1440, [unequal[0], { ...unequal[1], top: 360, bottom: 1440, overlap: 1e9 }]);
  assert.deepEqual([lowered.top, lowered.bottom], [360 + 44, 1440 - 104]);
});

test('AC-6 a side window is kept within the visible part of the monitor it is on', () => {
  const zones = zonesFor(5360, 1440, unequal);
  const size = { w: 920, h: 640 };
  const low = settle({ x: 3600, y: 1300, tier: 'side', side: 'right', scale: 0.5 }, size, zones);
  assert.equal(low.y, 1080 - 320);
  const stacked = stackSide([1, 2, 3, 4].map(i => ({ key: `w${i}`, w: 920, h: 640 })), 'right', zones);
  assert.ok(Object.values(stacked).every(p => p.y + 640 * 0.42 <= 1080));
});

test('AC-6 regression: no side band or icon strip lies outside the workspace monitors', () => {
  // The page area runs 400 px past the right monitor; the work area is that right monitor.
  const zones = zonesFor(3840, 1000, [
    { left: 0, right: 1520, top: 0, bottom: 1000, overlap: 1, label: 'Left' },
    { left: 1520, right: 3440, top: 0, bottom: 1000, overlap: 2, label: 'Right' },
  ]);
  assert.deepEqual([zones.focusLeft, zones.focusRight], [1520, 3440]);
  assert.ok(zones.focusRight >= zones.width - zones.iconRight, 'no right band');
  assert.equal(nearerSide(3000, zones), 'left');
  assert.deepEqual(tierAt(3420, zones).tier, 'focus');
});
