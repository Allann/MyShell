// The spatial arrangement: where every widget view's window is and what state it is in. Pure transitions.
import { nearerSide, settle, sideScaleAt, stackSide, thumbnailScale, tierAt, verticalAt, type Point, type Side, type Size, type Tier, type Zones } from './zones.ts';

export type Rect = { x: number; y: number; w: number; h: number };
export type WindowState = Rect & {
  tier: Tier; side: Side;
  /** Display scale: 1 in the work area, the logarithmic curve's value in a side band. */
  scale: number;
  z: number;
  /** Where the window returns to in the work area. */
  restore: Point;
  /** Bounds before maximising, while maximised. */
  maximised: Rect | null;
  /** Order of minimising (higher is more recent), while minimised. */
  minimised: number | null;
  closed: boolean;
  /** Whether the view has ever been opened in this setup; a closed view that has reopens at its saved place. */
  opened: boolean;
};
export type Arrangement = { windows: Record<string, WindowState>; counter: number };
export type ViewState = 'centre' | 'left side' | 'right side' | 'left edge icon' | 'right edge icon' | 'minimised' | 'closed';

/** Widget manifests declare no size, so every view opens at the shell's default. */
export const defaultSize: Size = { w: 920, h: 640 };
export const minimumSize: Size = { w: 360, h: 240 };
export type ResizeHandle = 'n' | 's' | 'e' | 'w' | 'ne' | 'nw' | 'se' | 'sw';

export function emptyArrangement(): Arrangement {
  return { windows: {}, counter: 0 };
}

export function viewState(window: WindowState): ViewState {
  if (window.closed) return 'closed';
  if (window.minimised !== null) return 'minimised';
  if (window.tier === 'focus') return 'centre';
  return window.tier === 'side' ? `${window.side} side` : `${window.side} edge icon`;
}

const visible = (window: WindowState) => !window.closed && window.minimised === null;

function centred(zones: Zones, size: Size): Point {
  return { x: Math.max(zones.focusLeft, (zones.focusLeft + zones.focusRight - size.w) / 2), y: zones.top + 30 };
}

function insideFocus(point: Point, size: Size, zones: Zones): Point {
  return { x: Math.min(Math.max(point.x, zones.focusLeft), Math.max(zones.focusLeft, zones.focusRight - size.w)), y: Math.max(zones.top, point.y) };
}

/** A view never opened in this setup: closed, to open in the centre at the default size. */
function newWindow(z: number, zones: Zones): WindowState {
  const restore = centred(zones, defaultSize);
  return { ...restore, ...defaultSize, tier: 'focus', side: 'left', scale: 1, z, restore, maximised: null, minimised: null, closed: true, opened: false };
}

/** Re-stack every visible side window on one side, in their current top-to-bottom order. */
function restack(windows: Record<string, WindowState>, side: Side, zones: Zones, only?: Set<string>): Record<string, WindowState> {
  const onSide = Object.entries(windows)
    .filter(([, w]) => visible(w) && w.tier === 'side' && w.side === side)
    .sort(([keyA, a], [keyB, b]) => Number(only?.has(keyA) ?? 0) - Number(only?.has(keyB) ?? 0) || a.y - b.y)
    .map(([key, w]) => ({ key, w: w.w, h: w.h }));
  const result = { ...windows };
  for (const [key, position] of Object.entries(stackSide(onSide, side, zones)))
    if (!only || only.has(key)) result[key] = { ...result[key], ...position };
  return result;
}

/**
 * Brings the arrangement in line with the views that exist. A view without a saved place starts closed. Saved places
 * of views that no longer exist are kept, so they return unchanged with their widget.
 */
export function arrange(arrangement: Arrangement, keys: readonly string[], zones: Zones): Arrangement {
  const added = keys.filter(key => !arrangement.windows[key]);
  if (!added.length) return arrangement;
  let counter = arrangement.counter;
  const windows = { ...arrangement.windows };
  for (const key of added) windows[key] = newWindow(++counter, zones);
  return { windows, counter };
}

export function raise(arrangement: Arrangement, key: string): Arrangement {
  const window = arrangement.windows[key];
  if (!window) return arrangement;
  const counter = arrangement.counter + 1;
  return { counter, windows: { ...arrangement.windows, [key]: { ...window, z: counter } } };
}

export function close(arrangement: Arrangement, key: string): Arrangement {
  const window = arrangement.windows[key];
  return window ? { ...arrangement, windows: { ...arrangement.windows, [key]: { ...window, closed: true, minimised: null } } } : arrangement;
}

