// Calculator presentation view model.
// Owns keypad/display state for one open view. Domain evaluation belongs to the
// stateless calculator service; this module holds no server state and no DOM.

/** @typedef {{ left: string, operator: string }} PendingOperation */
/** @typedef {{ display: string, error: string | null, busy: boolean, pending: PendingOperation | null, fresh: boolean }} CalculatorState */
/** @typedef {{ ok: true, value: string } | { ok: false, code: string, message: string }} EvaluationOutcome */
/** @typedef {{ evaluate(left: string, operator: string, right: string): Promise<EvaluationOutcome> }} EvaluationService */

export const operators = Object.freeze(['+', '-', '*', '/']);

/** @returns {CalculatorState} */
export const initialState = () => ({ display: '0', error: null, busy: false, pending: null, fresh: true });

// Pure transitions -----------------------------------------------------------

/** @param {CalculatorState} state @param {string} digit @returns {CalculatorState} */
export function enterDigit(state, digit) {
  const display = state.fresh ? digit : state.display === '0' ? digit : state.display + digit;
  return { ...state, display, fresh: false, error: null };
}

/** @param {CalculatorState} state @returns {CalculatorState} */
export function enterDecimalPoint(state) {
  if (state.fresh) return { ...state, display: '0.', fresh: false, error: null };
  return state.display.includes('.') ? state : { ...state, display: state.display + '.' };
}

/** @param {CalculatorState} state @param {string} operator @returns {CalculatorState} */
export function chooseOperator(state, operator) {
  return { ...state, pending: { left: state.display, operator }, fresh: true, error: null };
}

/** @param {CalculatorState} state @param {EvaluationOutcome} outcome @returns {CalculatorState} */
export function applyOutcome(state, outcome) {
  return outcome.ok
    ? { ...state, display: outcome.value, pending: null, fresh: true, busy: false, error: null }
    : { ...state, pending: null, fresh: true, busy: false, error: outcome.message };
}

// Stateful view model wrapper ---------------------------------------------------

export class CalculatorViewModel {
  /** @param {EvaluationService} service */
  constructor(service) {
    this.service = service;
    /** @type {CalculatorState} */
    this.state = initialState();
    /** @type {Set<(state: CalculatorState) => void>} */
    this.listeners = new Set();
  }

  /** @param {(state: CalculatorState) => void} listener */
  subscribe(listener) {
    this.listeners.add(listener);
    listener(this.state);
    return () => { this.listeners.delete(listener); };
  }

  /** @param {string} key one of 0-9, '.', '+', '-', '*', '/', '=', 'C' */
  async press(key) {
    if (this.state.busy) return;
    if (key === 'C') return this.clear();
    if (/^\d$/.test(key)) return this.set(enterDigit(this.state, key));
    if (key === '.') return this.set(enterDecimalPoint(this.state));
    if (key === '=') return this.evaluatePending();
    if (operators.includes(key)) {
      if (this.state.pending && !this.state.fresh) await this.evaluatePending();
      if (!this.state.error) this.set(chooseOperator(this.state, key));
    }
  }

  clear() { this.set(initialState()); }

  async evaluatePending() {
    const { pending, fresh, display } = this.state;
    if (!pending || fresh) return;
    this.set({ ...this.state, busy: true });
    const outcome = await this.service.evaluate(pending.left, pending.operator, display);
    this.set(applyOutcome(this.state, outcome));
  }

  /** @param {CalculatorState} state */
  set(state) {
    if (state === this.state) return;
    this.state = state;
    for (const listener of this.listeners) listener(state);
  }
}

// HTTP adapter for the stateless calculator service ---------------------------------

/** @param {typeof fetch} fetcher @returns {EvaluationService} */
export function httpEvaluationService(fetcher = fetch) {
  return {
    async evaluate(left, operator, right) {
      try {
        const response = await fetcher('/api/evaluate', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ left, operator, right }),
        });
        const body = await response.json();
        return response.ok
          ? { ok: true, value: body.result }
          : { ok: false, code: body.code ?? 'failed', message: body.title ?? 'Calculation failed' };
      } catch {
        return { ok: false, code: 'unavailable', message: 'Calculator service unavailable' };
      }
    },
  };
}
