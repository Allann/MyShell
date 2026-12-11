import test from 'node:test';
import { opened } from './spatialFixtures.ts';
import assert from 'node:assert/strict';
import { arrange, beginDrag, dragTo, drop, emptyArrangement, parseArrangement, viewState, type WindowState } from '../../../src/Platform/Shell/src/spatial/arrangement.ts';
import { sideScaleAt, thumbnailScale, zonesFor } from '../../../src/Platform/Shell/src/spatial/zones.ts';

const zones = zonesFor(3440, 1300, [{ left: 0, right: 3440, primary: false, label: 'M1' }]); // work area 860–2580, icon strips 154.8 wide
const centred = (): WindowState => opened(['a/main'], zones).windows['a/main'];

test('dragging into a side band shrinks the window along the curve and keeps the grab point under the pointer', () => {
  const window = centred();
  const grab = { x: 200, y: 12 };
  const pointer = { x: 500, y: 300 };
  const { window: moved, grab: next } = dragTo(window, pointer, grab, zones);
  const scale = sideScaleAt(500, 'left', zones, window.w);
  assert.equal(moved.tier, 'side');
  assert.equal(moved.scale, scale);
  assert.deepEqual(next, { x: 200 * scale, y: 12 * scale });
  assert.deepEqual([moved.x, moved.y], [pointer.x - 200 * scale, pointer.y - 12 * scale]);
});

test('a window keeps the work-area place it came from as its restore point', () => {
  const window = centred();
  const { window: moved } = dragTo(beginDrag(window), { x: 500, y: 300 }, { x: 200, y: 12 }, zones);
  assert.deepEqual(moved.restore, { x: window.x, y: window.y });
});

test('regression: passing through the work area on the way out does not move the restore point', () => {
  const window = centred();
  let moving = beginDrag(window), grab = { x: 10, y: 12 };
  for (const x of [1200, 1000, 870, 500, 50]) ({ window: moving, grab } = dragTo(moving, { x, y: 300 }, grab, zones));
  assert.equal(moving.tier, 'icon');
  assert.deepEqual(moving.restore, { x: window.x, y: window.y });
});

test('dragging into the outer strip makes an edge icon', () => {
  const { window: moved } = dragTo(centred(), { x: 60, y: 300 }, { x: 200, y: 12 }, zones);
  assert.equal(viewState(moved), 'left edge icon');
  assert.equal(moved.scale, thumbnailScale(920));
});

test('regression: a window dragged out of an edge icon starts at the curve\'s small scale, never full size', () => {
  const icon = dragTo(centred(), { x: 60, y: 300 }, { x: 200, y: 12 }, zones).window;
  const { window: out, grab } = dragTo(icon, { x: 170, y: 300 }, { x: 36, y: 36 }, zones);
  assert.equal(out.tier, 'side');
  assert.ok(out.scale < 0.15, `scale ${out.scale}`);
  assert.deepEqual(grab, { x: 920 * out.scale / 2, y: 14 * out.scale });
});

test('the work area is never above the menu bar', () => {
  const { window: moved } = dragTo(centred(), { x: 1500, y: 5 }, { x: 200, y: 12 }, zones);
  assert.equal(moved.y, zones.top);
});

test('dropping nudges the window inside its zone; a work-area drop becomes the new restore point', () => {
  const { window: moved } = dragTo(centred(), { x: 2500, y: 300 }, { x: 200, y: 12 }, zones);
  const dropped = drop(moved, zones);
  assert.ok(dropped.x + dropped.w <= zones.focusRight);
  assert.deepEqual(dropped.restore, { x: dropped.x, y: dropped.y });
});

test('a saved arrangement survives a round trip; anything unreadable starts empty', () => {
  const a = opened(['a/main', 'b/main'], zones);
  assert.deepEqual(parseArrangement(JSON.stringify(a)), a);
  assert.deepEqual(parseArrangement('not json'), emptyArrangement());
  assert.deepEqual(parseArrangement(null), emptyArrangement());
  assert.deepEqual(parseArrangement(JSON.stringify({ windows: { 'a/main': { x: 'nope' } }, counter: 3 })), emptyArrangement());
});