/** Opens, restores or pulls a window into the work area at its previous work-area place, and raises it. */
export function bringToCentre(arrangement: Arrangement, key: string, zones: Zones): Arrangement {
  const window = arrangement.windows[key];
  if (!window) return arrangement;
  const position = insideFocus(window.restore, window, zones);
  const moved = settle({ ...window, ...position, tier: 'focus', scale: 1, closed: false, minimised: null, opened: true }, window, zones);
  return raise({ ...arrangement, windows: { ...arrangement.windows, [key]: moved } }, key);
}

/** Every other visible work-area window goes to its nearer side band; both bands are tidied. */
export function shake(arrangement: Arrangement, except: string, zones: Zones): Arrangement {
  let windows = { ...arrangement.windows };
  for (const [key, w] of Object.entries(windows)) {
    if (key === except || !visible(w) || w.tier !== 'focus') continue;
    windows[key] = { ...w, tier: 'side', side: nearerSide(w.x + w.w / 2, zones), restore: { x: w.x, y: w.y } };
  }
  for (const side of ['left', 'right'] as const) windows = restack(windows, side, zones);
  return { ...arrangement, windows };
}

/** The work area between the menu bar and the dock. */
export function maximisedRect(zones: Zones): Rect {
  return { x: zones.focusLeft, y: zones.top, w: zones.focusRight - zones.focusLeft, h: zones.bottom - zones.top };
}

/** Resizes from one edge or corner, from the bounds at drag start; the opposite edges stay put. */
export function resizeRect(start: Rect, handle: ResizeHandle, dx: number, dy: number, zones: Zones): Rect {
  let { x: left, y: top } = start;
  let right = start.x + start.w, bottom = start.y + start.h;
  if (handle.includes('w')) left = Math.min(Math.max(left + dx, zones.focusLeft), right - minimumSize.w);
  if (handle.includes('e')) right = Math.max(Math.min(right + dx, zones.focusRight), left + minimumSize.w);
  if (handle.includes('n')) top = Math.min(Math.max(top + dy, zones.top), bottom - minimumSize.h);
  if (handle.includes('s')) bottom = Math.max(Math.min(bottom + dy, zones.bottom), top + minimumSize.h);
  return { x: left, y: top, w: right - left, h: bottom - top };
}

export function resize(arrangement: Arrangement, key: string, rect: Rect): Arrangement {
  const window = arrangement.windows[key];
  if (!window) return arrangement;
  return { ...arrangement, windows: { ...arrangement.windows, [key]: { ...window, ...rect, restore: { x: rect.x, y: rect.y }, maximised: null } } };
}

/** Maximise fills the work area and remembers the bounds; again restores them. */
export function toggleMaximise(arrangement: Arrangement, key: string, zones: Zones): Arrangement {
  const window = arrangement.windows[key];
  if (!window) return arrangement;
  const next: WindowState = window.maximised
    ? { ...window, ...window.maximised, maximised: null }
    : { ...window, ...maximisedRect(zones), tier: 'focus', scale: 1, maximised: { x: window.x, y: window.y, w: window.w, h: window.h } };
  return raise({ ...arrangement, windows: { ...arrangement.windows, [key]: next } }, key);
}

/** Double-click on a title bar: a side or icon window comes to the centre; a work-area window maximises or restores. */
export function titleDoubleClick(arrangement: Arrangement, key: string, zones: Zones): Arrangement {
  const window = arrangement.windows[key];
  if (!window) return arrangement;
  return window.tier === 'focus' ? toggleMaximise(arrangement, key, zones) : bringToCentre(arrangement, key, zones);
}

/** Dragging a maximised window: back to its previous size, keeping the grab point at the same place along the title. */
export function unmaximiseForDrag(window: WindowState, pointer: Point): WindowState {
  if (!window.maximised) return window;
  const fraction = (pointer.x - window.x) / window.w;
  const { w, h } = window.maximised;
  return { ...window, w, h, x: pointer.x - fraction * w, y: pointer.y - (pointer.y - window.y), maximised: null };
}

/** Hides a window into its widget's dock icon; its place, size and page are kept. */
export function minimise(arrangement: Arrangement, key: string): Arrangement {
  const window = arrangement.windows[key];
  if (!window) return arrangement;
  const counter = arrangement.counter + 1;
  return { counter, windows: { ...arrangement.windows, [key]: { ...window, minimised: counter } } };
}

function unminimise(arrangement: Arrangement, key: string): Arrangement {
  const window = arrangement.windows[key];
  return raise({ ...arrangement, windows: { ...arrangement.windows, [key]: { ...window, minimised: null } } }, key);
}

/** A closed view that has been opened before reopens at its saved place, size and scale. */
const reopensInPlace = (window: WindowState) => window.closed && window.opened;

