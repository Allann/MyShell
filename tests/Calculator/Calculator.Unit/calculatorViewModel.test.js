import test from 'node:test';
import assert from 'node:assert/strict';
import { CalculatorViewModel } from '../../../src/Calculator/Calculator.Ui/wwwroot/calculator-view-model.js';

function service(results = {}) {
  const calls = [];
  return {
    calls,
    async evaluate(left, operator, right) {
      calls.push([left, operator, right]);
      return results[`${left}${operator}${right}`] ?? { ok: true, value: String(Number(left) + Number(right)) };
    },
  };
}

async function press(viewModel, ...keys) {
  for (const key of keys) await viewModel.press(key);
}

test('binary operation is evaluated by the service and shown', async () => {
  const s = service({ '2+3': { ok: true, value: '5' } });
  const vm = new CalculatorViewModel(s);
  await press(vm, '2', '+', '3', '=');
  assert.deepEqual(s.calls, [['2', '+', '3']]);
  assert.equal(vm.state.display, '5');
  assert.equal(vm.state.error, null);
});

test('decimal entry keeps one decimal point and a leading zero', async () => {
  const vm = new CalculatorViewModel(service());
  await press(vm, '.', '5', '.', '2');
  assert.equal(vm.state.display, '0.52');
});

test('typed service errors are shown and the next digit starts fresh', async () => {
  const s = service({ '8/0': { ok: false, code: 'divide_by_zero', message: 'Cannot divide by zero' } });
  const vm = new CalculatorViewModel(s);
  await press(vm, '8', '/', '0', '=');
  assert.equal(vm.state.error, 'Cannot divide by zero');
  await press(vm, '4');
  assert.equal(vm.state.display, '4');
  assert.equal(vm.state.error, null);
});

test('a second operator completes the pending operation first', async () => {
  const s = service({ '2+3': { ok: true, value: '5' }, '5*4': { ok: true, value: '20' } });
  const vm = new CalculatorViewModel(s);
  await press(vm, '2', '+', '3', '*', '4', '=');
  assert.deepEqual(s.calls, [['2', '+', '3'], ['5', '*', '4']]);
  assert.equal(vm.state.display, '20');
});

test('equals without a pending operation does not call the service', async () => {
  const s = service();
  const vm = new CalculatorViewModel(s);
  await press(vm, '7', '=');
  assert.equal(s.calls.length, 0);
  assert.equal(vm.state.display, '7');
});

test('clear resets display, pending operation and error', async () => {
  const s = service({ '8/0': { ok: false, code: 'divide_by_zero', message: 'Cannot divide by zero' } });
  const vm = new CalculatorViewModel(s);
  await press(vm, '8', '/', '0', '=');
  vm.clear();
  assert.deepEqual(vm.state, { display: '0', error: null, busy: false, pending: null, fresh: true });
  await press(vm, '1', '=');
  assert.equal(s.calls.length, 1);
});

test('input is ignored while an evaluation is in flight', async () => {
  let release;
  const vm = new CalculatorViewModel({ evaluate: () => new Promise(resolve => { release = resolve; }) });
  await press(vm, '2', '+', '3');
  const evaluating = vm.press('=');
  assert.equal(vm.state.busy, true);
  await vm.press('9');
  release({ ok: true, value: '5' });
  await evaluating;
  assert.equal(vm.state.display, '5');
  assert.equal(vm.state.busy, false);
});

test('subscribers receive each state change and can unsubscribe', async () => {
  const vm = new CalculatorViewModel(service());
  const seen = [];
  const unsubscribe = vm.subscribe(state => seen.push(state.display));
  await press(vm, '4');
  unsubscribe();
  await press(vm, '2');
  assert.deepEqual(seen, ['0', '4']);
});

test('independent view models do not share state', async () => {
  const first = new CalculatorViewModel(service());
  const second = new CalculatorViewModel(service());
  await press(first, '9');
  assert.equal(second.state.display, '0');
});
