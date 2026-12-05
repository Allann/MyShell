import { createPortal } from 'react-dom';
import type { Snapshot } from './contracts';

type Props = { snapshot: Snapshot; container: HTMLElement | null; popOut: () => void; dock: () => void };

export function DevTools({ snapshot, container, popOut, dock }: Props) {
  const content = <aside className="tools" aria-label="Developer tools" style={container ? { width: '100%', minHeight: '100vh' } : undefined}>
    <header><h2>Developer tools</h2><button onClick={container ? dock : popOut}>{container ? 'Dock' : 'Pop out'}</button></header>
    <h3>Widgets · {snapshot.widgets.length}</h3>
    {snapshot.widgets.map(widget => <article key={widget.id}><h3>{widget.title}</h3><dl>
      {Object.entries({ Id: widget.id, Version: widget.version, Origin: widget.origin, State: widget.state, Container: widget.container, Image: widget.image, 'Release path': widget.releasePath }).map(([key, value]) => <div key={key}><dt>{key}</dt><dd>{value ?? '—'}</dd></div>)}
    </dl>{widget.error && <p role="alert">{widget.error}</p>}<details><summary>Raw manifest</summary><pre>{JSON.stringify(widget.manifest, null, 2)}</pre></details></article>)}
    <h3>Interactions</h3><ol className="log">{snapshot.logs.map((log, index) => <li key={`${log.at}/${index}`}><time dateTime={log.at}>{new Date(log.at).toLocaleTimeString()}</time> · {log.id}: {log.message}</li>)}</ol>
  </aside>;
  return container ? createPortal(content, container) : content;
}
