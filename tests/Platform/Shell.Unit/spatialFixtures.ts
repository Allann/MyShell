// Arrangements built the way a user builds them: views open from the dock into the centre, then are dragged to a band.
import { arrange, bringToCentre, dragTo, drop, emptyArrangement, type Arrangement } from '../../../src/Platform/Shell/src/spatial/arrangement.ts';
import type { Side, Zones } from '../../../src/Platform/Shell/src/spatial/zones.ts';

/** Drags a window by its title to page x, at height y, and drops it. */
export function dragWindow(arrangement: Arrangement, key: string, x: number, y: number, zones: Zones): Arrangement {
  const window = arrangement.windows[key];
  const grab = { x: 10, y: 12 };
  const { window: moved } = dragTo(window, { x, y }, grab, zones);
  return { ...arrangement, windows: { ...arrangement.windows, [key]: drop(moved, zones) } };
}

/** Middle of a side band. */
export function bandMiddle(side: Side, zones: Zones): number {
  return side === 'left' ? (zones.iconLeft + zones.focusLeft) / 2 : (zones.focusRight + zones.width - zones.iconRight) / 2;
}

/** The first view open in the centre, the others alternately in the left and right bands, stacked downwards. */
export function opened(keys: readonly string[], zones: Zones): Arrangement {
  let a = arrange(emptyArrangement(), keys, zones);
  keys.forEach((key, index) => {
    a = bringToCentre(a, key, zones);
    if (index === 0) return;
    const side: Side = index % 2 ? 'left' : 'right';
    a = dragWindow(a, key, bandMiddle(side, zones), zones.top + 20 + Math.floor((index - 1) / 2) * 400, zones);
  });
  return a;
}
