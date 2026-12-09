import { useEffect, useState } from 'react';
import { PresentationBridge, type BridgeHost, type CommandOutcome } from './presentationBridge';

const windowHost: BridgeHost = {
  subscribe(listener) {
    const handler = (event: MessageEvent) => listener({ origin: event.origin, source: event.source, data: event.data });
    window.addEventListener('message', handler);
    return () => window.removeEventListener('message', handler);
  },
};

/** Binds the bridge to the currently open, loaded presentation frame; unbinds otherwise. */
export function usePresentationBridge(frame: HTMLIFrameElement | null, origin: string | null, commands: readonly string[], loaded: boolean) {
  const [bridge] = useState(() => new PresentationBridge(windowHost));
  useEffect(() => () => bridge.dispose(), [bridge]);
  const commandKey = commands.join('\n');
  useEffect(() => {
    const target = loaded ? frame?.contentWindow : null;
    bridge.bind(target && origin ? { target, origin, commands: commandKey ? commandKey.split('\n') : [] } : null);
  }, [bridge, frame, origin, commandKey, loaded]);
  return bridge;
}

export function describeOutcome(outcome: CommandOutcome): string {
  switch (outcome.status) {
    case 'completed': return '';
    case 'rejected':
      return outcome.code === 'command_rejected' ? 'The view rejected the command.'
        : 'The view is not open or does not offer this command. Nothing was sent.';
    case 'unknown': return 'Command outcome unknown. Check the view before retrying.';
  }
}
