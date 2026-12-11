// Saved arrangements, one per display setup, in the browser's storage. The zones they were last laid out in are kept
// with them, so a change of zones within a setup can be refitted.
import { emptyArrangement, parseArrangement, type Arrangement } from './arrangement.ts';
import type { Zones } from './zones.ts';

export type SetupStorage = Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>;
export type SavedSetup = { arrangement: Arrangement; zones: Zones | null };

const prefix = 'shell-spatial-setup:';
/** The single arrangement saved before display setups existed, and its zone signature. */
const legacyArrangement = 'shell-spatial-arrangement';
const legacyZones = 'shell-spatial-zones';

const isNumber = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value);

function parseZones(value: unknown): Zones | null {
  const zones = value as Zones;
  const numbers = [zones?.width, zones?.height, zones?.focusLeft, zones?.focusRight, zones?.top, zones?.bottom, zones?.iconLeft, zones?.iconRight];
  const valid = numbers.every(isNumber) && Array.isArray(zones.bezels) && zones.bezels.every(isNumber) && Array.isArray(zones.monitors) &&
    zones.monitors.length > 0 && zones.monitors.every(m => typeof m.id === 'string' && typeof m.label === 'string' && [m.left, m.right, m.top, m.bottom].every(isNumber));
  return valid ? zones : null;
}

/** Whether anything has been saved for this setup. */
export function isKnownSetup(storage: SetupStorage, setup: string): boolean {
  return storage.getItem(prefix + setup) !== null;
}

/** The setup's saved arrangement and zones. A new setup starts empty, or with the pre-setup arrangement if one is left. */
export function loadSetup(storage: SetupStorage, setup: string): SavedSetup {
  const text = storage.getItem(prefix + setup);
  if (text === null) {
    const legacy = storage.getItem(legacyArrangement);
    if (legacy === null) return { arrangement: emptyArrangement(), zones: null };
    storage.removeItem(legacyArrangement);
    storage.removeItem(legacyZones);
    const arrangement = parseArrangement(legacy);
    storage.setItem(prefix + setup, JSON.stringify({ arrangement, zones: null }));
    return { arrangement, zones: null };
  }
  try {
    const saved = JSON.parse(text) as { arrangement?: unknown; zones?: unknown };
    return { arrangement: parseArrangement(JSON.stringify(saved.arrangement ?? null)), zones: parseZones(saved.zones) };
  } catch {
    return { arrangement: emptyArrangement(), zones: null };
  }
}

export function saveSetup(storage: SetupStorage, setup: string, arrangement: Arrangement, zones: Zones): void {
  storage.setItem(prefix + setup, JSON.stringify({ arrangement, zones }));
}
