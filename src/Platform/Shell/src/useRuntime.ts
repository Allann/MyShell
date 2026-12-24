import { useEffect, useState } from 'react';
import type { Snapshot } from './contracts';
import { request, signIn } from './runtime';

export function useRuntime() {
  const [snapshot, setSnapshot] = useState<Snapshot>({ widgets: [], logs: [], revision: 0, broker: 'none', events: [] });
  const [connectionError, setConnectionError] = useState('');
  const [username, setUsername] = useState('');
  useEffect(() => {
    const controller = new AbortController();
    let connected = false;
    let reconnecting = false;
    let pollTimer: ReturnType<typeof setTimeout>;
    let streamTimer: ReturnType<typeof setTimeout>;
    /** Sessions end when the runtime restarts, so the shell signs in again each time it connects. Polling reports a failure. */
    async function connect() {
      try { setUsername(await signIn(controller.signal)); } catch { /* reported by poll */ }
    }
    async function poll() {
      if (!connected) {
        try { setSnapshot(await (await request('/api/snapshot', controller.signal)).json()); setConnectionError(''); }
        catch { if (!controller.signal.aborted) setConnectionError('Runtime unavailable. Check the runtime connection.'); }
      }
      if (!controller.signal.aborted) pollTimer = setTimeout(poll, 5000);
    }
    async function stream() {
      try {
        if (reconnecting) await connect();
        reconnecting = true;
        const response = await request('/api/changes', controller.signal);
        if (!response.headers.get('content-type')?.startsWith('text/event-stream') || !response.body) throw new Error('No event stream');
        const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
        let buffer = '';
        connected = true;
        try {
          while (!controller.signal.aborted) {
            const { value, done } = await reader.read();
            if (done) break;
            buffer += value.replaceAll('\r\n', '\n');
            let boundary: number;
            while ((boundary = buffer.indexOf('\n\n')) >= 0) {
              const event = buffer.slice(0, boundary);
              buffer = buffer.slice(boundary + 2);
              const data = event.split('\n').filter(line => line.startsWith('data:')).map(line => line.slice(5).trimStart()).join('\n');
              if (data) { setSnapshot(JSON.parse(data)); setConnectionError(''); }
            }
          }
        } finally { reader.releaseLock(); }
      } catch { /* Polling provides recovery while the stream reconnects. */ }
      finally { connected = false; }
      if (!controller.signal.aborted) streamTimer = setTimeout(stream, 5000);
    }
    void connect().then(poll).then(stream);
    return () => { controller.abort(); clearTimeout(pollTimer); clearTimeout(streamTimer); };
  }, []);
  return { snapshot, connectionError, username };
}
