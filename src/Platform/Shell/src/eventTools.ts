import type { Snapshot, Widget } from './contracts';

/** What developer tools show for a widget declaring events: its declarations and the runtime's broker provisioning. */
export type EventDeclarations = { publishes: string; consumes: string; broker: string };

const brokerStates: Record<Snapshot['broker'], string> = {
  none: 'Not started: no widget declares events',
  provisioned: 'Provisioned',
  pending: 'Pending: provisioning failed and is retried at the next rescan',
};

export function eventDeclarations(widget: Widget, broker: Snapshot['broker']): EventDeclarations | null {
  const events = widget.manifest?.events;
  if (!events) return null;
  return {
    publishes: events.publishes.join(', ') || '—',
    consumes: events.consumes.map(subscription => `${subscription.from}: ${subscription.types.join(', ')}`).join('; ') || '—',
    broker: brokerStates[broker],
  };
}

/** Events the runtime saw on the broker, newest first. Only the envelope reaches the shell; payloads never do. */
export function recentEvents(snapshot: Snapshot) {
  return [...snapshot.events].reverse().map(({ time, source, type, sequence, id }) => ({ key: id, time, source, type, sequence, id }));
}
