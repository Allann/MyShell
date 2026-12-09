import test from 'node:test';
import assert from 'node:assert/strict';
import { ShakeDetector, nearerSide, settle, sideScaleAt, stackSide, thumbnailScale, tierAt, zonesFor } from '../../../src/Platform/Shell/src/spatial/zones.ts';
import type { Segment } from '../../../src/Platform/Shell/src/spatial/screens.ts';

const monitors = (count: number, width = 1920, primary = -1): Segment[] =>
  Array.from({ length: count }, (_, i) => ({ left: i * width, right: (i + 1) * width, primary: i === primary, label: `M${i + 1}` }));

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

test('an even count uses the primary monitor, or left of centre when the primary is unknown', () => {
  assert.deepEqual([zonesFor(3840, 1080, monitors(2, 1920, 1)).focusLeft, zonesFor(3840, 1080, monitors(2, 1920, 1)).iconRight], [1920, 0]);
  const estimated = zonesFor(3840, 1080, monitors(2));
  assert.deepEqual([estimated.focusLeft, estimated.focusRight, estimated.iconLeft, estimated.iconRight], [0, 1920, 0, 96]);
  assert.deepEqual(zonesFor(7680, 1080, monitors(4)).focusLeft, 1920);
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
