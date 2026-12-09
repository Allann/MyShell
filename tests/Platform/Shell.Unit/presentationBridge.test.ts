import test from 'node:test';
import assert from 'node:assert/strict';
import { PresentationBridge, type BridgeEvent } from '../../../src/Platform/Shell/src/presentationBridge.ts';

function environment() {
  const listeners = new Set<(event: BridgeEvent) => void>();
  const messages: { value: unknown; origin: string }[] = [];
  const host = { subscribe(listener: (event: BridgeEvent) => void) { listeners.add(listener); return () => { listeners.delete(listener); }; } };
  const target = { postMessage(value: unknown, origin: string) { messages.push({ value, origin }); } };
  const bridge = new PresentationBridge(host, 15);
  bridge.bind({ target, origin: 'https://widget.dev.localhost:7443', commands: ['clear'] });
  return { bridge, target, listeners, messages, emit(event: BridgeEvent) { for (const listener of listeners) listener(event); } };
}

test('declared action is sent once to the exact frame origin and acknowledged', async () => {
  const e = environment();
  const outcome = e.bridge.execute('clear');
  assert.equal(e.messages.length, 1);
  assert.equal(e.messages[0].origin, 'https://widget.dev.localhost:7443');
  const request = e.messages[0].value as { type: string; protocolVersion: number; commandId: string; requestId: string };
  assert.equal(request.type, 'command');
  assert.equal(request.protocolVersion, 1);
  assert.equal(request.commandId, 'clear');
  assert.ok(request.requestId.length > 0);
  e.emit({ origin: e.messages[0].origin, source: e.target, data: { ...request, type: 'command-ack', status: 'completed' } });
  assert.deepEqual(await outcome, { status: 'completed' });
  e.bridge.dispose();
});

test('no open view and undeclared actions fail before dispatch', async () => {
  const e = environment();
  assert.deepEqual(await e.bridge.execute('delete'), { status: 'rejected', code: 'undeclared_command' });
  e.bridge.bind(null);
  assert.deepEqual(await e.bridge.execute('clear'), { status: 'rejected', code: 'view_unavailable' });
  assert.equal(e.messages.length, 0);
  e.bridge.dispose();
});

test('wrong source, origin, version or request cannot acknowledge an action', async () => {
  const e = environment();
  const outcome = e.bridge.execute('clear');
  const request = e.messages[0].value as object;
  const data = { ...request, type: 'command-ack', status: 'completed' };
  e.emit({ origin: 'https://evil.example', source: e.target, data });
  e.emit({ origin: e.messages[0].origin, source: {}, data });
  e.emit({ origin: e.messages[0].origin, source: e.target, data: { ...data, protocolVersion: 99 } });
  e.emit({ origin: e.messages[0].origin, source: e.target, data: { ...data, requestId: 'another-request' } });
  assert.deepEqual(await outcome, { status: 'unknown', code: 'acknowledgement_timeout' });
  assert.equal(e.messages.length, 1);
  e.bridge.dispose();
});

test('an unrelated command identity or a page-initiated request cannot complete an action', async () => {
  const e = environment();
  const outcome = e.bridge.execute('clear');
  const request = e.messages[0].value as { requestId: string };
  const origin = e.messages[0].origin;
  e.emit({ origin, source: e.target, data: { ...request, type: 'command-ack', status: 'completed', commandId: 'delete' } });
  e.emit({ origin, source: e.target, data: { ...request, type: 'command', commandId: 'clear' } });
  assert.deepEqual(await outcome, { status: 'unknown', code: 'acknowledgement_timeout' });
  assert.equal(e.messages.length, 1);
  e.bridge.dispose();
});

test('the message to the presentation carries only the protocol fields, never a runtime credential', () => {
  const e = environment();
  void e.bridge.execute('clear');
  assert.deepEqual(Object.keys(e.messages[0].value as object).sort(), ['commandId', 'protocolVersion', 'requestId', 'type']);
  e.bridge.dispose();
});

test('a delayed acknowledgement cannot complete a different pending action', async () => {
  const e = environment();
  const first = e.bridge.execute('clear');
  const late = { ...(e.messages[0].value as object), type: 'command-ack', status: 'completed' };
  assert.deepEqual(await first, { status: 'unknown', code: 'acknowledgement_timeout' });
  const second = e.bridge.execute('clear');
  const origin = e.messages[1].origin;
  e.emit({ origin, source: e.target, data: late });
  const own = { ...(e.messages[1].value as object), type: 'command-ack', status: 'rejected' };
  e.emit({ origin, source: e.target, data: own });
  assert.deepEqual(await second, { status: 'rejected', code: 'command_rejected' });
  assert.equal(e.messages.length, 2);
  e.bridge.dispose();
});

test('closing the presentation resolves dispatched work as unknown and unsubscribes', async () => {
  const e = environment();
  const outcome = e.bridge.execute('clear');
  e.bridge.dispose();
  assert.deepEqual(await outcome, { status: 'unknown', code: 'view_closed' });
  assert.equal(e.listeners.size, 0);
});
