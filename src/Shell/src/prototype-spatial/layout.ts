// PROTOTYPE — throwaway. Spatial workspace geometry: zones, tiers, shake detection, side stacking.
// See docs/Concept/prototype-1. Not production code; no tests by design.

export type Tier = 'focus' | 'side' | 'icon';
export type Side = 'left' | 'right';
export type Point = { x: number; y: number };
export type Placement = { x: number; y: number; tier: Tier; side: Side; z: number; restore: Point };
/** A monitor's horizontal extent within the browser viewport. */
export type Segment = { left: number; right: number; label: string; primary: boolean };
export type Zones = {
  width: number; height: number; iconLeft: number; iconRight: number; focusLeft: number; focusRight: number; top: number; bottom: number;
  /** Monitors the window covers, when more than one; bezels lie between them. */
  segments: Segment[];
};

/** Windows in the side band are shown at this scale, live and interactive. */
export const SIDE_SCALE = 0.42;

const monitorIcon = 96;

/**
 * One display: the centre half is the focus area, as in the talk. Several monitors: the middle monitor (or the
 * primary, for an even count) is the focus area, the others are side bands, and the outer edges hold icons.
 */
export function zonesFor(width: number, height: number, segments: Segment[] = []): Zones {
  const base = { width, height, top: 44, bottom: height - 104 };
  if (segments.length < 2) {
    const icon = Math.max(88, width * 0.045);
    return { ...base, iconLeft: icon, iconRight: icon, focusLeft: width * 0.25, focusRight: width * 0.75, segments: [] };
  }
  const index = segments.length % 2 ? (segments.length - 1) / 2 : Math.max(0, segments.findIndex(segment => segment.primary));
  const focus = segments[index];
  return {
    ...base, segments, focusLeft: focus.left, focusRight: focus.right,
    iconLeft: index > 0 ? monitorIcon : 0, iconRight: index < segments.length - 1 ? monitorIcon : 0,
  };
}

/** After a drop, keep a window inside its zone so it never straddles the focus edge or a bezel. */
export function settle(placement: Placement, size: { w: number; h: number }, zones: Zones): Placement {
  const fit = (x: number, min: number, max: number) => max < min ? x : Math.min(Math.max(x, min), max);
  const width = size.w * scaleOf(placement.tier);
  if (placement.tier === 'focus') return { ...placement, x: fit(placement.x, zones.focusLeft + 6, zones.focusRight - width - 6) };
  if (placement.tier === 'side') return placement.side === 'left'
    ? { ...placement, x: fit(placement.x, zones.iconLeft + 6, zones.focusLeft - width - 6) }
    : { ...placement, x: fit(placement.x, zones.focusRight + 6, zones.width - zones.iconRight - width - 6) };
  return placement;
}

/** Which side a window goes to when sent away from the focus area; a side that does not exist is skipped. */
export function nearerSide(centre: number, zones: Zones): Side {
  if (zones.focusLeft <= zones.iconLeft) return 'right';
  if (zones.focusRight >= zones.width - zones.iconRight) return 'left';
  return centre < (zones.focusLeft + zones.focusRight) / 2 ? 'left' : 'right';
}

/** The pointer position, not the window centre, decides the tier: it is what the user is looking at while dragging. */
export function tierAt(x: number, zones: Zones): { tier: Tier; side: Side } {
  const side: Side = x < (zones.focusLeft + zones.focusRight) / 2 ? 'left' : 'right';
  if (x < zones.iconLeft || x > zones.width - zones.iconRight) return { tier: 'icon', side };
  if (x < zones.focusLeft || x > zones.focusRight) return { tier: 'side', side };
  return { tier: 'focus', side };
}

export function scaleOf(tier: Tier): number {
  return tier === 'focus' ? 1 : tier === 'side' ? SIDE_SCALE : 0;
}

/** Counts rapid horizontal direction reversals during one drag; fires once. */
export class ShakeDetector {
  private samples: { t: number; x: number }[] = [];
  private fired = false;

  add(x: number, t: number): boolean {
    this.samples.push({ t, x });
    this.samples = this.samples.filter(sample => t - sample.t <= 700);
    if (this.fired) return false;
    let reversals = 0, direction = 0, anchor = this.samples[0].x;
    for (const sample of this.samples) {
      const delta = sample.x - anchor;
      if (Math.abs(delta) < 30) continue;
      const next = Math.sign(delta);
      if (direction && next !== direction) reversals++;
      direction = next; anchor = sample.x;
    }
    if (reversals >= 3) { this.fired = true; return true; }
    return false;
  }
}

/** Stacks side windows in columns, starting next to the focus area and growing outwards. */
export function stackSide(items: { key: string; w: number; h: number }[], side: Side, zones: Zones): Record<string, Point> {
  const gap = 14;
  const columnWidth = Math.max(0, ...items.map(item => item.w * SIDE_SCALE));
  const result: Record<string, Point> = {};
  let column = 0, y = zones.top + gap;
  for (const item of items) {
    const height = item.h * SIDE_SCALE;
    if (y + height > zones.bottom && y > zones.top + gap) { column++; y = zones.top + gap; }
    const offset = gap + column * (columnWidth + gap);
    result[item.key] = { x: side === 'left' ? zones.focusLeft - offset - item.w * SIDE_SCALE : zones.focusRight + offset, y };
    y += height + gap;
  }
  return result;
}