function reopen(arrangement: Arrangement, key: string): Arrangement {
  const window = arrangement.windows[key];
  return raise({ ...arrangement, windows: { ...arrangement.windows, [key]: { ...window, closed: false, minimised: null } } }, key);
}

export type DockView = { key: string; widget: string; widgetTitle: string };
export type DockGroup = { widget: string; title: string; keys: string[]; running: boolean };

/** One dock entry per widget, in view order; running while any of its views is open (minimised included). */
export function dockGroups(views: readonly DockView[], arrangement: Arrangement): DockGroup[] {
  const groups = new Map<string, DockGroup>();
  for (const view of views) {
    const group = groups.get(view.widget) ?? { widget: view.widget, title: view.widgetTitle, keys: [], running: false };
    group.keys.push(view.key);
    const window = arrangement.windows[view.key];
    group.running ||= !!window && !window.closed;
    groups.set(view.widget, group);
  }
  return [...groups.values()];
}

/**
 * A dock click: focus the widget's most recent visible window; if all are minimised, restore the most recently
 * minimised one in place; if none is open, open its first view in the centre.
 */
export function dockActivate(arrangement: Arrangement, keys: readonly string[], zones: Zones): { arrangement: Arrangement; key: string } {
  const windows = keys.map(key => [key, arrangement.windows[key]] as const).filter(([, w]) => w);
  const shown = windows.filter(([, w]) => visible(w)).sort(([, a], [, b]) => b.z - a.z)[0];
  if (shown) return { arrangement: raise(arrangement, shown[0]), key: shown[0] };
  const hidden = windows.filter(([, w]) => !w.closed && w.minimised !== null).sort(([, a], [, b]) => b.minimised! - a.minimised!)[0];
  if (hidden) return { arrangement: unminimise(arrangement, hidden[0]), key: hidden[0] };
  const first = arrangement.windows[keys[0]];
  return { arrangement: first && reopensInPlace(first) ? reopen(arrangement, keys[0]) : bringToCentre(arrangement, keys[0], zones), key: keys[0] };
}

/** Picking a view from the dock list: restore a minimised one in place, bring any other to the centre. */
export function pickView(arrangement: Arrangement, key: string, zones: Zones): Arrangement {
  const window = arrangement.windows[key];
  if (!window) return arrangement;
  if (reopensInPlace(window)) return reopen(arrangement, key);
  return window.minimised !== null && !window.closed ? unminimise(arrangement, key) : bringToCentre(arrangement, key, zones);
}

/** Start of a drag: a work-area window remembers where it was, to return there from a side band or an edge icon. */
export function beginDrag(window: WindowState): WindowState {
  return window.tier === 'focus' ? { ...window, restore: { x: window.x, y: window.y } } : window;
}

/**
 * One pointer move while dragging by the title bar. The pointer decides the zone and the scale; the grab point is
 * scaled with the window so it stays under the pointer. Leaving an edge icon starts at the scale under the pointer.
 */
export function dragTo(window: WindowState, pointer: Point, grab: Point, zones: Zones): { window: WindowState; grab: Point } {
  const { tier, side } = tierAt(pointer.x, zones);
  const scale = tier === 'focus' ? 1 : tier === 'side' ? sideScaleAt(pointer.x, side, zones, window.w) : thumbnailScale(window.w);
  const next = tier === 'icon' ? { x: 36, y: 36 }
    : window.tier === 'icon' ? { x: window.w * scale / 2, y: 14 * scale }
    : { x: grab.x * scale / window.scale, y: grab.y * scale / window.scale };
  return { grab: next, window: { ...window, tier, side, scale, x: pointer.x - next.x, y: Math.max(zones.top, pointer.y - next.y) } };
}

/** End of a drag: nudge inside the zone; a work-area drop becomes the restore point. */
export function drop(window: WindowState, zones: Zones): WindowState {
  const settled = settle(window, window, zones);
  return settled.tier === 'focus' ? { ...settled, restore: { x: settled.x, y: settled.y } } : settled;
}

const isNumber = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value);
const isPoint = (value: unknown): boolean => typeof value === 'object' && value !== null && isNumber((value as Point).x) && isNumber((value as Point).y);
const isRect = (value: unknown): boolean => isPoint(value) && isNumber((value as Rect).w) && isNumber((value as Rect).h);

function isWindow(value: unknown): value is WindowState {
  const w = value as WindowState;
  return isRect(w) && ['focus', 'side', 'icon'].includes(w.tier) && ['left', 'right'].includes(w.side) && isNumber(w.scale) &&
    isNumber(w.z) && isPoint(w.restore) && (w.maximised === null || isRect(w.maximised)) &&
    (w.minimised === null || isNumber(w.minimised)) && typeof w.closed === 'boolean' && (w.opened === undefined || typeof w.opened === 'boolean');
}

