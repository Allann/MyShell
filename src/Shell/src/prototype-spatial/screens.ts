// PROTOTYPE — throwaway. Which monitors the browser viewport covers.
// Simulated: ?screens=1920x1080,1920x1080*,1920x1080 (a * marks the primary) splits the viewport proportionally,
// so a multi-monitor layout can be tried on any single display.
// Detected: Chrome/Edge Window Management API (window.getScreenDetails), after a one-time permission prompt.
import { useCallback, useEffect, useState } from 'react';
import type { Segment } from './layout';

type ScreenDetailed = { left: number; top: number; width: number; height: number; availLeft: number; availTop: number; availWidth: number; availHeight: number; isPrimary: boolean; label: string; devicePixelRatio: number };
type ScreenDetails = EventTarget & { screens: ScreenDetailed[] };
type WindowWithScreens = Window & { getScreenDetails?: () => Promise<ScreenDetails> };
export type ScreenSource = 'single' | 'simulated' | 'detected' | 'unsupported' | 'denied';

const simulated = new URLSearchParams(location.search).get('screens');

function simulate(spec: string, width: number): Segment[] {
  const screens = spec.split(',').map(part => {
    const [w, h] = part.replace('*', '').split('x').map(Number);
    return { w: w || 1920, h: h || 1080, primary: part.includes('*') };
  });
  const scale = width / screens.reduce((sum, screen) => sum + screen.w, 0);
  let left = 0;
  return screens.map((screen, index) => {
    const segment = { left, right: left + screen.w * scale, label: `Screen ${index + 1} · ${screen.w}×${screen.h} (simulated)`, primary: screen.primary };
    left = segment.right;
    return segment;
  });
}

/** Viewport-relative horizontal extents of the screens the viewport overlaps. Assumes side-by-side monitors. */
function covered(details: ScreenDetails): Segment[] {
  const viewLeft = window.screenX + (window.outerWidth - window.innerWidth) / 2;
  return details.screens
    .map((screen, index) => ({
      left: Math.max(0, screen.left - viewLeft), right: Math.min(window.innerWidth, screen.left + screen.width - viewLeft),
      label: `${screen.label || `Screen ${index + 1}`} · ${screen.width}×${screen.height}${screen.isPrimary ? ' · primary' : ''}`, primary: screen.isPrimary,
    }))
    .filter(segment => segment.right - segment.left > 200)
    .sort((a, b) => a.left - b.left);
}

export function useScreens() {
  const [details, setDetails] = useState<ScreenDetails | null>(null);
  const [source, setSource] = useState<ScreenSource>(simulated ? 'simulated' : 'single');
  const [segments, setSegments] = useState<Segment[]>(() => simulated ? simulate(simulated, innerWidth) : []);
  const [screenCount, setScreenCount] = useState(simulated ? segments.length : 1);

  const detect = useCallback(async () => {
    const getScreenDetails = (window as WindowWithScreens).getScreenDetails;
    if (!getScreenDetails) { setSource('unsupported'); return null; }
    try {
      const result = await getScreenDetails.call(window);
      setDetails(result); setSource('detected');
      return result;
    } catch { setSource('denied'); return null; }
  }, []);

  // Detect without prompting when permission was already granted.
  useEffect(() => {
    if (simulated) return;
    navigator.permissions?.query({ name: 'window-management' as PermissionName })
      .then(status => { if (status.state === 'granted') void detect(); })
      .catch(() => undefined);
  }, [detect]);

  // Recompute on resize, on screen changes, and (because there is no move event) once a second while detected.
  useEffect(() => {
    const update = () => {
      if (simulated) setSegments(simulate(simulated, innerWidth));
      else if (details) { setSegments(covered(details)); setScreenCount(details.screens.length); }
    };
    update();
    window.addEventListener('resize', update);
    details?.addEventListener('screenschange', update);
    const timer = details ? setInterval(update, 1000) : undefined;
    return () => { window.removeEventListener('resize', update); details?.removeEventListener('screenschange', update); clearInterval(timer); };
  }, [details]);

  /** Experimental: open a window sized to the union of all screens' available areas. Chrome may shrink it. */
  const span = useCallback(async () => {
    const result = details ?? await detect();
    if (!result) return 'Screen details unavailable: allow window management for this site, in Chrome or Edge.';
    const left = Math.min(...result.screens.map(s => s.availLeft)), top = Math.min(...result.screens.map(s => s.availTop));
    const right = Math.max(...result.screens.map(s => s.availLeft + s.availWidth));
    const bottom = Math.min(...result.screens.map(s => s.availTop + s.availHeight));
    const url = new URL(location.href);
    url.searchParams.set('span', `${left},${top},${right - left},${bottom - top}`);
    const opened = window.open(url, 'spatial-span', `popup,left=${left},top=${top},width=${right - left},height=${bottom - top}`);
    return opened ? '' : 'The browser blocked the spanning window. Allow pop-ups for this site and try again.';
  }, [details, detect]);

  return { segments, source, screenCount, detect, span };
}

/** In a window opened by span(): retry the size and report what the browser actually allowed. */
export function spanReport(): Promise<string> | null {
  const requested = new URLSearchParams(location.search).get('span');
  if (!requested) return null;
  const [left, top, width, height] = requested.split(',').map(Number);
  return new Promise(resolve => setTimeout(() => {
    try { window.moveTo(left, top); window.resizeTo(width, height); } catch { /* reported below */ }
    setTimeout(() => resolve(`Spanning window: requested ${width}×${height} at ${left},${top}; got ${window.outerWidth}×${window.outerHeight} at ${window.screenX},${window.screenY}.`), 400);
  }, 300));
}
