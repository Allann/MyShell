// The spatial workspace layout: a work area, logarithmic side bands and edge icon strips, one window per widget
// view, a menu bar for the focused window's commands and a dock with one icon per widget.
import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type PointerEvent as ReactPointerEvent } from 'react';
import type { Snapshot, Widget } from '../contracts';
import { DevTools } from '../DevTools';
import { Inspector } from '../Inspector';
import type { PresentationBridge } from '../presentationBridge';
import { describeOutcome } from '../usePresentationBridge';
import { enablement, navigation, openView, visibleCommands, type Selection } from '../workspace';
import type { Session } from '../runtime';
import { SignedInAs } from '../SignedInAs';
import type { useDevTools } from '../useDevTools';
import {
  arrange, beginDrag, bringToCentre, close, dockActivate, dockGroups, dragTo, drop, minimise, pickView, raise, resize,
  resizeRect, refit, shake, titleDoubleClick, toggleMaximise, unmaximiseForDrag, viewState,
  type Arrangement, type DockGroup, type Rect, type ResizeHandle, type WindowState,
} from './arrangement.ts';
import { coveredMonitors, setupKey, type LayoutSetting, type ScreenInfo } from './screens.ts';
import { isKnownSetup, loadSetup, saveSetup, type SavedSetup } from './setups.ts';
import { ShakeDetector, zonesFor, type Point, type Side } from './zones.ts';
import { Dock } from './Dock.tsx';
import { LayoutSelect } from './LayoutSelect.tsx';
import { SpatialWindow } from './SpatialWindow.tsx';
import './spatial.css';


type Props = {
  snapshot: Snapshot;
  widgets: Widget[];
  connectionError: string;
  session: Session | null;
  onSignOut: () => void;
  tools: ReturnType<typeof useDevTools>;
  info: ScreenInfo;
  setting: LayoutSetting;
  onSetting: (setting: LayoutSetting) => void;
  selected: Selection | null;
  onSelect: (selection: Selection) => void;
};

type Drag = { window: WindowState; grab: Point; start: Point; moved: boolean; shake: ShakeDetector };

type Stored = SavedSetup & { setup: string };

const visible = (window: WindowState | undefined) => !!window && !window.closed && window.minimised === null;

