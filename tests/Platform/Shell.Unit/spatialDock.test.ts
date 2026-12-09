import test from 'node:test';
import assert from 'node:assert/strict';
import { arrange, bringToCentre, close, dockActivate, dockGroups, emptyArrangement, minimise, pickView, raise, retidy, shake, viewState } from '../../../src/Platform/Shell/src/spatial/arrangement.ts';
import { zonesFor } from '../../../src/Platform/Shell/src/spatial/zones.ts';

const zones = zonesFor(3440, 1300, [{ left: 0, right: 3440, primary: false, label: 'M1' }]);
const views = [
  { key: 'cal/calendars', widget: 'cal', widgetTitle: 'Calendars' },
  { key: 'cal/jurisdictions', widget: 'cal', widgetTitle: 'Calendars' },
  { key: 'calc/main', widget: 'calc', widgetTitle: 'Calculator' },
];
const keys = views.map(view => view.key);
const calendarKeys = ['cal/calendars', 'cal/jurisdictions'];

test('minimise hides a window but keeps its place and size for restoring', () => {
  const a = arrange(emptyArrangement(), keys, zones);
  const before = a.windows['cal/jurisdictions'];
  const m = minimise(a, 'cal/jurisdictions').windows['cal/jurisdictions'];
  assert.equal(viewState(m), 'minimised');
  assert.deepEqual([m.x, m.y, m.w, m.h, m.tier, m.scale], [before.x, before.y, before.w, before.h, before.tier, before.scale]);
});

test('the dock has one entry per widget, with its view count and a running dot while any of its views is open', () => {
  let a = arrange(emptyArrangement(), keys, zones);
  a = close(a, 'calc/main');
  assert.deepEqual(dockGroups(views, a), [
    { widget: 'cal', title: 'Calendars', keys: calendarKeys, running: true },
    { widget: 'calc', title: 'Calculator', keys: ['calc/main'], running: false },
  ]);
  a = minimise(minimise(a, 'cal/calendars'), 'cal/jurisdictions');
  assert.equal(dockGroups(views, a)[0].running, true);
});

test('a dock click focuses the widget\'s most recently used visible window', () => {
  let a = arrange(emptyArrangement(), keys, zones);
  a = raise(raise(a, 'cal/jurisdictions'), 'calc/main');
  const { arrangement, key } = dockActivate(a, calendarKeys, zones);
  assert.equal(key, 'cal/jurisdictions');
  assert.equal(arrangement.windows['cal/jurisdictions'].z, Math.max(...Object.values(arrangement.windows).map(w => w.z)));
  assert.equal(viewState(arrangement.windows['cal/jurisdictions']), 'left side');
});

test('when all of a widget\'s windows are minimised, a dock click restores the most recently minimised one in place', () => {
  let a = arrange(emptyArrangement(), keys, zones);
  a = minimise(minimise(a, 'cal/jurisdictions'), 'cal/calendars');
  const { arrangement, key } = dockActivate(a, calendarKeys, zones);
  assert.equal(key, 'cal/calendars');
  assert.equal(viewState(arrangement.windows['cal/calendars']), 'centre');
  assert.equal(viewState(arrangement.windows['cal/jurisdictions']), 'minimised');
});

test('when none of a widget\'s views is open, a dock click opens its first view in the centre', () => {
  let a = arrange(emptyArrangement(), keys, zones);
  a = close(close(a, 'cal/calendars'), 'cal/jurisdictions');
  const { arrangement, key } = dockActivate(a, calendarKeys, zones);
  assert.equal(key, 'cal/calendars');
  assert.equal(viewState(arrangement.windows['cal/calendars']), 'centre');
});

test('picking a view from the dock list restores a minimised one in place, and brings any other to the centre', () => {
  let a = arrange(emptyArrangement(), keys, zones);
  a = minimise(a, 'cal/jurisdictions');
  assert.equal(viewState(pickView(a, 'cal/jurisdictions', zones).windows['cal/jurisdictions']), 'left side');
  assert.equal(viewState(pickView(a, 'calc/main', zones).windows['calc/main']), 'centre');
});

test('shake and re-tidying leave minimised windows alone', () => {
  let a = arrange(emptyArrangement(), keys, zones);
  a = minimise(bringToCentre(a, 'calc/main', zones), 'calc/main');
  const before = a.windows['calc/main'];
  assert.deepEqual(shake(a, 'cal/calendars', zones).windows['calc/main'], before);
  const triple = zonesFor(5760, 1080, [0, 1, 2].map(i => ({ left: i * 1920, right: (i + 1) * 1920, primary: false, label: `M${i}` })));
  assert.deepEqual(retidy(a, triple).windows['calc/main'], before);
});
