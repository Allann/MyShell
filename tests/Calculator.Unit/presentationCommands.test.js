import test from 'node:test';
import assert from 'node:assert/strict';
import { PresentationCommandReceiver } from '../../src/Calculator/wwwroot/presentation-commands.js';

const shellOrigin = 'https://shell.dev.localhost:7443';

function environment() {
  const parent = { sent: [], postMessage(message, origin) { this.sent.push({ message, origin }); } };
  const invoked = [];
  const receiver = new PresentationCommandReceiver({ parent, shellOrigin, commands: { clear: () => invoked.push('clear') } });
  const command = (overrides = {}) => ({ type: 'command', protocolVersion: 1, commandId: 'clear', requestId: 'r-1', ...overrides });
  return { parent, invoked, receiver, command };
}

test('a declared command from the shell invokes its action once and is acknowledged', () => {
  const e = environment();
  e.receiver.receive({ origin: shellOrigin, source: e.parent, data: e.command() });
  assert.deepEqual(e.invoked, ['clear']);
  assert.deepEqual(e.parent.sent, [{
    origin: shellOrigin,
    message: { type: 'command-ack', protocolVersion: 1, commandId: 'clear', requestId: 'r-1', status: 'completed' },
  }]);
});

test('an undeclared command is rejected without invoking anything', () => {
  const e = environment();
  e.receiver.receive({ origin: shellOrigin, source: e.parent, data: e.command({ commandId: 'delete' }) });
  assert.deepEqual(e.invoked, []);
  assert.equal(e.parent.sent[0].message.status, 'rejected');
});

test('messages from a foreign origin, foreign window or other version are ignored', () => {
  const e = environment();
  e.receiver.receive({ origin: 'https://evil.example', source: e.parent, data: e.command() });
  e.receiver.receive({ origin: shellOrigin, source: {}, data: e.command() });
  e.receiver.receive({ origin: shellOrigin, source: e.parent, data: e.command({ protocolVersion: 2 }) });
  e.receiver.receive({ origin: shellOrigin, source: e.parent, data: { type: 'command-ack' } });
  assert.deepEqual(e.invoked, []);
  assert.deepEqual(e.parent.sent, []);
});

test('without a configured shell origin no command is accepted', () => {
  const parent = { sent: [], postMessage(message) { this.sent.push(message); } };
  const invoked = [];
  const receiver = new PresentationCommandReceiver({ parent, shellOrigin: null, commands: { clear: () => invoked.push('clear') } });
  receiver.receive({ origin: shellOrigin, source: parent, data: { type: 'command', protocolVersion: 1, commandId: 'clear', requestId: 'r' } });
  assert.deepEqual(invoked, []);
  assert.deepEqual(parent.sent, []);
});
