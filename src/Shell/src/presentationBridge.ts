export type BridgeEvent = { origin: string; source: unknown; data: unknown };
export type BridgeHost = { subscribe: (listener: (event: BridgeEvent) => void) => () => void };
export type PresentationTarget = { postMessage: (message: unknown, origin: string) => void };
export type PresentationBinding = { target: PresentationTarget; origin: string; commands: readonly string[] };
export type CommandOutcome =
  | { status: 'completed' }
  | { status: 'rejected'; code: 'view_unavailable' | 'undeclared_command' | 'command_rejected' }
  | { status: 'unknown'; code: 'acknowledgement_timeout' | 'view_closed' | 'transport_failure' };

export const bridgeProtocolVersion = 1;

export type CommandMessage = { type: 'command'; protocolVersion: number; commandId: string; requestId: string };
export type CommandAcknowledgement = {
  type: 'command-ack'; protocolVersion: number; commandId: string; requestId: string; status: 'completed' | 'rejected';
};

type Pending = { commandId: string; binding: PresentationBinding; settle: (outcome: CommandOutcome) => void };

function isAcknowledgement(data: unknown): data is CommandAcknowledgement {
  if (typeof data !== 'object' || data === null) return false;
  const value = data as Record<string, unknown>;
  return value.type === 'command-ack' && value.protocolVersion === bridgeProtocolVersion &&
    typeof value.commandId === 'string' && typeof value.requestId === 'string' &&
    (value.status === 'completed' || value.status === 'rejected');
}

/**
 * Shell side of the narrow shell→presentation command bridge.
 * Sends only declared commands to the exact bound frame and origin, and accepts only
 * correlated acknowledgements from that frame. Unacknowledged work has unknown outcome
 * and is never retried.
 */
export class PresentationBridge {
  private binding: PresentationBinding | null = null;
  private readonly pending = new Map<string, Pending>();
  private readonly unsubscribe: () => void;
  private readonly timeoutMs: number;

  constructor(host: BridgeHost, timeoutMs = 3000) {
    this.timeoutMs = timeoutMs;
    this.unsubscribe = host.subscribe(event => this.receive(event));
  }

  bind(binding: PresentationBinding | null): void {
    if (binding === this.binding) return;
    this.settleAll({ status: 'unknown', code: 'view_closed' });
    this.binding = binding;
  }

  execute(commandId: string): Promise<CommandOutcome> {
    const binding = this.binding;
    if (!binding) return Promise.resolve({ status: 'rejected', code: 'view_unavailable' });
    if (!binding.commands.includes(commandId)) return Promise.resolve({ status: 'rejected', code: 'undeclared_command' });
    const requestId = crypto.randomUUID();
    return new Promise<CommandOutcome>(resolve => {
      const timer = setTimeout(() => settle({ status: 'unknown', code: 'acknowledgement_timeout' }), this.timeoutMs);
      const settle = (outcome: CommandOutcome) => {
        if (!this.pending.delete(requestId)) return;
        clearTimeout(timer);
        resolve(outcome);
      };
      this.pending.set(requestId, { commandId, binding, settle });
      const message: CommandMessage = { type: 'command', protocolVersion: bridgeProtocolVersion, commandId, requestId };
      try { binding.target.postMessage(message, binding.origin); }
      catch { settle({ status: 'unknown', code: 'transport_failure' }); }
    });
  }

  dispose(): void {
    this.unsubscribe();
    this.settleAll({ status: 'unknown', code: 'view_closed' });
    this.binding = null;
  }

  private receive(event: BridgeEvent): void {
    if (!isAcknowledgement(event.data)) return;
    const pending = this.pending.get(event.data.requestId);
    if (!pending || event.source !== pending.binding.target || event.origin !== pending.binding.origin ||
      event.data.commandId !== pending.commandId) return;
    pending.settle(event.data.status === 'completed'
      ? { status: 'completed' }
      : { status: 'rejected', code: 'command_rejected' });
  }

  private settleAll(outcome: CommandOutcome): void {
    for (const pending of [...this.pending.values()]) pending.settle(outcome);
  }
}
