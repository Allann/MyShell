// One widget view's window: title bar with window buttons, resize handles, and the live frame with its own bridge.
import { useEffect, useState, type CSSProperties, type PointerEvent as ReactPointerEvent } from 'react';
import { Inspector } from '../Inspector';
import type { PresentationBridge } from '../presentationBridge';
import { usePresentationBridge } from '../usePresentationBridge';
import { visibleCommands, type OpenView } from '../workspace';
import { viewState, type ResizeHandle, type WindowState } from './arrangement.ts';

const handles: ResizeHandle[] = ['n', 's', 'e', 'w', 'ne', 'nw', 'se', 'sw'];

type Props = {
  windowKey: string;
  open: OpenView;
  state: WindowState;
  focused: boolean;
  inspecting: boolean;
  onBridge: (key: string, bridge: PresentationBridge | null, loadedFrame: string | null) => void;
  onRaise: () => void;
  onTitlePointerDown: (event: ReactPointerEvent) => void;
  onTitleDoubleClick: () => void;
  onResizeStart: (handle: ResizeHandle, event: ReactPointerEvent) => void;
  onMinimise: () => void;
  onMaximise: () => void;
  onClose: () => void;
};

export function SpatialWindow({ windowKey, open, state, focused, inspecting, onBridge, onRaise, onTitlePointerDown, onTitleDoubleClick, onResizeStart, onMinimise, onMaximise, onClose }: Props) {
  const { widget, view, frame } = open;
  const [element, setElement] = useState<HTMLIFrameElement | null>(null);
  const [loadedFrame, setLoadedFrame] = useState<string | null>(null);
  const frameLoaded = frame !== null && loadedFrame === frame.key;
  const commands = visibleCommands(view, inspecting);
  const bridge = usePresentationBridge(element, widget.origin, commands.map(command => command.id), frameLoaded);
  useEffect(() => onBridge(windowKey, bridge, frameLoaded ? frame.key : null), [onBridge, windowKey, bridge, frameLoaded, frame]);
  useEffect(() => () => onBridge(windowKey, null, null), [onBridge, windowKey]);

  const hidden = state.tier === 'icon' || state.minimised !== null;
  const style: CSSProperties = { left: state.x, top: state.y, width: state.w, height: state.h, zIndex: state.z, transform: `scale(${state.scale})` };
  const resizable = state.tier === 'focus' && !state.maximised;
  const stop = (event: ReactPointerEvent) => event.stopPropagation();

  return <section aria-label={`${view.title} window`} data-state={viewState(state)} style={style}
    className={`sw-window tier-${state.tier}${focused ? ' focused' : ''}${hidden ? ' hidden' : ''}`} onPointerDownCapture={onRaise}>
    <div className="sw-title" onPointerDown={onTitlePointerDown} onDoubleClick={onTitleDoubleClick}>
      <h2>{view.title}</h2>
      {inspecting && <span onPointerDown={stop}><Inspector widget={widget} contribution={view} kind="view" /></span>}
      <small>{widget.title}{widget.state === 'ready' ? '' : ` · ${widget.state}`}</small>
      <span className="sw-buttons" onPointerDown={stop} onDoubleClick={event => event.stopPropagation()}>
        <button aria-label={`Minimise ${view.title}`} onClick={onMinimise}>–</button>
        <button aria-label={`${state.maximised ? 'Restore' : 'Maximise'} ${view.title}`} onClick={onMaximise}>{state.maximised ? '❐' : '□'}</button>
        <button className="sw-close" aria-label={`Close ${view.title}`} onClick={onClose}>×</button>
      </span>
    </div>
    <div className="sw-body">
      {frame
        ? <iframe key={frame.key} ref={setElement} data-key={windowKey} onLoad={() => setLoadedFrame(frame.key)} title={view.title} src={frame.source} sandbox="allow-scripts allow-same-origin allow-forms" />
        : <div className="sw-unavailable"><h2>Unavailable</h2><p>This widget will return when it is ready.</p></div>}
    </div>
    {resizable && handles.map(handle => <div key={handle} aria-hidden="true" data-handle={handle} className={`sw-handle sw-handle-${handle}`}
      onPointerDown={event => { event.stopPropagation(); onResizeStart(handle, event); }} />)}
  </section>;
}
