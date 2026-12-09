import test from 'node:test';
import assert from 'node:assert/strict';
import { enablement, navigation, openView, visibleCommands, visibleWidgets } from '../../../src/Platform/Shell/src/workspace.ts';
import type { WidgetManifest, Widget } from '../../../src/Platform/Shell/src/contracts.ts';

const manifest: WidgetManifest = {
  contractVersion: 1, id: 'calculator', title: 'Calculator', version: '1.0.0',
  views: [
    { id: 'main', title: 'Calculator', path: '/', commands: [{ id: 'clear', title: 'Clear calculator' }] },
    { id: 'tape', title: 'Tape', path: '/tape?x=1', commands: [] },
  ],
  capabilities: [],
};

function widget(overrides: Partial<Widget> = {}): Widget {
  return { id: 'calculator', title: 'Calculator', version: '1.0.0', origin: 'https://calculator.widgets.localhost:7443',
    state: 'ready', container: 'c', image: 'i', releasePath: 'p', manifest, error: null, ...overrides };
}

test('removing, removed and failed widgets are hidden; every other state stays visible', () => {
  const states = ['installing', 'ready', 'unavailable', 'removing', 'removed', 'failed'];
  const widgets = states.map(state => widget({ id: state, state }));
  assert.deepEqual(visibleWidgets({ widgets, logs: [], revision: 1 }).map(w => w.state), ['installing', 'ready', 'unavailable']);
});

test('navigation lists each declared view, enabled only when the widget is ready', () => {
  const entries = navigation([widget(), widget({ id: 'other', state: 'unavailable' })]);
  assert.deepEqual(entries.map(e => [e.key, e.view.title, e.enabled, e.stateLabel]), [
    ['calculator/main', 'Calculator', true, null],
    ['calculator/tape', 'Tape', true, null],
    ['other/main', 'Calculator', false, 'unavailable'],
    ['other/tape', 'Tape', false, 'unavailable'],
  ]);
  assert.deepEqual(entries[1].selection, { widget: 'calculator', view: 'tape' });
});

test('a widget without a manifest yet gets one disabled placeholder entry named after it', () => {
  const [entry, ...rest] = navigation([widget({ id: 'new', title: 'New widget', state: 'installing', manifest: null })]);
  assert.equal(rest.length, 0);
  assert.deepEqual([entry.key, entry.view, entry.enabled, entry.stateLabel],
    ['new/pending', { id: 'pending', title: 'New widget', path: '/', commands: [] }, false, 'installing']);
});

test('views are enabled exactly when their widget is ready', () => {
  for (const widgetState of ['installing', 'unavailable', 'ready'])
    for (const frameLoaded of [false, true])
      for (const busy of [false, true])
        assert.equal(enablement('view', { widgetState, frameLoaded, busy }), widgetState === 'ready');
});

test('commands need a ready widget, a loaded frame and no command in flight', () => {
  for (const widgetState of ['installing', 'unavailable', 'ready'])
    for (const frameLoaded of [false, true])
      for (const busy of [false, true])
        assert.equal(enablement('command', { widgetState, frameLoaded, busy }), widgetState === 'ready' && frameLoaded && !busy,
          JSON.stringify({ widgetState, frameLoaded, busy }));
});

test('the open view resolves its frame source against the widget origin', () => {
  const open = openView([widget()], { widget: 'calculator', view: 'tape' });
  assert.equal(open?.view.id, 'tape');
  assert.deepEqual(open?.frame, {
    source: 'https://calculator.widgets.localhost:7443/tape?x=1',
    key: 'calculator/tape/https://calculator.widgets.localhost:7443/tape?x=1',
  });
});

test('an open view of a widget that is not ready, or has no origin, has no frame', () => {
  assert.equal(openView([widget({ state: 'unavailable' })], { widget: 'calculator', view: 'main' })?.frame, null);
  assert.equal(openView([widget({ origin: null })], { widget: 'calculator', view: 'main' })?.frame, null);
});

test('no view is open without a selection, or when the selection no longer exists', () => {
  assert.equal(openView([widget()], null), null);
  assert.equal(openView([widget()], { widget: 'gone', view: 'main' }), null);
  assert.equal(openView([widget()], { widget: 'calculator', view: 'gone' }), null);
  assert.equal(openView([widget({ manifest: null })], { widget: 'calculator', view: 'pending' }), null);
});

test('developer-only commands are offered only while developer tools are open', () => {
  const view = { id: 'calendars', title: 'Calendars', path: '/views/calendars', commands: [
    { id: 'refresh', title: 'Refresh' },
    { id: 'load-samples', title: 'Load samples', developerOnly: true },
    { id: 'new', title: 'New', developerOnly: false },
  ] };
  assert.deepEqual(visibleCommands(view, false).map(c => c.id), ['refresh', 'new']);
  assert.deepEqual(visibleCommands(view, true).map(c => c.id), ['refresh', 'load-samples', 'new']);
});