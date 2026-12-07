// PROTOTYPE — throwaway. Question: does a browser-hosted spatial workspace feel worth having on an ultrawide,
// and where should widget commands live? Three variants of command placement on the real shell route,
// switchable via ?prototype=spatial&variant=A|B|C. See docs/Concept/prototype-1. No tests by design.
import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type PointerEvent as ReactPointerEvent } from 'react';
import { useRuntime } from '../useRuntime';
import { PresentationBridge, type BridgeHost } from '../presentationBridge';
import { describeOutcome } from '../usePresentationBridge';
import { ShakeDetector, nearerSide, scaleOf, settle, stackSide, tierAt, zonesFor, type Placement, type Point, type Side, type Tier, type Zones } from './layout';
import { spanReport, useScreens } from './screens';
import { fakeItems, runtimeItems, type Command, type Item } from './items';
import { Dock } from './Dock';
import './spatial.css';

const variants = { A: 'Menu bar in the container', B: 'Command bar on every window', C: 'Toolbar on the focused window' } as const;
type Variant = keyof typeof variants;
const variantKeys = Object.keys(variants) as Variant[];
const storageKey = 'PROTOTYPE-spatial-layout (wipe me)';

/** geometry: the zone layout the placements were arranged for; a change re-tidies them. */
type Layout = { placements: Record<string, Placement>; closed: string[]; geometry?: string };
type Drag = { key: string; offset: Point; start: Point; moved: boolean; from: Tier; origin: Point; shake: ShakeDetector };

const windowHost: BridgeHost = {
  subscribe(listener) {
    const handler = (event: MessageEvent) => listener({ origin: event.origin, source: event.source, data: event.data });
    window.addEventListener('message', handler);
    return () => window.removeEventListener('message', handler);
  },
};

function readVariant(): Variant {
  const value = new URLSearchParams(location.search).get('variant');
  return variantKeys.includes(value as Variant) ? value as Variant : 'A';
}

function loadLayout(): Layout {
  try { return JSON.parse(localStorage.getItem(storageKey) ?? '') as Layout; } catch { return { placements: {}, closed: [] }; }
}

