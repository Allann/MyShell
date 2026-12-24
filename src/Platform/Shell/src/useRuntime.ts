import { useEffect, useRef, useState } from 'react';
import type { Snapshot } from './contracts';
import { endSession, request, SignedOut, startSession, type Session } from './runtime';

/** Why nobody is signed in any more, and where to sign in again. */
export type Farewell = { message: string; signIn: string };

const nothing: Snapshot = { widgets: [], logs: [], revision: 0, broker: 'none', events: [] };

export function useRuntime() {
  const [snapshot, setSnapshot] = useState<Snapshot>(nothing);
  const [connectionError, setConnectionError] = useState('');
  const [session, setSession] = useState<Session | null>(null);
  const [farewell, setFarewell] = useState<Farewell | null>(null);
  const [signOutError, setSignOutError] = useState('');
  const signingOut = useRef(false);
  useEffect(() => {
    const controller = new AbortController();
    let connected = false;
    let everSignedIn = false;
    let reconnecting = false;
    let pollTimer: ReturnType<typeof setTimeout>;
    let streamTimer: ReturnType<typeof setTimeout>;
    /** Sessions end when the runtime restarts, so the shell signs in again each time it connects. Polling reports a failure. */
    async function connect() {
      try { setSession(await startSession(controller.signal)); everSignedIn = true; }
      catch (error) { leaveIfSignedOut(error); /* anything else is reported by poll */ }
    }
    /** Opening the shell goes straight to sign in. A session that ends takes everything off the screen, and the person chooses when to sign in again. */
    function leaveIfSignedOut(error: unknown) {
      if (!(error instanceof SignedOut) || controller.signal.aborted) return;
      controller.abort();
      if (everSignedIn) leave({ message: signingOut.current ? 'You have signed out.' : error.message, signIn: error.signIn });
      else location.assign(error.signIn);
    }
    async function poll() {
      if (!connected) {
        try { setSnapshot(await (await request('/api/snapshot', controller.signal)).json()); setConnectionError(''); }
        catch (error) { leaveIfSignedOut(error); if (!controller.signal.aborted) setConnectionError('Runtime unavailable. Check the runtime connection.'); }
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
      } catch (error) { leaveIfSignedOut(error); /* Polling provides recovery while the stream reconnects. */ }
      finally { connected = false; }
      if (!controller.signal.aborted) streamTimer = setTimeout(stream, 5000);
    }
    void connect().then(poll).then(stream);
    return () => { controller.abort(); clearTimeout(pollTimer); clearTimeout(streamTimer); };
  }, []);
  function leave(why: Farewell) { setFarewell(why); setSession(null); setSnapshot(nothing); }
  async function signOut() {
    signingOut.current = true;
    setSignOutError('');
    try { await endSession(); leave({ message: 'You have signed out.', signIn: '/sign-in' }); }
    catch (error) {
      if (error instanceof SignedOut) { leave({ message: 'You have signed out.', signIn: error.signIn }); return; }
      signingOut.current = false;
      setSignOutError('You may still be signed in. Try signing out again.');
    }
  }
  return { snapshot, connectionError: signOutError || connectionError, session, farewell, signOut };
}
