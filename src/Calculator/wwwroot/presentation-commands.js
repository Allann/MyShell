// Presentation side of the narrow shell→frame command bridge.
// Accepts only versioned command messages from the parent window at the configured
// shell origin, invokes declared view-model actions once and acknowledges them.
// Page-initiated requests to the shell are not supported.

export const bridgeProtocolVersion = 1;

export class PresentationCommandReceiver {
  /**
   * @param {{ parent: { postMessage(message: unknown, origin: string): void },
   *           shellOrigin: string | null,
   *           commands: Record<string, () => void> }} options
   */
  constructor({ parent, shellOrigin, commands }) {
    this.parent = parent;
    this.shellOrigin = shellOrigin;
    this.commands = new Map(Object.entries(commands));
  }

  /** @param {{ origin: string, source: unknown, data: unknown }} event */
  receive(event) {
    const data = /** @type {Record<string, unknown> | null} */ (event.data);
    if (!this.shellOrigin || event.origin !== this.shellOrigin || event.source !== this.parent) return;
    if (typeof data !== 'object' || data === null || data.type !== 'command' ||
      data.protocolVersion !== bridgeProtocolVersion ||
      typeof data.commandId !== 'string' || typeof data.requestId !== 'string') return;
    const action = this.commands.get(data.commandId);
    if (action) action();
    this.parent.postMessage({
      type: 'command-ack', protocolVersion: bridgeProtocolVersion,
      commandId: data.commandId, requestId: data.requestId,
      status: action ? 'completed' : 'rejected',
    }, this.shellOrigin);
  }
}
