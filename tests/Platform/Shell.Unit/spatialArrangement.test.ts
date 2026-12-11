import test from 'node:test';
import assert from 'node:assert/strict';
import {
  arrange, bringToCentre, close, defaultSize, dockActivate, emptyArrangement, minimise, pickView, raise, refit, shake, viewState, type Arrangement, type WindowState,
} from '../../../src/Platform/Shell/src/spatial/arrangement.ts';
import { sideScaleAt, zonesFor, type Zones } from '../../../src/Platform/Shell/src/spatial/zones.ts';
import type { Segment } from '../../../src/Platform/Shell/src/spatial/screens.ts';
import { bandMiddle, dragWindow, opened } from './spatialFixtures.ts';

const single = zonesFor(3440, 1300, [{ left: 0, right: 3440, label: 'M1' }]);
const keys = ['cal/calendars', 'cal/jurisdictions', 'cal/definitions', 'calc/main'];
const states = (a: Arrangement) => Object.fromEntries(Object.entries(a.windows).map(([key, w]) => [key, viewState(w)]));

test('AC-9 views without a saved place start closed, including the first time; the dock opens one in the centre at the default size', () => {
  const a = arrange(emptyArrangement(), keys, single);
  assert.deepEqual(new Set(Object.values(states(a))), new Set(['closed']));
  const { arrangement } = dockActivate(a, ['cal/calendars', 'cal/jurisdictions', 'cal/definitions'], single);
  const first = arrangement.windows['cal/calendars'];
  assert.deepEqual([viewState(first), first.w, first.h, first.scale], ['centre', defaultSize.w, defaultSize.h, 1]);
  assert.equal(first.x, (single.focusLeft + single.focusRight - defaultSize.w) / 2);
});

test('AC-9 views of a newly installed widget arrive closed; existing windows stay where they are', () => {
  const before = opened(keys, single);
  const after = arrange(before, [...keys, 'org/tree'], single);
  assert.equal(viewState(after.windows['org/tree']), 'closed');
  for (const key of keys) assert.deepEqual(after.windows[key], before.windows[key]);
});

test('AC-10 a widget that disappears keeps its windows\' places, and they return unchanged when it appears again', () => {
  let a = opened(keys, single);
  // A quarter-scale window at the far left of the left band, and a minimised one.
  a = dragWindow(a, 'calc/main', single.iconLeft + 20, 300, single);
  a = minimise(a, 'cal/definitions');
  const before = structuredClone(a.windows);
  assert.ok(before['calc/main'].scale < 0.3);
  const gone = arrange(a, ['cal/calendars', 'cal/jurisdictions'], single);
  const back = arrange(gone, keys, single);
  assert.deepEqual(back.windows['calc/main'], before['calc/main']);
  assert.deepEqual(back.windows['cal/definitions'], before['cal/definitions']);
});

test('AC-11 a closed view stays closed; reopened from the dock it returns to its saved place, size and scale', () => {
  let a = opened(keys, single);
  a = dragWindow(a, 'calc/main', single.iconLeft + 20, 300, single);
  const saved = a.windows['calc/main'];
  a = arrange(close(a, 'calc/main'), keys, single);
  assert.equal(viewState(a.windows['calc/main']), 'closed');
  const place = (w: WindowState) => [viewState(w), w.x, w.y, w.w, w.h, w.scale];
  assert.deepEqual(place(dockActivate(a, ['calc/main'], single).arrangement.windows['calc/main']), place(saved));
  assert.deepEqual(place(pickView(a, 'calc/main', single).windows['calc/main']), place(saved));
  const reopened = pickView(a, 'calc/main', single);
  assert.equal(reopened.windows['calc/main'].z, Math.max(...Object.values(reopened.windows).map(w => w.z)));
});

test('raising a window puts it above every other', () => {
  const a = raise(opened(keys, single), 'calc/main');
  assert.equal(a.windows['calc/main'].z, Math.max(...Object.values(a.windows).map(w => w.z)));
});

test('shake sends every other work-area window to its nearer side band, tidied into columns; the shaken one stays', () => {
  let a = opened(keys, single);
  a = bringToCentre(bringToCentre(a, 'cal/jurisdictions', single), 'cal/definitions', single);
  a = { ...a, windows: { ...a.windows, 'cal/jurisdictions': { ...a.windows['cal/jurisdictions'], x: single.focusLeft + 10 }, 'cal/definitions': { ...a.windows['cal/definitions'], x: single.focusRight - 930 } } };
  const shaken = shake(a, 'cal/calendars', single);
  assert.deepEqual(states(shaken), { 'cal/calendars': 'centre', 'cal/jurisdictions': 'left side', 'cal/definitions': 'right side', 'calc/main': 'left side' });
  const left = Object.values(shaken.windows).filter(w => w.tier === 'side' && w.side === 'left').sort((p, q) => p.y - q.y);
  assert.ok(left[1].y > left[0].y + defaultSize.h * 0.42);
});

