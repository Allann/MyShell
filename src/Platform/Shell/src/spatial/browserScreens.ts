// Reads the browser's screen facts for the pure layout rules, and keeps them current.
import { useCallback, useEffect, useRef, useState } from 'react';
import { shouldRequestMonitors, type LayoutSetting, type Monitor, type MonitorPermission, type ScreenInfo } from './screens.ts';

type ScreenDetailed = { left: number; top: number; width: number; height: number; isPrimary: boolean; label: string; devicePixelRatio: number };
type ScreenDetails = EventTarget & { screens: ScreenDetailed[] };
type ScreenAware = Window & { getScreenDetails?: () => Promise<ScreenDetails> };

/** Screen facts are applied once they have been unchanged for this long after an event. */
const settleDelay = 500;

function read(monitors: Monitor[] | null): ScreenInfo {
  const border = (outerWidth - innerWidth) / 2;
  return {
    viewport: { width: innerWidth, height: innerHeight },
    screen: { width: screen.width, height: screen.height },
    viewportLeft: screenX + border,
    viewportTop: screenY + outerHeight - innerHeight - border,
    scale: devicePixelRatio,
    extended: (screen as Screen & { isExtended?: boolean }).isExtended ?? false,
    monitors,
  };
}

const toMonitors = (details: ScreenDetails): Monitor[] =>
  details.screens.map((s, index) => ({
    left: s.left, top: s.top, width: s.width, height: s.height, primary: s.isPrimary, label: s.label || `Monitor ${index + 1}`, scale: s.devicePixelRatio || 1,
  }));

const supported = () => typeof (window as ScreenAware).getScreenDetails === 'function';

/**
 * Screen facts, re-read only on events: resize (maximise, restore and Snap included), full-screen changes, returning
 * from hidden, display-scaling changes and, with exact monitors, Chrome's current-screen and screens changes. Nothing
 * is polled; a change applies once the facts have settled. Exact monitors are used when the window-management
 * permission is granted; while it is undecided and the window covers several monitors, the next press inside the
 * shell requests it, and Chrome shows its own prompt. Nothing of the shell's own asks the user.
 */
export function useScreenInfo() {
  const [details, setDetails] = useState<ScreenDetails | null>(null);
  const [permission, setPermission] = useState<MonitorPermission>(() => supported() ? 'prompt' : 'unsupported');
  const [info, setInfo] = useState<ScreenInfo>(() => read(null));
  const requested = useRef(false);

  const loadDetails = useCallback(async () => {
    try { setDetails(await (window as ScreenAware).getScreenDetails!.call(window)); setPermission('granted'); }
    catch { setPermission('denied'); }
  }, []);

  // A granted permission is used without asking, including one granted later in Chrome's site settings.
  useEffect(() => {
    if (!supported()) return;
    let status: PermissionStatus | null = null;
    const follow = () => {
      if (!status) return;
      setPermission(status.state as MonitorPermission);
      if (status.state === 'granted') void loadDetails();
    };
    navigator.permissions?.query({ name: 'window-management' as PermissionName })
      .then(found => { status = found; status.addEventListener('change', follow); follow(); })
      .catch(() => undefined);
    return () => status?.removeEventListener('change', follow);
  }, [loadDetails]);

  // While undecided and covering several monitors: the next press requests exact monitors, once per page.
  useEffect(() => {
    if (requested.current || !shouldRequestMonitors(permission, info)) return;
    const onPress = () => { requested.current = true; void loadDetails(); };
    window.addEventListener('pointerdown', onPress, { capture: true, once: true });
    return () => window.removeEventListener('pointerdown', onPress, { capture: true });
  }, [permission, info, loadDetails]);

  useEffect(() => {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const apply = () => {
      const next = read(details ? toMonitors(details) : null);
      setInfo(current => JSON.stringify(current) === JSON.stringify(next) ? current : next);
    };
    const settle = () => { clearTimeout(timer); timer = setTimeout(apply, settleDelay); };
    const onVisibility = () => { if (!document.hidden) settle(); };
    let scale = matchMedia(`(resolution: ${devicePixelRatio}dppx)`);
    const onScale = () => {
      scale.removeEventListener('change', onScale);
      scale = matchMedia(`(resolution: ${devicePixelRatio}dppx)`);
      scale.addEventListener('change', onScale);
      settle();
    };
    apply();
    scale.addEventListener('change', onScale);
    window.addEventListener('resize', settle);
    document.addEventListener('fullscreenchange', settle);
    document.addEventListener('visibilitychange', onVisibility);
    details?.addEventListener('screenschange', settle);
    details?.addEventListener('currentscreenchange', settle);
    return () => {
      clearTimeout(timer);
      scale.removeEventListener('change', onScale);
      window.removeEventListener('resize', settle);
      document.removeEventListener('fullscreenchange', settle);
      document.removeEventListener('visibilitychange', onVisibility);
      details?.removeEventListener('screenschange', settle);
      details?.removeEventListener('currentscreenchange', settle);
    };
  }, [details]);

  return { info };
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
