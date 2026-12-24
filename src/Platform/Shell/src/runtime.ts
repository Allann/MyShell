export async function request(path: string, signal?: AbortSignal, method = 'GET'): Promise<Response> {
  const response = await fetch(path, { method, signal, headers: { Authorization: `Bearer ${sessionStorage.getItem('shell-token') ?? ''}` } });
  if (!response.ok) throw new Error(response.status === 409 ? 'Widget unavailable. Command was not queued.' : response.status === 504 ? 'Command outcome unknown. Check widget state before retrying.' : `Runtime request failed (${response.status}).`);
  return response;
}

/** Exchanges the launch token for the session that embedded widget pages need: a page in a frame cannot send the token. Returns the username. */
export async function signIn(signal?: AbortSignal): Promise<string> { return (await (await request('/api/session', signal, 'POST')).json()).username; }
