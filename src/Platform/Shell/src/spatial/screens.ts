// Which layout to show and which monitors the page covers. Pure: the browser facts are passed in.

export type LayoutSetting = 'auto' | 'classic' | 'spatial';
export type Layout = 'classic' | 'spatial';
/** An exact monitor from the Window Management API, in desktop coordinates. */
export type Monitor = { left: number; width: number; height: number; primary: boolean; label: string };
/** A monitor's horizontal extent within the page area. */
export type Segment = { left: number; right: number; primary: boolean; label: string };
export type ScreenInfo = {
  viewport: { width: number; height: number };
  /** The screen the window is mostly on. */
  screen: { width: number; height: number };
  /** Desktop x of the page area's left edge. */
  viewportLeft: number;
  /** The browser reports more than one screen (no permission needed). */
  extended: boolean;
  /** Exact monitors, only when window-management permission is granted. */
  monitors: Monitor[] | null;
};

const ultrawideRatio = 2.3;
const fullScreenTolerance = 4;
const minimumOverlap = 200;

/** Monitors the page area covers, left to right; at least one. */
export function coveredMonitors(info: ScreenInfo): Segment[] {
  const { width } = info.viewport;
  if (info.monitors?.length) {
    const covered = info.monitors
      .map(monitor => ({
        left: Math.max(0, monitor.left - info.viewportLeft),
        right: Math.min(width, monitor.left + monitor.width - info.viewportLeft),
        primary: monitor.primary, label: monitor.label,
      }))
      .filter(segment => segment.right - segment.left > minimumOverlap)
      .sort((a, b) => a.left - b.left);
    if (covered.length) return covered;
  }
  // Estimate: equal monitors the size of the current screen, side by side.
  const count = Math.max(1, Math.round(width / info.screen.width));
  return Array.from({ length: count }, (_, index) => ({
    left: width * index / count, right: width * (index + 1) / count, primary: false, label: `Monitor ${index + 1}`,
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

/** Several monitors exist but the page covers one: count is known only with exact monitors. */
export function monitorHint(info: ScreenInfo): { count: number | null } | null {
  if (coveredMonitors(info).length >= 2) return null;
  if (info.monitors && info.monitors.length > 1) return { count: info.monitors.length };
  return info.extended ? { count: null } : null;
}
