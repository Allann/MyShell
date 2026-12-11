// Which layout to show and which monitors the page covers. Pure: the browser facts are passed in.

export type LayoutSetting = 'auto' | 'classic' | 'spatial';
export type Layout = 'classic' | 'spatial';
/** An exact monitor from the Window Management API, in desktop coordinates; scale is its device pixel ratio. */
export type Monitor = { left: number; top: number; width: number; height: number; primary: boolean; label: string; scale: number };
/**
 * A workspace monitor within the page area: its horizontal extent, its visible vertical extent (top, bottom; the whole
 * page height when estimated) and how much of the page area it covers (overlap, in square pixels).
 */
export type Segment = { left: number; right: number; label: string; top?: number; bottom?: number; overlap?: number; id?: string };
export type ScreenInfo = {
  viewport: { width: number; height: number };
  /** The screen the window is mostly on. */
  screen: { width: number; height: number };
  /** Desktop x and y of the page area's top-left corner. */
  viewportLeft: number;
  viewportTop: number;
  /** The page's device pixel ratio. */
  scale: number;
  /** The browser reports more than one screen (no permission needed). */
  extended: boolean;
  /** Exact monitors, only when window-management permission is granted. */
  monitors: Monitor[] | null;
};

const ultrawideRatio = 2.3;
const fullScreenTolerance = 4;
/** A monitor counts as covered when the page area overlaps at least this share of its width and of its height. */
const coveredShare = 1 / 4;

const span = (start: number, end: number, from: number, to: number) => Math.max(0, Math.min(end, to) - Math.max(start, from));
/** Two monitors are in one row when their vertical extents overlap by more than half the shorter height. */
const sameRow = (a: Monitor, b: Monitor) => span(a.top, a.top + a.height, b.top, b.top + b.height) > Math.min(a.height, b.height) / 2;

/**
 * The workspace: monitors the page area covers, left to right; at least one. With exact monitors, only the covered
 * monitors in the same row as the one the page area covers most; monitors above or below are ignored.
 */
export function coveredMonitors(info: ScreenInfo): Segment[] {
  const { width, height } = info.viewport;
  if (info.monitors?.length) {
    const page = { left: info.viewportLeft, top: info.viewportTop, right: info.viewportLeft + width, bottom: info.viewportTop + height };
    const covered = info.monitors
      .map(monitor => ({
        monitor,
        x: span(monitor.left, monitor.left + monitor.width, page.left, page.right),
        y: span(monitor.top, monitor.top + monitor.height, page.top, page.bottom),
      }))
      .filter(({ monitor, x, y }) => x >= monitor.width * coveredShare && y >= monitor.height * coveredShare);
    if (covered.length) {
      const most = covered.reduce((best, next) => next.x * next.y > best.x * best.y ? next : best);
      return covered
        .filter(({ monitor }) => sameRow(monitor, most.monitor))
        .map(({ monitor, x, y }) => ({
          left: Math.max(0, monitor.left - page.left), right: Math.min(width, monitor.left + monitor.width - page.left),
          top: Math.max(0, monitor.top - page.top), bottom: Math.min(height, monitor.top + monitor.height - page.top),
          overlap: x * y, label: monitor.label, id: `${monitor.label}@${monitor.left},${monitor.top}`,
        }))
        .sort((a, b) => a.left - b.left);
    }
  }
  // Estimate: equal monitors the size of the current screen, side by side.
  const count = Math.max(1, Math.round(width / info.screen.width));
  return Array.from({ length: count }, (_, index) => ({
    left: width * index / count, right: width * (index + 1) / count, top: 0, bottom: height, overlap: width * height / count, label: `Monitor ${index + 1}`,
    id: `estimate@${Math.round(info.viewportLeft + width * index / count)}`,
  }));
}

export function isUltrawideFullScreen(info: ScreenInfo): boolean {
  const { screen, viewport } = info;
  return screen.width / screen.height >= ultrawideRatio &&
    Math.abs(viewport.width - screen.width) <= fullScreenTolerance && Math.abs(viewport.height - screen.height) <= fullScreenTolerance;
}

export function chooseLayout(setting: LayoutSetting, info: ScreenInfo): Layout {
  if (setting !== 'auto') return setting;
  return coveredMonitors(info).length >= 2 || isUltrawideFullScreen(info) ? 'spatial' : 'classic';
}


const physical = (size: number, scale: number) => Math.round(size * scale);

/**
 * The display setup, as a stable key. Exact monitors: each monitor's label and physical size, in rows from top to
 * bottom and left to right within a row; offsets, listing order and display scaling do not matter, so identical desks
 * share one setup. Otherwise: the current screen's physical size and whether the desktop has several screens.
 */
export function setupKey(info: ScreenInfo): string {
  if (!info.monitors?.length)
    return `estimate:${physical(info.screen.width, info.scale)}x${physical(info.screen.height, info.scale)}:${info.extended ? 'extended' : 'single'}`;
  const rows: Monitor[][] = [];
  for (const monitor of [...info.monitors].sort((a, b) => a.top - b.top || a.left - b.left)) {
    const row = rows.find(candidate => candidate.some(member => sameRow(member, monitor)));
    if (row) row.push(monitor); else rows.push([monitor]);
  }
  return 'exact:' + rows
    .map(row => row.sort((a, b) => a.left - b.left).map(m => `${m.label}@${physical(m.width, m.scale)}x${physical(m.height, m.scale)}`).join('|'))
    .join('/');
}

export type MonitorPermission = 'granted' | 'denied' | 'prompt' | 'unsupported';

/** Exact monitors are requested (on the next press) only while undecided and once the window covers several monitors. */
export function shouldRequestMonitors(permission: MonitorPermission, info: ScreenInfo): boolean {
  return permission === 'prompt' && coveredMonitors({ ...info, monitors: null }).length >= 2;
}
