import { useCallback, useEffect, useState } from 'react';

type Widget = { id: string; title: string; origin: string; available: boolean };

async function request(path: string, method = 'GET', body?: string, signal?: AbortSignal) {
  const runtime = sessionStorage.getItem('poc-runtime-origin') ?? window.location.origin;
  const response = await fetch(new URL(path, runtime), {
    method, body, signal,
    headers: { Authorization: `Bearer ${sessionStorage.getItem('poc-token') ?? ''}` },
  }).catch(() => { throw new Error('Runtime unreachable or blocked. Check connectivity and browser local-network permission.'); });
  if (!response.ok) throw new Error(response.status === 409
    ? 'Widget unavailable. The command was not queued.' : response.status === 504
      ? 'Command outcome unknown. Check widget state before retrying.' : `Runtime request failed (${response.status}).`);
  return response;
}

export function App() {
  const [widgets, setWidgets] = useState<Widget[]>([]);
  const [busy, setBusy] = useState<Record<string, boolean>>({});
  const [error, setError] = useState('');
  const [connectionError, setConnectionError] = useState('');
  const [message, setMessage] = useState('');
  const refresh = useCallback(async (signal?: AbortSignal) => {
    const response = await request('/api/widgets', 'GET', undefined, signal);
    const current: Widget[] = await response.json();
    if (!signal?.aborted) { setWidgets(current); setConnectionError(''); }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    let timer: ReturnType<typeof setTimeout>;
    async function poll() {
      try { await refresh(controller.signal); }
      catch (failure) {
        if (!controller.signal.aborted) setConnectionError(failure instanceof Error ? failure.message : 'Runtime unavailable.');
      }
      if (!controller.signal.aborted) timer = setTimeout(poll, 1000);
    }
    void poll();
    return () => { controller.abort(); clearTimeout(timer); };
  }, [refresh]);

  async function act(widget: Widget, operation: string) {
    setBusy(current => ({ ...current, [widget.id]: true }));
    setError('');
    try {
      await request(`/api/widgets/${encodeURIComponent(widget.id)}/${operation}`, 'POST',
        operation === 'command' ? 'created by command' : undefined);
      setMessage(`${widget.title}: ${operation} completed.`);
      await refresh();
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Runtime unavailable.');
    } finally {
      setBusy(current => ({ ...current, [widget.id]: false }));
    }
  }

  const available = widgets.filter(widget => widget.available).length;
  return <div className="layout">
    <aside><div className="brand">MyShell<span>Workspace</span></div>
      <nav aria-label="Workspace"><a href="#widgets">Widgets <span>{widgets.length}</span></a></nav>
      <p className="aside-note">Capabilities stay independent.<br />Your workspace stays connected.</p>
    </aside>
    <main id="widgets">
      <header><p className="eyebrow">Your workspace</p><h1>Widget ecosystem</h1>
        <p className="description">Start a capability. Use its own view. Stop it independently.</p>
        <div className="summary"><span>{widgets.length} installed</span><span>{available} available</span></div>
      </header>
      {error || connectionError ? <p role="alert" className="error">{error || connectionError}</p> : null}
      <p className="message" role="status">{message || 'Choose a widget to get started.'}</p>
      <section className="widgets" aria-label="Installed widgets">
        {widgets.map(widget => <article key={widget.id} aria-label={widget.title}>
          <div className="widget-header"><h2>{widget.title}</h2>
            <span className={widget.available ? 'badge ready' : 'badge'}>{widget.available ? 'Ready' : 'Stopped'}</span></div>
          <div className="controls">
            <button disabled={busy[widget.id] || widget.available} onClick={() => void act(widget, 'start')}>Start {widget.title}</button>
            <button disabled={busy[widget.id] || !widget.available} onClick={() => void act(widget, 'stop')}>Stop {widget.title}</button>
            <button disabled={busy[widget.id] || !widget.available} onClick={() => void act(widget, 'command')}>Run {widget.title} command</button>
          </div>
          {widget.available
            ? <iframe title={widget.title} src={widget.origin} sandbox="allow-scripts allow-same-origin" />
            : <div className="empty"><strong>{widget.title} is stopped</strong><p>Its view and commands will return when it is ready.</p></div>}
        </article>)}
      </section>
    </main>
  </div>;
}
