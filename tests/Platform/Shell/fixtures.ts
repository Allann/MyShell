export const manifest = {
  contractVersion: 1, id: 'calculator', title: 'Calculator', version: '1.0.0',
  views: [{ id: 'main', title: 'Calculator', path: '/', commands: [{ id: 'clear', title: 'Clear calculator' }] }],
  capabilities: [{ id: 'evaluate', title: 'Evaluate', method: 'POST', path: '/api/evaluate' }],
};
export const calculator = {
  id: 'calculator', title: 'Calculator', version: '1.0.0', origin: 'https://calculator.dev.localhost:7443', state: 'ready',
  container: 'owned-calculator', image: 'localhost/owned-calculator:installed', releasePath: 'approved/calculator',
  manifest, error: null,
};

/** A stand-in widget page that counts bridge commands and answers according to its mode. */
export function presentationPage(mode: 'acknowledge' | 'reject' | 'silent') {
  return `<!doctype html><h1>Calculator page</h1><p id="count">0</p><script>
    let count = 0;
    addEventListener('message', event => {
      if (event.data?.type !== 'command') return;
      document.getElementById('count').textContent = String(++count);
      if ('${mode}' === 'silent') return;
      event.source.postMessage({ type: 'command-ack', protocolVersion: 1, commandId: event.data.commandId,
        requestId: event.data.requestId, status: '${mode}' === 'reject' ? 'rejected' : 'completed' }, event.origin);
    });
  </script>`;
}

/** A multi-view widget shaped like Calendars, with an ordinary and a developer-only command. */
export const calendarsManifest = {
  contractVersion: 1, id: 'calendars', title: 'Calendars', version: '1.0.0',
  views: [
    { id: 'calendars', title: 'Calendars', path: '/views/calendars', commands: [{ id: 'refresh', title: 'Refresh calendars' }, { id: 'load-sample', title: 'Load sample data', developerOnly: true }] },
    { id: 'jurisdictions', title: 'Jurisdictions', path: '/views/jurisdictions', commands: [{ id: 'refresh-jurisdictions', title: 'Refresh jurisdictions' }] },
  ],
  capabilities: [],
};
export const calendars = {
  id: 'calendars', title: 'Calendars', version: '1.0.0', origin: 'https://calendars.dev.localhost:7443', state: 'ready',
  container: 'owned-calendars', image: 'localhost/owned-calendars:installed', releasePath: 'approved/calendars',
  manifest: calendarsManifest, error: null,
};

/** What the runtime says about the owner of a personal PC, who may use the developer tools. */
export const localOwner = { username: 'administrator', platformAdministrator: true, canSignOut: false };
