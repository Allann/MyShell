// Reads the browser's screen facts for the pure layout rules, and keeps them current.
import { useCallback, useEffect, useState } from 'react';
import type { LayoutSetting, Monitor, ScreenInfo } from './screens.ts';

type ScreenDetailed = { left: number; width: number; height: number; isPrimary: boolean; label: string };
type ScreenDetails = EventTarget & { screens: ScreenDetailed[] };
type ScreenAware = Window & { getScreenDetails?: () => Promise<ScreenDetails> };
export type DetectOutcome = 'granted' | 'denied' | 'unsupported';

function read(monitors: Monitor[] | null): ScreenInfo {
  return {
    viewport: { width: innerWidth, height: innerHeight },
    screen: { width: screen.width, height: screen.height },
    viewportLeft: screenX + (outerWidth - innerWidth) / 2,
    extended: (screen as Screen & { isExtended?: boolean }).isExtended ?? false,
    monitors,
  };
}

const toMonitors = (details: ScreenDetails): Monitor[] =>
  details.screens.map((s, index) => ({ left: s.left, width: s.width, height: s.height, primary: s.isPrimary, label: s.label || `Monitor ${index + 1}` }));

/**
 * Screen facts, re-read on resize, full-screen changes, monitor changes and (as windows can move without an event)
 * once a second. Exact monitors are used only when window-management permission is already granted, or after
 * detectExactly() is accepted.
 */
export function useScreenInfo() {
  const [details, setDetails] = useState<ScreenDetails | null>(null);
  const [info, setInfo] = useState<ScreenInfo>(() => read(null));

  const detectExactly = useCallback(async (): Promise<DetectOutcome> => {
    const getScreenDetails = (window as ScreenAware).getScreenDetails;
    if (!getScreenDetails) return 'unsupported';
    try { setDetails(await getScreenDetails.call(window)); return 'granted'; }
    catch { return 'denied'; }
  }, []);

  useEffect(() => {
    navigator.permissions?.query({ name: 'window-management' as PermissionName })
      .then(status => { if (status.state === 'granted') void detectExactly(); })
      .catch(() => undefined);
  }, [detectExactly]);

  useEffect(() => {
    const update = () => {
      const next = read(details ? toMonitors(details) : null);
      setInfo(current => JSON.stringify(current) === JSON.stringify(next) ? current : next);
    };
    update();
    const timer = setInterval(update, 1000);
    window.addEventListener('resize', update);
    document.addEventListener('fullscreenchange', update);
    details?.addEventListener('screenschange', update);
    return () => {
      clearInterval(timer);
      window.removeEventListener('resize', update);
      document.removeEventListener('fullscreenchange', update);
      details?.removeEventListener('screenschange', update);
    };
  }, [details]);

  return { info, detectExactly };
}

const settingKey = 'shell-layout';

/** Layout: Auto | Classic | Spatial, remembered per browser. */
export function useLayoutSetting() {
  const [setting, setSetting] = useState<LayoutSetting>(() => {
    const saved = localStorage.getItem(settingKey);
    return saved === 'classic' || saved === 'spatial' ? saved : 'auto';
  });
  useEffect(() => { localStorage.setItem(settingKey, setting); }, [setting]);
  return { setting, setSetting };
}
