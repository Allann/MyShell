// DOM adapter: binds keypad and display to the view model, and connects the
// shell command bridge. Replacing this file must not change view logic or domain behaviour.
import { CalculatorViewModel, httpEvaluationService } from './calculator-view-model.js';
import { PresentationCommandReceiver } from './presentation-commands.js';

const display = document.querySelector('output');
const error = document.querySelector('[role="alert"]');
const keys = document.querySelector('.keys');
const viewModel = new CalculatorViewModel(httpEvaluationService());

const layout = [['7', '7'], ['8', '8'], ['9', '9'], ['÷', '/'], ['4', '4'], ['5', '5'], ['6', '6'], ['×', '*'],
  ['1', '1'], ['2', '2'], ['3', '3'], ['−', '-'], ['C', 'C'], ['0', '0'], ['.', '.'], ['+', '+'], ['=', '=']];
const buttons = layout.map(([label, key]) => {
  const button = document.createElement('button');
  button.textContent = label;
  if (key === '=') button.className = 'equals';
  button.addEventListener('click', () => void viewModel.press(key));
  keys.append(button);
  return button;
});

viewModel.subscribe(state => {
  display.textContent = state.display;
  error.textContent = state.error ?? '';
  for (const button of buttons) button.disabled = state.busy;
});

async function connectShell() {
  let shellOrigin = null;
  try { shellOrigin = (await (await fetch('/presentation/bootstrap')).json()).shellOrigin ?? null; } catch { /* standalone */ }
  if (!shellOrigin || window.parent === window) return;
  const receiver = new PresentationCommandReceiver({
    parent: window.parent, shellOrigin, commands: { clear: () => viewModel.clear() },
  });
  window.addEventListener('message', event => receiver.receive(event));
}
void connectShell();
