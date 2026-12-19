import { acknowledgement, isCommandMessage } from './protocol.js';
/**
 * Presentation side of the shell→frame command bridge. Accepts only versioned command
 * messages from the parent window at the configured shell origin, invokes a declared
 * action once and acknowledges it. Page-initiated requests to the shell are not supported.
 */
export class PresentationCommandReceiver {
    parent;
    shellOrigin;
    commands;
    constructor({ parent, shellOrigin, commands }) {
        this.parent = parent;
        this.shellOrigin = shellOrigin;
        this.commands = new Map(Object.entries(commands));
    }
    receive(event) {
        if (!this.shellOrigin || event.origin !== this.shellOrigin || event.source !== this.parent)
            return;
        if (!isCommandMessage(event.data))
            return;
        const action = this.commands.get(event.data.commandId);
        if (action)
            action();
        this.parent.postMessage(acknowledgement(event.data, action ? 'completed' : 'rejected'), this.shellOrigin);
    }
}