export function SpatialWorkspace({ snapshot, widgets, connectionError, session, onSignOut, tools, info, setting, onSetting, selected, onSelect }: Props) {
  const entries = useMemo(() => navigation(widgets), [widgets]);
  const keyList = entries.map(entry => entry.key).join('\n');
  const segments = useMemo(() => coveredMonitors(info), [info]);
  const zones = useMemo(() => zonesFor(info.viewport.width, info.viewport.height, segments), [info.viewport.width, info.viewport.height, segments]);
  const zonesJson = JSON.stringify(zones);
  const setup = useMemo(() => setupKey(info), [info]);
  const [stored, setStored] = useState<Stored>(() => ({ setup, ...loadSetup(localStorage, setup) }));
  // Another display setup has its own windows. When exact monitors first replace the estimate, a setup not seen before
  // keeps the windows in use, so the press that asked for exact monitors does not close them.
  if (stored.setup !== setup) {
    const carry = stored.setup.startsWith('estimate:') && setup.startsWith('exact:') && !isKnownSetup(localStorage, setup);
    setStored(carry ? { ...stored, setup } : { setup, ...loadSetup(localStorage, setup) });
  }
  const arrangement = stored.arrangement;
  const setArrangement = useCallback((change: Arrangement | ((current: Arrangement) => Arrangement)) =>
    setStored(current => ({ ...current, arrangement: typeof change === 'function' ? change(current.arrangement) : change })), []);
  const [dragging, setDragging] = useState<string | null>(null);
  const [pressed, setPressed] = useState(false);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState<string | null>(null);
  const [frames, setFrames] = useState<Record<string, string | null>>({});
  const bridges = useRef(new Map<string, PresentationBridge>());

  // Views that exist decide the windows; a view without a saved place starts closed. Wait for the first snapshot.
  useEffect(() => {
    if (!snapshot.revision) return;
    setArrangement(current => arrange(current, keyList ? keyList.split('\n') : [], zones));
  }, [snapshot.revision, keyList, zones, setup, setArrangement]);

  // Changed zones within a setup (resized window, other monitors covered): saved places are refitted.
  useEffect(() => {
    setStored(current => {
      if (current.setup !== setup || (current.zones && JSON.stringify(current.zones) === zonesJson)) return current;
      return { ...current, zones, arrangement: current.zones ? refit(current.arrangement, current.zones, zones) : current.arrangement };
    });
  }, [setup, zonesJson, zones]);

  // Saved on every window and view change, with the zones they were laid out in.
  useEffect(() => { if (stored.zones) saveSetup(localStorage, stored.setup, stored.arrangement, stored.zones); }, [stored]);

  const update = useCallback((change: (current: Arrangement) => Arrangement) => setArrangement(change), []);
  const selectKey = useCallback((key: string) => {
    const entry = entries.find(candidate => candidate.key === key);
    if (entry) onSelect(entry.selection);
  }, [entries, onSelect]);
  const focus = useCallback((key: string) => { update(current => raise(current, key)); selectKey(key); }, [update, selectKey]);

  // A click inside a cross-origin frame is invisible to the shell, but focus moving into the frame is not.
  useEffect(() => {
    const onBlur = () => setTimeout(() => {
      const element = document.activeElement;
      if (element instanceof HTMLIFrameElement && element.dataset.key) focus(element.dataset.key);
    });
    window.addEventListener('blur', onBlur);
    return () => window.removeEventListener('blur', onBlur);
  }, [focus]);

  const onBridge = useCallback((key: string, bridge: PresentationBridge | null, loadedFrame: string | null) => {
    if (bridge) bridges.current.set(key, bridge); else bridges.current.delete(key);
    setFrames(current => current[key] === loadedFrame ? current : { ...current, [key]: loadedFrame });
  }, []);

  const shown = entries.filter(entry => arrangement.windows[entry.key] && !arrangement.windows[entry.key].closed);
  const selectedKey = selected ? `${selected.widget}/${selected.view}` : null;
  const focusedKey = selectedKey && visible(arrangement.windows[selectedKey]) ? selectedKey
    : shown.filter(entry => visible(arrangement.windows[entry.key])).sort((a, b) => arrangement.windows[b.key].z - arrangement.windows[a.key].z)[0]?.key ?? null;
  const focusedEntry = entries.find(entry => entry.key === focusedKey) ?? null;

  const pointerAt = (event: { clientX: number; clientY: number }): Point => ({ x: event.clientX, y: event.clientY });

  /** Follows the pointer until it is released. Frames ignore the pointer meanwhile, or they would swallow the moves. */
  function track(onMove: (event: PointerEvent) => void, onUp: () => void) {
    setPressed(true);
    const up = () => {
      setPressed(false);
      globalThis.removeEventListener('pointermove', onMove);
      globalThis.removeEventListener('pointerup', up);
      onUp();
    };
    globalThis.addEventListener('pointermove', onMove);
    globalThis.addEventListener('pointerup', up);
  }

  function startDrag(key: string, event: ReactPointerEvent) {
    if (event.button !== 0) return;
    const window = beginDrag(arrangement.windows[key]);
    const pointer = pointerAt(event);
    const state: Drag = { window, grab: { x: pointer.x - window.x, y: pointer.y - window.y }, start: pointer, moved: false, shake: new ShakeDetector() };
    event.preventDefault();
    track(moveEvent => {
      const at = pointerAt(moveEvent);
      if (!state.moved && Math.hypot(at.x - state.start.x, at.y - state.start.y) < 5) return;
      if (!state.moved) {
        state.moved = true;
        setDragging(key);
        if (state.window.maximised) {
          state.window = unmaximiseForDrag(state.window, state.start);
          state.grab = { x: state.start.x - state.window.x, y: state.start.y - state.window.y };
        }
      }
      if (state.shake.add(at.x, moveEvent.timeStamp)) update(current => shake(current, key, zones));
      const next = dragTo(state.window, at, state.grab, zones);
      state.window = next.window; state.grab = next.grab;
      update(current => ({ ...current, windows: { ...current.windows, [key]: next.window } }));
    }, () => {
      setDragging(null);
      if (!state.moved) { if (state.window.tier === 'icon') update(current => bringToCentre(current, key, zones)); return; }
      const dropped = drop(state.window, zones);
      update(current => ({ ...current, windows: { ...current.windows, [key]: dropped } }));
    });
  }

  function startResize(key: string, handle: ResizeHandle, event: ReactPointerEvent) {
    if (event.button !== 0) return;
    const window = arrangement.windows[key];
    const start: Rect = { x: window.x, y: window.y, w: window.w, h: window.h };
    const from = pointerAt(event);
    event.preventDefault();
    setDragging(key);
    track(moveEvent => {
      const at = pointerAt(moveEvent);
      const rect = resizeRect(start, handle, at.x - from.x, at.y - from.y, zones);
      update(current => resize(current, key, rect));
    }, () => setDragging(null));
  }

  async function run(key: string, command: string) {
    const bridge = bridges.current.get(key);
    if (!bridge) return;
    setMessage(''); setBusy(key);
    try { setMessage(describeOutcome(await bridge.execute(command))); }
    finally { setBusy(null); }
  }

  const groups = dockGroups(entries.map(entry => ({ key: entry.key, widget: entry.widget.id, widgetTitle: entry.widget.title })), arrangement);
  const activate = (group: DockGroup) => {
    const result = dockActivate(arrangement, group.keys, zones);
    setArrangement(result.arrangement);
    selectKey(result.key);
  };
  const pick = (key: string) => { update(current => pickView(current, key, zones)); selectKey(key); };

  const icons = (side: Side) => shown
    .filter(entry => { const w = arrangement.windows[entry.key]; return w.tier === 'icon' && w.side === side && w.minimised === null && dragging !== entry.key; })
    .sort((a, b) => arrangement.windows[a.key].restore.y - arrangement.windows[b.key].restore.y);
  const draggedIcon = dragging && arrangement.windows[dragging]?.tier === 'icon' ? entries.find(entry => entry.key === dragging) : null;

  const focusedOpen = focusedEntry ? openView(widgets, focusedEntry.selection) : null;
  const focusedCommands = focusedEntry ? visibleCommands(focusedEntry.view, tools.open) : [];
  const commandsEnabled = focusedEntry && focusedOpen ? enablement('command', {
    widgetState: focusedOpen.widget.state,
    frameLoaded: !!focusedOpen.frame && frames[focusedEntry.key] === focusedOpen.frame.key,
    busy: busy === focusedEntry.key,
  }) : false;

  // Icon strips lie on the outer monitors; page area beyond them is off-screen.
  const outerLeft = zones.monitors[0].left, outerRight = zones.width - zones.monitors[zones.monitors.length - 1].right;
  const strips = { left: { left: outerLeft, width: zones.iconLeft - outerLeft }, right: { right: outerRight, width: zones.iconRight - outerRight } };

  const variables = {
    '--focus-left': `${zones.focusLeft}px`, '--focus-width': `${zones.focusRight - zones.focusLeft}px`,
    '--icon-left': `${zones.iconLeft}px`, '--icon-right': `${zones.iconRight}px`, '--top': `${zones.top}px`, '--bottom': `${zones.height - zones.bottom}px`,
  } as CSSProperties;

  return <main aria-label="Spatial workspace" className={`spatial${dragging ? ' dragging' : ''}${pressed ? ' pressed' : ''}`} style={variables}>
    {zones.focusLeft > zones.iconLeft && <div className="sw-band sw-band-left" style={{ left: zones.iconLeft, width: zones.focusLeft - zones.iconLeft }} />}
    {zones.focusRight < zones.width - zones.iconRight && <div className="sw-band sw-band-right" style={{ left: zones.focusRight, width: zones.width - zones.iconRight - zones.focusRight }} />}
    {segments.length > 1 && segments.map(segment => <span key={segment.left} className="sw-monitor-label" style={{ left: segment.left + 12 }}>{segment.label}</span>)}
    {zones.bezels.map(x => <div key={x} className="sw-bezel" style={{ left: x - 4 }} />)}

    <div role="toolbar" aria-label="Menu bar" className="sw-menubar">
      <b>MyShell</b>
      {focusedEntry ? <>
        <span className="sw-menu-title">{focusedEntry.view.title}</span>
        <span className="sw-menu-commands">{focusedCommands.map(command => <span className="contribution" key={command.id}>
          <button disabled={!commandsEnabled} className={command.developerOnly ? 'developer' : undefined} onClick={() => void run(focusedEntry.key, command.id)}>{command.title}</button>
          {tools.open && <Inspector widget={focusedEntry.widget} contribution={command} kind="command" />}
        </span>)}</span>
      </> : <span className="sw-muted">Open a widget from the dock</span>}
      <span className="sw-spacer" />
      <span className="sw-muted">{segments.length > 1 ? `${segments.length} monitors${info.monitors ? '' : ' (estimated)'}` : 'One display'}</span>
      <SignedInAs session={session} className="sw-muted" onSignOut={onSignOut} />
      <LayoutSelect setting={setting} onChange={onSetting} />
      {tools.allowed && <button aria-pressed={tools.open} onClick={tools.toggle}>Developer tools</button>}
    </div>

    {shown.map(entry => {
      const open = openView(widgets, entry.selection);
      if (!open) return null;
      return <SpatialWindow key={entry.key} windowKey={entry.key} open={open} state={arrangement.windows[entry.key]} focused={focusedKey === entry.key} inspecting={tools.open}
        onBridge={onBridge} onRaise={() => focus(entry.key)}
        onTitlePointerDown={event => startDrag(entry.key, event)}
        onTitleDoubleClick={() => update(current => titleDoubleClick(current, entry.key, zones))}
        onResizeStart={(handle, event) => startResize(entry.key, handle, event)}
        onMinimise={() => update(current => minimise(current, entry.key))}
        onMaximise={() => update(current => toggleMaximise(current, entry.key, zones))}
        onClose={() => update(current => close(current, entry.key))} />;
    })}

    {(['left', 'right'] as const).map(side => strips[side].width > 0 &&
      <div key={side} className={`sw-icons sw-icons-${side}`} style={strips[side]}>
        {icons(side).map(entry => <button key={entry.key} className="sw-icon" aria-label={`${entry.view.title} edge icon`}
          title={`${entry.view.title}: click to restore, drag to move`} onPointerDown={event => { focus(entry.key); startDrag(entry.key, event); }}>
          <span aria-hidden="true">{entry.view.title.slice(0, 1)}</span><small aria-hidden="true">{entry.view.title}</small>
        </button>)}
      </div>)}
    {draggedIcon && <div className="sw-icon dragging" style={{ left: arrangement.windows[draggedIcon.key].x, top: arrangement.windows[draggedIcon.key].y }}>
      <span>{draggedIcon.view.title.slice(0, 1)}</span><small>{draggedIcon.view.title}</small>
    </div>}

    <Dock groups={groups} onActivate={activate} onPick={pick}
      titleOf={key => entries.find(entry => entry.key === key)?.view.title ?? key}
      stateOf={key => arrangement.windows[key] ? viewState(arrangement.windows[key]) : 'closed'} />

    {tools.open && <div className={tools.container ? undefined : 'sw-tools'}>
      <DevTools snapshot={snapshot} container={tools.container} popOut={tools.popOut} dock={tools.dock} />
    </div>}
    {(message || connectionError) && <p role="alert" className="sw-toast" onClick={() => setMessage('')}>{message || connectionError}</p>}
  </main>;
}
