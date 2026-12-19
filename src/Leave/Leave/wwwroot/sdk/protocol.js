// Wire protocol of the shell→presentation command bridge. Both sides import these
// definitions; changing a shape or the version is a protocol change.
export const bridgeProtocolVersion = 1;
function record(data) {
    return typeof data === 'object' && data !== null ? data : null;
}
export function isCommandMessage(data) {
    const value = record(data);
    return value !== null && value.type === 'command' && value.protocolVersion === bridgeProtocolVersion &&
        typeof value.commandId === 'string' && typeof value.requestId === 'string';
}
export function isCommandAcknowledgement(data) {
    const value = record(data);
    return value !== null && value.type === 'command-ack' && value.protocolVersion === bridgeProtocolVersion &&
        typeof value.commandId === 'string' && typeof value.requestId === 'string' &&
        (value.status === 'completed' || value.status === 'rejected');
}
export function commandMessage(commandId, requestId) {
    return { type: 'command', protocolVersion: bridgeProtocolVersion, commandId, requestId };
}
export function acknowledgement(command, status) {
    return { type: 'command-ack', protocolVersion: bridgeProtocolVersion, commandId: command.commandId, requestId: command.requestId, status };
}
