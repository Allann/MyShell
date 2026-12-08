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
};

const menuBarHeight = 44;
const dockHeight = 104;
const monitorIconStrip = 96;
const thumbnailWidth = 96;
/** Scale used when the shell itself stacks side windows. */
export const stackScale = 0.42;

/** One monitor: the centre half is the work area. Several: a whole monitor is, and the others are side bands. */
export function zonesFor(width: number, height: number, monitors: Segment[]): Zones {
  const base = { width, height, top: menuBarHeight, bottom: height - dockHeight };
  if (monitors.length < 2) {
    const icon = Math.max(88, width * 0.045);
    return { ...base, focusLeft: width / 4, focusRight: width * 3 / 4, iconLeft: icon, iconRight: icon, bezels: [] };
  }
  const primary = monitors.findIndex(monitor => monitor.primary);
  const index = monitors.length % 2 ? (monitors.length - 1) / 2 : primary >= 0 ? primary : monitors.length / 2 - 1;
  return {
    ...base, focusLeft: monitors[index].left, focusRight: monitors[index].right,
    iconLeft: index > 0 ? monitorIconStrip : 0, iconRight: index < monitors.length - 1 ? monitorIconStrip : 0,
    bezels: monitors.slice(1).map(monitor => monitor.left),
  };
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
  if (placed.tier === 'side') return placed.side === 'left'
    ? { ...placed, y, x: fit(placed.x, zones.iconLeft + 6, zones.focusLeft - width - 6) }
    : { ...placed, y, x: fit(placed.x, zones.focusRight + 6, zones.width - zones.iconRight - width - 6) };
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
  const result: Record<string, Point & { scale: number }> = {};
  let column = 0, y = zones.top + gap;
  for (const item of items) {
    const height = item.h * stackScale;
    if (y + height > zones.bottom && y > zones.top + gap) { column++; y = zones.top + gap; }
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