// Three 1920-wide monitors A, B, C; the window then narrows to cover only B and C, mostly B.
const segment = (label: string, left: number, overlap = 1): Segment => ({ left, right: left + 1920, top: 0, bottom: 1080, overlap, label });
const abc = zonesFor(5760, 1080, [segment('A', 0), segment('B', 1920), segment('C', 3840)]);
const bc = zonesFor(3840, 1080, [segment('B', 0, 2), segment('C', 1920)]);
const ab = zonesFor(3840, 1080, [segment('A', 0), segment('B', 1920, 2)]);

/** A window open in the centre of abc, then dragged to page x (or left there). */
function placed(zones: Zones, moves: Record<string, number>): Arrangement {
  let a = opened(Object.keys(moves), zones);
  for (const [key, x] of Object.entries(moves)) {
    a = bringToCentre(a, key, zones);
    if (x >= 0) a = dragWindow(a, key, x, 300, zones);
  }
  return a;
}

test('AC-12 unchanged zones change nothing', () => {
  const a = placed(abc, { w: -1, l: bandMiddle('left', abc), r: bandMiddle('right', abc) });
  assert.deepEqual(refit(a, abc, abc), a);
});

test('AC-12 work-area windows follow the work area, keeping their size and place within it', () => {
  const a = placed(abc, { w: 2100 });
  const before = a.windows.w;
  const after = refit(a, abc, bc).windows.w;
  assert.deepEqual([viewState(after), after.w, after.h, after.x - bc.focusLeft, after.y], ['centre', before.w, before.h, before.x - abc.focusLeft, before.y]);
});

test('AC-12 side windows on a monitor still in the workspace keep their place on that monitor', () => {
  const a = placed(abc, { r: 3840 + 600 });
  const before = a.windows.r;
  const after = refit(a, abc, bc).windows.r;
  assert.deepEqual([viewState(after), after.x - 1920, after.y, after.scale], ['right side', before.x - 3840, before.y, before.scale]);
});

test('AC-12 a side window whose monitor left the workspace moves to the nearest band, where the curve gives its scale', () => {
  const a = placed(abc, { l: 900 });
  const before = a.windows.l;
  const after = refit(a, abc, bc).windows.l;
  assert.deepEqual([viewState(after), after.scale, after.w], ['right side', before.scale, before.w]);
  assert.ok(Math.abs(sideScaleAt(after.x, 'right', bc, after.w) - after.scale) < 0.01);
});

test('AC-12 a side window on the monitor that became the work area moves to the nearest remaining band', () => {
  // ab has its work area on B; abc's right band (C) is gone and B is now the work area.
  const a = placed(bc, { r: 1920 + 600 });
  const moved = refit(a, bc, ab).windows.r;
  assert.equal(viewState(moved), 'left side');
  assert.ok(Math.abs(sideScaleAt(moved.x, 'left', ab, moved.w) - moved.scale) < 0.01);
});

test('AC-12 windows moved into a band are nudged only vertically so they do not overlap', () => {
  const a = placed(abc, { p: 900, q: 900 });
  assert.equal(a.windows.p.y, a.windows.q.y);
  const after = refit(a, abc, bc).windows;
  const [upper, lower] = [after.p, after.q].sort((m, n) => m.y - n.y);
  assert.equal(upper.x, lower.x);
  assert.ok(lower.y >= upper.y + upper.h * upper.scale);
});

test('AC-12 an edge icon keeps its side when that strip remains, and moves to the remaining strip otherwise', () => {
  const a = placed(abc, { i: 30, j: 5760 - 30 });
  assert.deepEqual([viewState(a.windows.i), viewState(a.windows.j)], ['left edge icon', 'right edge icon']);
  const after = refit(a, abc, bc).windows;
  assert.deepEqual([viewState(after.i), viewState(after.j)], ['right edge icon', 'right edge icon']);
});

test('AC-12 minimised and closed windows keep their state while their saved places are refitted', () => {
  let a = placed(abc, { m: 900, c: 900 });
  a = close(minimise(a, 'm'), 'c');
  const after = refit(a, abc, bc).windows;
  assert.deepEqual([viewState(after.m), viewState(after.c)], ['minimised', 'closed']);
  assert.equal(after.m.side, 'right');
});

test('AC-12 regression: a window moved into a band returns to the followed work-area place, not the old one', () => {
  let a = placed(abc, { l: -1 });
  a = dragWindow(a, 'l', 900, 300, abc);
  const before = a.windows.l.restore;
  const after = refit(a, abc, bc).windows.l.restore;
  assert.deepEqual([after.x - bc.focusLeft, after.y], [before.x - abc.focusLeft, before.y]);
});
