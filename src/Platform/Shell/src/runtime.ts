/** Who is signed in. Only platform administrators may use the developer tools, and only a shared installation has a sign-out. */
export type Session = { username: string; platformAdministrator: boolean; canSignOut: boolean };

/** Nobody is signed in to a shared installation; `signIn` is where to do that. */
export class SignedOut extends Error {
  constructor(readonly signIn: string) { super('Your session has ended.'); }
}

export async function request(path: string, signal?: AbortSignal, method = 'GET'): Promise<Response> {
  // Only a personal PC has a launch token. Everywhere else the session cookie is enough.
  const token = sessionStorage.getItem('shell-token');
  const response = await fetch(path, { method, signal, headers: token ? { Authorization: `Bearer ${token}` } : undefined });
  if (response.ok) return response;
  if (response.status === 401) {
    const problem = await response.json().catch(() => null);
    if (typeof problem?.signIn === 'string') throw new SignedOut(problem.signIn);
  }
  throw new Error(response.status === 409 ? 'Widget unavailable. Command was not queued.' : response.status === 504 ? 'Command outcome unknown. Check widget state before retrying.' : `Runtime request failed (${response.status}).`);
}

/** The session embedded widget pages need, because a page in a frame cannot send the launch token. On a personal PC this exchanges the token for one. */
export async function startSession(signal?: AbortSignal): Promise<Session> { return (await request('/api/session', signal, 'POST')).json(); }

export async function endSession(): Promise<void> { await request('/api/session', undefined, 'DELETE'); }
