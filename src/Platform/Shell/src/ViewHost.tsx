import { useState } from 'react';
import { Inspector } from './Inspector';
import { usePresentationBridge, describeOutcome } from './usePresentationBridge';
import { enablement, visibleCommands, type OpenView } from './workspace';

/** Hosts the open view's frame and sends its declared commands through the presentation bridge. */
export function ViewHost({ open, inspecting, onCommandError }: { open: OpenView; inspecting: boolean; onCommandError: (message: string) => void }) {
  const { widget, view, frame } = open;
  const [element, setElement] = useState<HTMLIFrameElement | null>(null);
  const [loadedFrame, setLoadedFrame] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const frameLoaded = frame !== null && loadedFrame === frame.key;
  // Developer-only commands are offered, and dispatchable, only while developer tools are open.
  const commands = visibleCommands(view, inspecting);
  const bridge = usePresentationBridge(element, widget.origin, commands.map(command => command.id), frameLoaded);
  const commandsEnabled = enablement('command', { widgetState: widget.state, frameLoaded, busy });

  async function invoke(command: string) {
    onCommandError(''); setBusy(true);
    try { onCommandError(describeOutcome(await bridge.execute(command))); }
    finally { setBusy(false); }
  }

  return <section>
    <div className="view-heading"><h2>{view.title}</h2>{inspecting && <Inspector widget={widget} contribution={view} kind="view" />}</div>
    <div className="commands">{commands.map(command => <div className="contribution" key={command.id}>
      <button disabled={!commandsEnabled} onClick={() => void invoke(command.id)}>{command.title}</button>
      {inspecting && <Inspector widget={widget} contribution={command} kind="command" />}
    </div>)}</div>
    {frame
      ? <iframe key={frame.key} ref={setElement} onLoad={() => setLoadedFrame(frame.key)} title={view.title} src={frame.source} sandbox="allow-scripts allow-same-origin allow-forms" />
      : <div className="home"><h2>Unavailable</h2><p>This widget will return when it is ready.</p></div>}
  </section>;
}
