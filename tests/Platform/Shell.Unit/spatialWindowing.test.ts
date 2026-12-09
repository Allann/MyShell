import test from 'node:test';
import assert from 'node:assert/strict';
import { arrange, emptyArrangement, maximisedRect, resizeRect, retidy, titleDoubleClick, toggleMaximise, unmaximiseForDrag, viewState } from '../../../src/Platform/Shell/src/spatial/arrangement.ts';
import { zonesFor } from '../../../src/Platform/Shell/src/spatial/zones.ts';

const zones = zonesFor(3440, 1300, [{ left: 0, right: 3440, primary: false, label: 'M1' }]); // work area 860–2580, 44–1196
const start = { x: 1000, y: 200, w: 920, h: 640 };

test('dragging an edge or corner resizes from that side only', () => {
  assert.deepEqual(resizeRect(start, 'se', 100, 50, zones), { x: 1000, y: 200, w: 1020, h: 690 });
  assert.deepEqual(resizeRect(start, 'w', -100, 0, zones), { x: 900, y: 200, w: 1020, h: 640 });
  assert.deepEqual(resizeRect(start, 'n', 0, 40, zones), { x: 1000, y: 240, w: 920, h: 600 });
  assert.deepEqual(resizeRect(start, 'ne', 30, -20, zones), { x: 1000, y: 180, w: 950, h: 660 });
});

test('a window cannot be made smaller than 360×240; the opposite edge stays put', () => {
  assert.deepEqual(resizeRect(start, 'se', -2000, -2000, zones), { x: 1000, y: 200, w: 360, h: 240 });
  assert.deepEqual(resizeRect(start, 'nw', 2000, 2000, zones), { x: 1560, y: 600, w: 360, h: 240 });
});

test('edges stop at the work area: between its sides, below the menu bar and above the dock', () => {
  assert.deepEqual(resizeRect(start, 'e', 5000, 0, zones), { x: 1000, y: 200, w: 1580, h: 640 });
  assert.deepEqual(resizeRect(start, 'w', -5000, 0, zones), { x: 860, y: 200, w: 1060, h: 640 });
  assert.deepEqual(resizeRect(start, 'n', 0, -5000, zones), { x: 1000, y: 44, w: 920, h: 796 });
  assert.deepEqual(resizeRect(start, 's', 0, 5000, zones), { x: 1000, y: 200, w: 920, h: 996 });
});

test('maximise fills the work area; doing it again restores the previous bounds', () => {
  const a = arrange(emptyArrangement(), ['a/main'], zones);
  const before = a.windows['a/main'];
  const maximised = toggleMaximise(a, 'a/main', zones);
  const w = maximised.windows['a/main'];
  assert.deepEqual({ x: w.x, y: w.y, w: w.w, h: w.h }, maximisedRect(zones));
  assert.deepEqual(maximisedRect(zones), { x: 860, y: 44, w: 1720, h: 1152 });
  const restored = toggleMaximise(maximised, 'a/main', zones).windows['a/main'];
  assert.deepEqual([restored.x, restored.y, restored.w, restored.h, restored.maximised], [before.x, before.y, before.w, before.h, null]);
});

test('double-clicking a title: a side window comes to the centre; a work-area window maximises or restores', () => {
  const a = arrange(emptyArrangement(), ['a/main', 'b/main'], zones);
  assert.equal(viewState(a.windows['b/main']), 'left side');
  const centred = titleDoubleClick(a, 'b/main', zones);
  assert.equal(viewState(centred.windows['b/main']), 'centre');
  assert.equal(centred.windows['b/main'].maximised, null);
  const maximised = titleDoubleClick(centred, 'b/main', zones);
  assert.notEqual(maximised.windows['b/main'].maximised, null);
  assert.equal(titleDoubleClick(maximised, 'b/main', zones).windows['b/main'].maximised, null);
});

test('dragging a maximised window restores its previous size under the pointer, keeping the grab point along the title', () => {
  const a = toggleMaximise(arrange(emptyArrangement(), ['a/main'], zones), 'a/main', zones);
  const maximised = a.windows['a/main'];
  // Grabbed a quarter of the way along a 1720-wide title bar, 12 px down.
  const pointer = { x: 860 + 430, y: 44 + 12 };
  const w = unmaximiseForDrag(maximised, pointer);
  assert.deepEqual([w.w, w.h, w.maximised], [920, 640, null]);
  assert.equal(w.x, pointer.x - 920 / 4);
  assert.equal(w.y, pointer.y - 12);
});

test('a maximised window stays maximised and fills a changed work area', () => {
  const a = toggleMaximise(arrange(emptyArrangement(), ['a/main'], zones), 'a/main', zones);
  const triple = zonesFor(5760, 1080, [0, 1, 2].map(i => ({ left: i * 1920, right: (i + 1) * 1920, primary: false, label: `M${i}` })));
  const w = retidy(a, triple).windows['a/main'];
  assert.deepEqual({ x: w.x, y: w.y, w: w.w, h: w.h }, maximisedRect(triple));
  assert.notEqual(w.maximised, null);
});