export function SpatialPrototype() {
  const { snapshot, connectionError } = useRuntime();
  const fakes = useMemo(fakeItems, []);
  const items = useMemo(() => [...runtimeItems(snapshot), ...fakes], [snapshot, fakes]);
  const byKey = useMemo(() => new Map(items.map(item => [item.key, item])), [items]);
  const [variant, setVariant] = useState<Variant>(readVariant);
  const [layout, setLayout] = useState<Layout>(loadLayout);
  const [focused, setFocused] = useState<string | null>(null);
  const [dragging, setDragging] = useState<string | null>(null);
  const [developer, setDeveloper] = useState(false);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState<string | null>(null);
  const [size, setSize] = useState({ w: innerWidth, h: innerHeight });
  const screens = useScreens();
  const zones = useMemo<Zones>(() => zonesFor(size.w, size.h, screens.segments), [size, screens.segments]);
  const geometry = `${zones.segments.length}:${Math.round(zones.focusLeft / 100)}:${Math.round(zones.focusRight / 100)}:${Math.round(zones.width / 100)}`;
  const fps = useFps();
  const desktop = useRef<HTMLDivElement>(null);
  const drag = useRef<Drag | null>(null);
  const zCounter = useRef(Math.max(10, ...Object.values(layout.placements).map(placement => placement.z)));
  const bridges = useRef(new Map<string, PresentationBridge>());

  // Desktop size decides the zones.
  useEffect(() => {
    const element = desktop.current!;
    const observer = new ResizeObserver(() => setSize({ w: element.clientWidth, h: element.clientHeight }));
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  // Newly seen items start stacked in the side bands, alternating sides; the first real widget view is centred
  // while nothing is in focus. Closed ones stay closed until reopened from the dock.
  useEffect(() => {
    const missing = items.filter(item => !layout.placements[item.key]);
    if (!missing.length) return;
    setLayout(current => {
      const placements = { ...current.placements };
      const centred = (item: Item) => ({ x: (zones.focusLeft + zones.focusRight - item.size.w) / 2, y: zones.top + 30 });
      let count = Object.keys(placements).length;
      for (const item of missing) {
        const restore = centred(item);
        placements[item.key] = { ...restore, tier: 'side', side: nearerSide(count++ % 2 ? Infinity : -Infinity, zones), z: ++zCounter.current, restore };
      }
      const focusFree = !Object.values(placements).some(placement => placement.tier === 'focus');
      const first = missing.find(item => !item.fake);
      if (focusFree && first) placements[first.key] = { ...placements[first.key], ...centred(first), tier: 'focus' };
      for (const side of ['left', 'right'] as const) {
        // Only sides that received a new window are re-tidied.
        if (!missing.some(item => placements[item.key].tier === 'side' && placements[item.key].side === side)) continue;
        const onSide = Object.entries(placements)
          .filter(([key, placement]) => placement.tier === 'side' && placement.side === side && byKey.has(key) && !current.closed.includes(key))
          .sort(([, a], [, b]) => a.y - b.y)
          .map(([key]) => ({ key, ...byKey.get(key)!.size }));
        for (const [key, position] of Object.entries(stackSide(onSide, side, zones))) placements[key] = { ...placements[key], ...position };
      }
      return { ...current, placements, geometry };
    });
  }, [items, byKey, layout.placements, zones, geometry]);

  useEffect(() => { localStorage.setItem(storageKey, JSON.stringify(layout)); }, [layout]);

  // A window opened by "Span screens" reports what size the browser allowed.
  useEffect(() => { void spanReport()?.then(setMessage); }, []);

  // When the zones change (window resized, moved across monitors, or a different setup), keep every window's tier
  // but move it into the zone as it now is: focus windows inside the focus area, side windows re-stacked.
  useEffect(() => {
    if (layout.geometry === geometry) return;
    setLayout(current => {
      const placements = { ...current.placements };
      for (const [key, placement] of Object.entries(placements)) {
        const item = byKey.get(key);
        if (!item) continue;
        const side = placement.tier === 'focus' ? placement.side : nearerSide(placement.side === 'left' ? -Infinity : Infinity, zones);
        const moved = { ...placement, side };
        placements[key] = placement.tier === 'focus'
          ? settle({ ...moved, x: Math.min(Math.max(moved.x, zones.focusLeft), zones.focusRight - item.size.w) }, item.size, zones)
          : moved;
        if (placement.tier !== 'icon') placements[key].restore = { x: (zones.focusLeft + zones.focusRight - item.size.w) / 2, y: placement.restore.y };
      }
      for (const side of ['left', 'right'] as const) {
        const onSide = Object.entries(placements)
          .filter(([key, placement]) => placement.tier === 'side' && placement.side === side && byKey.has(key))
          .sort(([, a], [, b]) => a.y - b.y)
          .map(([key]) => ({ key, ...byKey.get(key)!.size }));
        for (const [key, position] of Object.entries(stackSide(onSide, side, zones))) placements[key] = { ...placements[key], ...position };
      }
      return { ...current, placements, geometry };
    });
  }, [geometry, layout.geometry, byKey, zones]);

  const raise = useCallback((key: string) => {
    setFocused(key);
    setLayout(current => current.placements[key]
      ? { ...current, placements: { ...current.placements, [key]: { ...current.placements[key], z: ++zCounter.current } } }
      : current);
  }, []);

  // A click inside a cross-origin frame is invisible to the shell, but focus moving into the frame is not.
  useEffect(() => {
    const onBlur = () => setTimeout(() => {
      const element = document.activeElement;
      if (element instanceof HTMLIFrameElement && element.dataset.key) raise(element.dataset.key);
    });
    window.addEventListener('blur', onBlur);
    return () => window.removeEventListener('blur', onBlur);
  }, [raise]);

  // ← → cycle variants, as the prototype switcher; ignored while typing.
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      const target = event.target as HTMLElement;
      if (target.closest('input, textarea, [contenteditable]') || (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight')) return;
      cycle(event.key === 'ArrowRight' ? 1 : -1);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  });

  function cycle(step: number) {
    const next = variantKeys[(variantKeys.indexOf(variant) + step + variantKeys.length) % variantKeys.length];
    const url = new URL(location.href);
    url.searchParams.set('variant', next);
    history.replaceState(null, '', url);
    setVariant(next);
  }

  function bridgeFor(key: string) {
    let bridge = bridges.current.get(key);
    if (!bridge) { bridge = new PresentationBridge(windowHost); bridges.current.set(key, bridge); }
    return bridge;
  }

  function frameLoaded(item: Item, element: HTMLIFrameElement) {
    const target = element.contentWindow;
    if (item.frame && target) bridgeFor(item.key).bind({ target, origin: item.frame.origin, commands: item.commands.map(command => command.id) });
  }

  async function run(key: string, command: string) {
    setMessage(''); setBusy(key);
    try {
      const text = describeOutcome(await bridgeFor(key).execute(command));
      if (text) setMessage(text);
    } finally { setBusy(null); }
  }

  function close(key: string) {
    bridges.current.get(key)?.dispose();
    bridges.current.delete(key);
    setLayout(current => ({ ...current, closed: [...current.closed, key] }));
    if (focused === key) setFocused(null);
  }

  function bringToFocus(key: string) {
    setLayout(current => {
      const placement = current.placements[key];
      if (!placement) return current;
      return {
        closed: current.closed.filter(closed => closed !== key),
        placements: { ...current.placements, [key]: { ...placement, ...(placement.tier === 'focus' ? {} : placement.restore), tier: 'focus', z: ++zCounter.current } },
      };
    });
    setFocused(key);
  }

  // Shake: every other window in the focus area moves to its nearer side; each side is tidied into columns.
  function shake(except: string) {
    setLayout(current => {
      const placements = { ...current.placements };
      for (const [key, placement] of Object.entries(placements)) {
        const item = byKey.get(key);
        if (key === except || !item || current.closed.includes(key) || placement.tier !== 'focus') continue;
        const side: Side = nearerSide(placement.x + item.size.w / 2, zones);
        placements[key] = { ...placement, tier: 'side', side, restore: { x: placement.x, y: placement.y } };
      }
      for (const side of ['left', 'right'] as const) {
        const onSide = Object.entries(placements)
          .filter(([key, placement]) => key !== except && placement.tier === 'side' && placement.side === side && byKey.has(key) && !current.closed.includes(key))
          .sort(([, a], [, b]) => a.y - b.y)
          .map(([key]) => ({ key, ...byKey.get(key)!.size }));
        for (const [key, position] of Object.entries(stackSide(onSide, side, zones))) placements[key] = { ...placements[key], ...position };
      }
      return { ...current, placements };
    });
  }

  function startDrag(key: string, event: ReactPointerEvent) {
    if (event.button !== 0) return;
    const placement = layout.placements[key];
    const bounds = desktop.current!.getBoundingClientRect();
    const pointer = { x: event.clientX - bounds.left, y: event.clientY - bounds.top };
    const offset = placement.tier === 'icon' ? { x: 36, y: 36 } : { x: pointer.x - placement.x, y: pointer.y - placement.y };
    drag.current = { key, offset, start: pointer, moved: false, from: placement.tier, origin: { x: placement.x, y: placement.y }, shake: new ShakeDetector() };
    raise(key);
    event.preventDefault();

    const move = (moveEvent: PointerEvent) => {
      const state = drag.current!;
      const at = { x: moveEvent.clientX - bounds.left, y: moveEvent.clientY - bounds.top };
      if (!state.moved && Math.hypot(at.x - state.start.x, at.y - state.start.y) < 5) return;
      if (!state.moved) { state.moved = true; setDragging(key); }
      if (state.shake.add(at.x, moveEvent.timeStamp)) shake(key);
      const { tier, side } = tierAt(at.x, zones);
      setLayout(current => {
        const placement = current.placements[key];
        if (tier !== placement.tier) {
          const size = byKey.get(key)!.size;
          // Keep the grab point under the pointer when the window changes scale at a threshold.
          if (tier === 'icon') state.offset = { x: 36, y: 36 };
          else if (placement.tier === 'icon') state.offset = { x: size.w * scaleOf(tier) / 2, y: 14 * scaleOf(tier) };
          else { const ratio = scaleOf(tier) / scaleOf(placement.tier); state.offset = { x: state.offset.x * ratio, y: state.offset.y * ratio }; }
        }
        const restore = state.from === 'focus' ? state.origin : placement.restore;
        const position = { x: at.x - state.offset.x, y: Math.max(zones.top, at.y - state.offset.y) };
        return { ...current, placements: { ...current.placements, [key]: { ...placement, ...position, tier, side, restore } } };
      });
    };
    const up = () => {
      window.removeEventListener('pointermove', move);
      window.removeEventListener('pointerup', up);
      const state = drag.current!;
      drag.current = null;
      setDragging(null);
      if (!state.moved && state.from === 'icon') { bringToFocus(key); return; }
      // Drops are nudged inside their zone, so no window straddles the focus edge or a monitor bezel.
      setLayout(current => {
        const placement = settle(current.placements[key], byKey.get(key)!.size, zones);
        const restore = placement.tier === 'focus' ? { x: placement.x, y: placement.y } : placement.restore;
        return { ...current, placements: { ...current.placements, [key]: { ...placement, restore } } };
      });
    };
    window.addEventListener('pointermove', move);
    window.addEventListener('pointerup', up);
  }

  const open = items.filter(item => layout.placements[item.key] && !layout.closed.includes(item.key));
  const focusedItem = focused && open.some(item => item.key === focused) ? byKey.get(focused)! : null;
  const focusedPlacement = focusedItem ? layout.placements[focusedItem.key] : null;
  const visible = (commands: Command[]) => commands.filter(command => developer || !command.developerOnly);
  const commandBar = (item: Item, className: string) => {
    const commands = visible(item.commands);
    if (!commands.length) return null;
    const enabled = item.state === 'ready' && busy !== item.key;
    return <div className={className}>{commands.map(command =>
      <button key={command.id} className={command.developerOnly ? 'developer' : undefined} disabled={!enabled}
        onPointerDown={event => event.stopPropagation()} onClick={() => void run(item.key, command.id)}>{command.title}</button>)}</div>;
  };
  const icons = (side: Side) => open
    .filter(item => layout.placements[item.key].tier === 'icon' && layout.placements[item.key].side === side && dragging !== item.key)
    .sort((a, b) => layout.placements[a.key].restore.y - layout.placements[b.key].restore.y);

  return <div className={`sp variant-${variant}`}>
    <div ref={desktop} className={`sp-desktop${dragging ? ' dragging' : ''}`}
      style={{ ['--icon-left' as string]: `${zones.iconLeft}px`, ['--icon-right' as string]: `${zones.iconRight}px`, ['--focus-left' as string]: `${zones.focusLeft}px`, ['--focus-right' as string]: `${zones.width - zones.focusRight}px` }}>
      {zones.focusLeft > zones.iconLeft && <div className="sp-zone sp-zone-left" />}
      {zones.focusRight < zones.width - zones.iconRight && <div className="sp-zone sp-zone-right" />}
      {zones.segments.map((segment, index) => <div key={index} className={`sp-monitor${segment.left === zones.focusLeft ? ' focus' : ''}`} style={{ left: segment.left, width: segment.right - segment.left }}>
        <span>{segment.label}</span></div>)}

      <div className="sp-menubar">
        <b>MyShell</b>
        {variant === 'A' && focusedItem && <>
          <span className="sp-menu-title">{focusedItem.glyph} {focusedItem.title}</span>
          {commandBar(focusedItem, 'sp-menu-commands')}
        </>}
        {variant === 'A' && !focusedItem && <span className="sp-muted">Click a window to see its commands here</span>}
        <span className="sp-spacer" />
        <span className="sp-muted" title="Monitors this window covers">{screenStatus(screens.source, zones.segments.length, screens.screenCount)}</span>
        {screens.source !== 'simulated' && <button onClick={() => void screens.detect()}>Detect screens</button>}
        {screens.source === 'detected' && screens.screenCount > 1 && <button onClick={() => void screens.span().then(text => text && setMessage(text))}>Span screens (experimental)</button>}
        <label><input type="checkbox" checked={developer} onChange={event => setDeveloper(event.target.checked)} /> Developer commands</label>
        <span className="sp-muted">{open.filter(item => item.frame).length} live frames · {fps} fps</span>
        <button onClick={() => { localStorage.removeItem(storageKey); setLayout({ placements: {}, closed: [] }); }}>Reset layout</button>
      </div>

      {open.map(item => {
        const placement = layout.placements[item.key];
        const iconDrag = placement.tier === 'icon' && dragging === item.key;
        return <div key={item.key}>
          <div className={`sp-window tier-${placement.tier}${focused === item.key ? ' focused' : ''}`}
            onPointerDownCapture={() => raise(item.key)}
            style={{ left: placement.x, top: placement.y, width: item.size.w, height: item.size.h, zIndex: placement.z, transform: `scale(${scaleOf(placement.tier) || 1})` }}>
            <div className="sp-title" onPointerDown={event => startDrag(item.key, event)} onDoubleClick={() => bringToFocus(item.key)}>
              <button className="sp-close" aria-label={`Close ${item.title}`} onPointerDown={event => event.stopPropagation()} onClick={() => close(item.key)} />
              <span>{item.glyph} {item.title}</span><small>{item.owner}{item.fake ? '' : ` · ${item.state}`}</small>
            </div>
            {variant === 'B' && commandBar(item, 'sp-window-commands')}
            <div className="sp-body">
              {item.frame
                ? <iframe data-key={item.key} title={item.title} sandbox="allow-scripts allow-same-origin"
                  {...(item.frame.kind === 'url' ? { src: item.frame.src } : { srcDoc: item.frame.html })}
                  onLoad={event => frameLoaded(item, event.currentTarget)} />
                : <div className="sp-unavailable"><h2>Unavailable</h2><p>This widget will return when it is ready.</p></div>}
            </div>
          </div>
          {iconDrag && <Icon item={item} style={{ left: placement.x, top: placement.y }} dragging onPointerDown={() => undefined} onCompact={() => undefined} />}
        </div>;
      })}

      {(['left', 'right'] as const).map(side => <div key={side} className={`sp-icons sp-icons-${side}`}>
        {icons(side).map(item => <Icon key={item.key} item={item} onPointerDown={event => startDrag(item.key, event)}
          onCompact={() => item.compact && void run(item.key, item.compact.commandId)} />)}
      </div>)}

      {variant === 'C' && focusedItem && focusedPlacement && focusedPlacement.tier !== 'icon' && (() => {
        const scale = scaleOf(focusedPlacement.tier);
        const above = focusedPlacement.y - 46 > zones.top;
        return <div className="sp-floating" style={{ left: focusedPlacement.x, top: above ? focusedPlacement.y - 46 : focusedPlacement.y + focusedItem.size.h * scale + 8 }}>
          {commandBar(focusedItem, 'sp-floating-commands') ?? <span className="sp-muted">No commands</span>}
        </div>;
      })()}

      <Dock items={items} isOpen={key => open.some(item => item.key === key)}
        recency={key => layout.placements[key]?.z ?? 0}
        describe={key => {
          const placement = layout.placements[key];
          if (!placement || layout.closed.includes(key)) return 'Closed';
          return placement.tier === 'focus' ? 'Centre' : placement.tier === 'side' ? `${placement.side === 'left' ? 'Left' : 'Right'} side` : `${placement.side === 'left' ? 'Left' : 'Right'} edge icon`;
        }}
        onOpen={bringToFocus} />

      {(message || connectionError) && <p role="alert" className="sp-toast" onClick={() => setMessage('')}>{message || connectionError}</p>}
    </div>

    <div className="sp-switcher" aria-label="Prototype variant switcher">
      <button onClick={() => cycle(-1)} aria-label="Previous variant">◀</button>
      <span>PROTOTYPE · {variant} — {variants[variant]}</span>
      <button onClick={() => cycle(1)} aria-label="Next variant">▶</button>
    </div>
  </div>;
}

function screenStatus(source: string, covered: number, total: number) {
  switch (source) {
    case 'simulated': return `${covered} screens (simulated)`;
    case 'detected': return covered > 1 ? `Spanning ${covered} of ${total} screens` : `1 of ${total} screens`;
    case 'unsupported': return 'Screen detection not supported here';
    case 'denied': return 'Screen detection not allowed';
    default: return 'Single screen';
  }
}

function Icon({ item, style, dragging, onPointerDown, onCompact }: {
  item: Item; style?: CSSProperties; dragging?: boolean;
  onPointerDown: (event: ReactPointerEvent) => void; onCompact: () => void;
}) {
  return <div className={`sp-icon${dragging ? ' dragging' : ''}`} style={style} onPointerDown={onPointerDown} title={`${item.title} — click to restore, drag to move`}>
    <span className="sp-icon-glyph">{item.glyph}</span>
    <small>{item.title}</small>
    {item.compact && <button className="sp-compact" onPointerDown={event => event.stopPropagation()} onClick={onCompact}
      aria-label={`${item.title}: play or pause`}>{item.compact.label}</button>}
  </div>;
}

/** Frames per second from requestAnimationFrame, to judge drag smoothness with many live frames. */
function useFps() {
  const [fps, setFps] = useState(0);
  useEffect(() => {
    let frames = 0, last = performance.now(), handle = 0;
    const tick = (now: number) => {
      frames++;
      if (now - last >= 500) { setFps(Math.round(frames * 1000 / (now - last))); frames = 0; last = now; }
      handle = requestAnimationFrame(tick);
    };
    handle = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(handle);
  }, []);
  return fps;
}
