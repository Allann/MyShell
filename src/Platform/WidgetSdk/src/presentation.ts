import { acknowledgement, isCommandMessage } from './protocol.ts';

export type MessageEventLike = { origin: string; source: unknown; data: unknown };
export type ShellWindow = { postMessage(message: unknown, origin: string): void };
export type PresentationCommandReceiverOptions = {
  parent: ShellWindow;
  shellOrigin: string | null;
  commands: Record<string, () => void>;
};

/**
 * Presentation side of the shell→frame command bridge. Accepts only versioned command
 * messages from the parent window at the configured shell origin, invokes a declared
 * action once and acknowledges it. Page-initiated requests to the shell are not supported.
 */
export class PresentationCommandReceiver {
  private readonly parent: ShellWindow;
  private readonly shellOrigin: string | null;
  private readonly commands: Map<string, () => void>;

  constructor({ parent, shellOrigin, commands }: PresentationCommandReceiverOptions) {
    this.parent = parent;
    this.shellOrigin = shellOrigin;
    this.commands = new Map(Object.entries(commands));
  }

  receive(event: MessageEventLike): void {
    if (!this.shellOrigin || event.origin !== this.shellOrigin || event.source !== this.parent) return;
    if (!isCommandMessage(event.data)) return;
    const action = this.commands.get(event.data.commandId);
    if (action) action();
    this.parent.postMessage(acknowledgement(event.data, action ? 'completed' : 'rejected'), this.shellOrigin);
  }
}
