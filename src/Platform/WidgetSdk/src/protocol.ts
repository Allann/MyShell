// Wire protocol of the shell→presentation command bridge. Both sides import these
// definitions; changing a shape or the version is a protocol change.

export const bridgeProtocolVersion = 1;

export type AcknowledgementStatus = 'completed' | 'rejected';

/** Sent by the shell to the exact presentation frame and origin. */
export type CommandMessage = { type: 'command'; protocolVersion: number; commandId: string; requestId: string };

/** Sent by the presentation to the shell, correlated by request id. */
export type CommandAcknowledgement = {
  type: 'command-ack'; protocolVersion: number; commandId: string; requestId: string; status: AcknowledgementStatus;
};

function record(data: unknown): Record<string, unknown> | null {
  return typeof data === 'object' && data !== null ? data as Record<string, unknown> : null;
}

export function isCommandMessage(data: unknown): data is CommandMessage {
  const value = record(data);
  return value !== null && value.type === 'command' && value.protocolVersion === bridgeProtocolVersion &&
    typeof value.commandId === 'string' && typeof value.requestId === 'string';
}

export function isCommandAcknowledgement(data: unknown): data is CommandAcknowledgement {
  const value = record(data);
  return value !== null && value.type === 'command-ack' && value.protocolVersion === bridgeProtocolVersion &&
    typeof value.commandId === 'string' && typeof value.requestId === 'string' &&
    (value.status === 'completed' || value.status === 'rejected');
}

export function commandMessage(commandId: string, requestId: string): CommandMessage {
  return { type: 'command', protocolVersion: bridgeProtocolVersion, commandId, requestId };
}

export function acknowledgement(command: CommandMessage, status: AcknowledgementStatus): CommandAcknowledgement {
  return { type: 'command-ack', protocolVersion: bridgeProtocolVersion, commandId: command.commandId, requestId: command.requestId, status };
}
