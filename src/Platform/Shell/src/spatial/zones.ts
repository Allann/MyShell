// Spatial workspace geometry: work area, side bands, icon strips, the logarithmic side curve, drop settling,
// stacking and shake detection. Pure.
import type { Segment } from './screens.ts';

export type Tier = 'focus' | 'side' | 'icon';
export type Side = 'left' | 'right';
export type Point = { x: number; y: number };
export type Size = { w: number; h: number };
export type Zones = {
  width: number; height: number;
  /** The work area spans focusLeft..focusRight, between top (menu bar) and bottom (dock). */
  focusLeft: number; focusRight: number; top: number; bottom: number;
  /** Width of the icon strip at each outer edge; 0 where that side has no band. */
  iconLeft: number; iconRight: number;
  /** Page x of each boundary between covered monitors. */
  bezels: number[];
  /** The workspace monitors, left to right, with their visible vertical extents. */
  monitors: { id: string; label: string; left: number; right: number; top: number; bottom: number }[];
};

const menuBarHeight = 44;
const dockHeight = 104;
const monitorIconStrip = 96;
const thumbnailWidth = 96;
/** Scale used when the shell itself stacks side windows. */
export const stackScale = 0.42;

/**
 * The work-area monitor: the middle one for an odd count; for an even count, the one the window covers most, an exact
 * tie going to the monitor nearest left of centre.
 */
function workAreaIndex(monitors: Segment[]): number {
  if (monitors.length % 2) return (monitors.length - 1) / 2;
  const leftOfCentre = monitors.length / 2 - 1;
  const most = Math.max(...monitors.map(monitor => monitor.overlap ?? 0));
  return monitors
    .map((monitor, index) => ({ index, tied: (monitor.overlap ?? 0) === most }))
    .filter(candidate => candidate.tied)
    .sort((a, b) => Math.abs(a.index - leftOfCentre) - Math.abs(b.index - leftOfCentre) || a.index - b.index)[0].index;
}

/** One monitor: the centre half is the work area. Several: a whole monitor is, and the others are side bands. */
export function zonesFor(width: number, height: number, segments: Segment[]): Zones {
  const monitors = (segments.length ? segments : [{ left: 0, right: width, label: 'Monitor 1' }])
    .map(({ id, left, right, label, top, bottom }) => ({ id: id ?? label, left, right, label, top: top ?? 0, bottom: bottom ?? height }));
  const index = monitors.length < 2 ? 0 : workAreaIndex(segments);
  const base = { width, height, monitors, top: monitors[index].top + menuBarHeight, bottom: monitors[index].bottom - dockHeight };
  if (monitors.length < 2) {
    const icon = Math.max(88, width * 0.045);
    return { ...base, focusLeft: width / 4, focusRight: width * 3 / 4, iconLeft: icon, iconRight: icon, bezels: [] };
  }
  // Page area beyond the outer monitors is off-screen: strips and bands start at the monitors' outer edges.
  const outerLeft = monitors[0].left, outerRight = width - monitors[monitors.length - 1].right;
  return {
    ...base, focusLeft: monitors[index].left, focusRight: monitors[index].right,
    iconLeft: outerLeft + (index > 0 ? monitorIconStrip : 0), iconRight: outerRight + (index < monitors.length - 1 ? monitorIconStrip : 0),
    bezels: monitors.slice(1).map(monitor => monitor.left),
  };
}

/** The visible vertical extent for windows at page x: below the menu bar height, within the monitor there. */
export function verticalAt(x: number, zones: Zones): { top: number; bottom: number } {
  const monitor = zones.monitors.find(candidate => x >= candidate.left && x < candidate.right)
    ?? (x < zones.monitors[0].left ? zones.monitors[0] : zones.monitors[zones.monitors.length - 1]);
  return { top: monitor.top + menuBarHeight, bottom: monitor.bottom };
}

/** The pointer, not the window, decides the zone. */
export function tierAt(x: number, zones: Zones): { tier: Tier; side: Side } {
  const side: Side = x < (zones.focusLeft + zones.focusRight) / 2 ? 'left' : 'right';
  if (x < zones.iconLeft || x > zones.width - zones.iconRight) return { tier: 'icon', side };
  if (x < zones.focusLeft || x > zones.focusRight) return { tier: 'side', side };
  return { tier: 'focus', side };
}

export function thumbnailScale(width: number): number {
  return Math.min(1, Math.max(0.05, thumbnailWidth / width));
}

/** scale = thumbnail ^ t, t from 0 at the work-area edge to 1 at the icon strip: equal proportional shrink per step. */
export function sideScaleAt(x: number, side: Side, zones: Zones, width: number): number {
  const [start, end] = side === 'left' ? [zones.focusLeft, zones.iconLeft] : [zones.focusRight, zones.width - zones.iconRight];
  const band = Math.abs(start - end);
  const t = band > 0 ? Math.min(1, Math.max(0, Math.abs(x - start) / band)) : 1;
  return Math.pow(thumbnailScale(width), t);
}

type Placed = { x: number; y: number; tier: Tier; side: Side; scale: number };

/** Keep a dropped window inside its zone: never across the work-area edge or a bezel. */
export function settle<T extends Placed>(placed: T, size: Size, zones: Zones): T {
  const fit = (x: number, min: number, max: number) => max < min ? min : Math.min(Math.max(x, min), max);
  const width = size.w * placed.scale;
  const y = Math.max(zones.top, placed.y);
  if (placed.tier === 'focus') return { ...placed, y, x: fit(placed.x, zones.focusLeft + 6, zones.focusRight - width - 6) };
  if (placed.tier === 'side') {
    const x = placed.side === 'left'
      ? fit(placed.x, zones.iconLeft + 6, zones.focusLeft - width - 6)
      : fit(placed.x, zones.focusRight + 6, zones.width - zones.iconRight - width - 6);
    const visible = verticalAt(x + width / 2, zones);
    return { ...placed, x, y: fit(placed.y, visible.top, visible.bottom - size.h * placed.scale) };
  }
  return placed;
}

/** The side a window goes to when sent away from the work area; a side without a band is skipped. */
export function nearerSide(centre: number, zones: Zones): Side {
  if (zones.focusLeft <= zones.iconLeft) return 'right';
  if (zones.focusRight >= zones.width - zones.iconRight) return 'left';
  return centre < (zones.focusLeft + zones.focusRight) / 2 ? 'left' : 'right';
}

/** Columns of side windows at stackScale, starting beside the work area and growing outwards. */
export function stackSide(items: (Size & { key: string })[], side: Side, zones: Zones): Record<string, Point & { scale: number }> {
  const gap = 14;
  const columnWidth = Math.max(0, ...items.map(item => item.w * stackScale));
  const visible = verticalAt(side === 'left' ? zones.focusLeft - 1 : zones.focusRight + 1, zones);
  const top = visible.top, bottom = visible.bottom - dockHeight;
  const result: Record<string, Point & { scale: number }> = {};
  let column = 0, y = top + gap;
  for (const item of items) {
    const height = item.h * stackScale;
    if (y + height > bottom && y > top + gap) { column++; y = top + gap; }
    const offset = gap + column * (columnWidth + gap);
    result[item.key] = { x: side === 'left' ? zones.focusLeft - offset - item.w * stackScale : zones.focusRight + offset, y, scale: stackScale };
    y += height + gap;
  }
  return result;
}

/** Three horizontal direction reversals of at least 30 px within 700 ms; fires once per drag. */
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
