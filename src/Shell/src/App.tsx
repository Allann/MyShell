import { useState } from 'react';
import { useRuntime } from './useRuntime';
import { useDevTools } from './useDevTools';
import { DevTools } from './DevTools';
import { Inspector } from './Inspector';
import { usePresentationBridge, describeOutcome } from './usePresentationBridge';
import './style.css';

export function App() {
  const { snapshot, connectionError: error } = useRuntime();
  const tools = useDevTools();
  const [commandError, setCommandError] = useState('');
  const [busy, setBusy] = useState(false);
  const [selected, setSelected] = useState<{ widget: string; view: string } | null>(null);
  const [frame, setFrame] = useState<HTMLIFrameElement | null>(null);
  const [loadedFrame, setLoadedFrame] = useState<string | null>(null);
  const widgets = snapshot.widgets.filter(w => !['removing', 'removed', 'failed'].includes(w.state));
  const active = widgets.find(w => w.id === selected?.widget);
  const view = active?.manifest?.views.find(v => v.id === selected?.view);
  const frameSource = active?.state === 'ready' && active.origin && view ? new URL(view.path, active.origin).href : null;
  const frameKey = frameSource ? `${active!.id}/${view!.id}/${frameSource}` : null;
  const bridge = usePresentationBridge(frame, active?.origin ?? null, view?.commands.map(c => c.id) ?? [], frameKey !== null && loadedFrame === frameKey);
  const commandsReady = frameKey !== null && loadedFrame === frameKey && !busy;
  async function invoke(command: string) {
    setCommandError(''); setBusy(true);
    try { setCommandError(describeOutcome(await bridge.execute(command))); }
    finally { setBusy(false); }
  }
  return <div className="workspace">
    <aside className="navigation"><a className="brand" href="/">MyShell<span>Widget workspace</span></a><nav aria-label="Widgets">{widgets.flatMap(w => (w.manifest?.views ?? [{ id: 'pending', title: w.title, path: '/', commands: [] }]).map(v =>
      <div className="contribution" key={`${w.id}/${v.id}`}><button disabled={w.state !== 'ready'} onClick={() => setSelected({ widget: w.id, view: v.id })}>{v.title}</button>{tools.open && <Inspector widget={w} contribution={v} kind="sidebar" />}{w.state !== 'ready' && <small>{w.state}</small>}</div>
    ))}</nav><p className="footnote">Independent widgets.<br />One workspace.</p></aside>
    <main><header><div><p className="eyebrow">MY WORKSPACE</p><h1>Your workspace</h1></div><button aria-pressed={tools.open} onClick={tools.toggle}>Developer tools</button></header>
      {error && <p role="alert" className="alert">{error}</p>}
      {commandError && <p role="alert" className="alert">{commandError}</p>}
      {active && view ? <section><div className="view-heading"><h2>{view.title}</h2>{tools.open && <Inspector widget={active} contribution={view} kind="view" />}</div><div className="commands">{view.commands.map(command => <div className="contribution" key={command.id}><button disabled={active.state !== 'ready' || !commandsReady} onClick={() => void invoke(command.id)}>{command.title}</button>{tools.open && <Inspector widget={active} contribution={command} kind="command" />}</div>)}</div>
        {frameSource ? <iframe key={frameKey!} ref={setFrame} onLoad={() => setLoadedFrame(frameKey)} title={view.title} src={frameSource} sandbox="allow-scripts allow-same-origin" /> : <div className="home"><h2>Unavailable</h2><p>This widget will return when it is ready.</p></div>}
      </section> : <section className="home"><span className="empty-icon">◇</span><h2>{widgets.length ? 'Choose a widget' : 'No widgets installed'}</h2><p>Add an approved widget release to your install folder.<br />It will appear here when the runtime discovers it.</p></section>}
    </main>
    {tools.open && <DevTools snapshot={snapshot} container={tools.container} popOut={tools.popOut} dock={tools.dock} />}
  </div>;
}
