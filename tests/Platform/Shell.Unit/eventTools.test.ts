import test from 'node:test';
import assert from 'node:assert/strict';
import { eventDeclarations, recentEvents } from '../../../src/Platform/Shell/src/eventTools.ts';
import type { Snapshot, Widget, WidgetManifest } from '../../../src/Platform/Shell/src/contracts.ts';

const manifest = (events?: WidgetManifest['events']): WidgetManifest => ({
  contractVersion: events ? 2 : 1, id: 'organisation', title: 'Organisation', version: '1.0.0',
  views: [{ id: 'main', title: 'Main', path: '/', commands: [] }], capabilities: [], ...(events ? { events } : {}),
});

const widget = (m: WidgetManifest | null): Widget => ({
  id: 'organisation', title: 'Organisation', version: '1.0.0', origin: 'https://o.widgets.localhost:7443',
  state: 'ready', container: 'c', image: 'i', releasePath: 'p', manifest: m, error: null,
} as Widget);

test('a widget declaring events shows what it publishes, what it consumes from whom, and the broker state', () => {
  const declared = manifest({ publishes: ['orgUnit.created', 'orgUnit.changed'], consumes: [{ from: 'calendars', types: ['calendar.*'] }], snapshot: '/api/snapshot' });
  assert.deepEqual(eventDeclarations(widget(declared), 'pending'), {
    publishes: 'orgUnit.created, orgUnit.changed',
    consumes: 'calendars: calendar.*',
    broker: 'Pending: provisioning failed and is retried at the next rescan',
  });
  assert.equal(eventDeclarations(widget(declared), 'provisioned')?.broker, 'Provisioned');
});

test('a widget without events, or without a manifest yet, shows no event details', () => {
  assert.equal(eventDeclarations(widget(manifest()), 'provisioned'), null);
  assert.equal(eventDeclarations(widget(null), 'provisioned'), null);
});

test('recent events are listed newest first with time, source, type, sequence and id only', () => {
  const snapshot = { widgets: [], logs: [], revision: 3, broker: 'provisioned', events: [
    { time: '2026-12-09T01:00:00Z', source: 'calendars', type: 'calendar.created', sequence: 1, id: '0193a000-0000-7000-8000-000000000001' },
    { time: '2026-12-09T01:00:05Z', source: 'calendars', type: 'calendar.changed', sequence: 2, id: '0193a000-0000-7000-8000-000000000002' },
  ] } satisfies Snapshot;
  assert.deepEqual(recentEvents(snapshot).map(e => [e.source, e.type, e.sequence, e.id]), [
    ['calendars', 'calendar.changed', 2, '0193a000-0000-7000-8000-000000000002'],
    ['calendars', 'calendar.created', 1, '0193a000-0000-7000-8000-000000000001'],
  ]);
  assert.deepEqual(Object.keys(recentEvents(snapshot)[0]).sort(), ['id', 'key', 'sequence', 'source', 'time', 'type']);
});