/** A saved arrangement, or an empty one when it is missing or unreadable. */
export function parseArrangement(text: string | null): Arrangement {
  try {
    const value = JSON.parse(text ?? '') as Arrangement;
    if (isNumber(value.counter) && typeof value.windows === 'object' && value.windows !== null && Object.values(value.windows).every(isWindow))
      // Arrangements saved before views started closed have no opened flag: every window in them had been placed.
      return { windows: Object.fromEntries(Object.entries(value.windows).map(([key, w]) => [key, { ...w, opened: w.opened ?? true }])), counter: value.counter };
  } catch { /* unreadable: start empty */ }
  return emptyArrangement();
}

const gap = 14;
const overlaps = (a: WindowState, b: WindowState) =>
  a.x < b.x + b.w * b.scale && b.x < a.x + a.w * a.scale && a.y < b.y + b.h * b.scale && b.y < a.y + a.h * a.scale;

/** A side window stays on its monitor if that monitor is still a side band; its place is kept relative to the monitor. */
function keepOnMonitor(window: WindowState, from: Zones, to: Zones): WindowState | null {
  const centre = window.x + window.w * window.scale / 2;
  const monitor = from.monitors.find(candidate => centre >= candidate.left && centre < candidate.right);
  const target = monitor && to.monitors.find(candidate => candidate.id === monitor.id);
  if (!monitor || !target) return null;
  const moved = { ...window, x: window.x - monitor.left + target.left, y: window.y - monitor.top + target.top };
  const { tier, side } = tierAt(moved.x + moved.w * moved.scale / 2, to);
  return tier === 'side' ? settle({ ...moved, side }, moved, to) : null;
}

/**
 * Into the nearest remaining side band, at the position where the band's curve gives the window's scale, then nudged
 * down past any side window it would overlap.
 */
function intoBand(window: WindowState, to: Zones, others: WindowState[]): WindowState {
  const side = nearerSide(window.side === 'left' ? -Infinity : Infinity, to);
  const [start, end] = side === 'left' ? [to.focusLeft, to.iconLeft] : [to.focusRight, to.width - to.iconRight];
  const thumbnail = thumbnailScale(window.w);
  const t = thumbnail < 1 ? Math.min(1, Math.max(0, Math.log(window.scale) / Math.log(thumbnail))) : 0;
  let placed = settle({ ...window, tier: 'side' as const, side, x: start + Math.sign(end - start) * t * Math.abs(end - start) }, window, to);
  const obstacles = others.filter(other => other.tier === 'side' && visible(other));
  for (let blocker = obstacles.find(other => overlaps(placed, other)); blocker; blocker = obstacles.find(other => overlaps(placed, other))) {
    const below = blocker.y + blocker.h * blocker.scale + gap;
    if (below + placed.h * placed.scale > verticalAt(placed.x, to).bottom) break;
    placed = { ...placed, y: below };
  }
  return placed;
}

/**
 * Changed zones within a setup. Work-area windows follow the work area, keeping their size and place within it. Side
 * windows on a monitor still in the workspace keep their place on it; the others move into the nearest remaining band
 * at the position matching their scale. Edge icons keep their side if its strip remains. States are kept.
 */
export function refit(arrangement: Arrangement, from: Zones, to: Zones): Arrangement {
  if (JSON.stringify(from) === JSON.stringify(to)) return arrangement;
  const area = { w: to.focusRight - to.focusLeft, h: to.bottom - to.top };
  const follow = (point: Point, size: Size) => insideFocus({ x: to.focusLeft + point.x - from.focusLeft, y: to.top + point.y - from.top }, size, to);
  const windows: Record<string, WindowState> = {};
  const homeless: [string, WindowState][] = [];
  for (const [key, w] of Object.entries(arrangement.windows)) {
    const size = { w: Math.min(w.w, area.w), h: Math.min(w.h, area.h) };
    const restore = follow(w.restore, size);
    if (w.tier === 'focus') {
      windows[key] = w.maximised ? { ...w, ...maximisedRect(to), restore } : settle({ ...w, ...size, ...follow(w, size), restore }, size, to);
    } else if (w.tier === 'icon') {
      const strip = (side: Side) => (side === 'left' ? to.iconLeft : to.iconRight) > 0;
      windows[key] = { ...w, side: strip(w.side) ? w.side : w.side === 'left' ? 'right' : 'left', restore };
    } else {
      const kept = keepOnMonitor({ ...w, restore }, from, to);
      if (kept) windows[key] = kept; else homeless.push([key, { ...w, restore }]);
    }
  }
  for (const [key, w] of homeless) windows[key] = intoBand(w, to, Object.values(windows));
  return { ...arrangement, windows };
}
