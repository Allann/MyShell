// HTTP access to People's API; failures become errors carrying the server's problem code.
export function httpPeopleService(fetcher = (...args) => fetch(...args)) {
  async function request(path, method = "GET", body) {
    const unavailable = (status) => Object.assign(new Error("People service unavailable."), { code: "unavailable", status });
    let response;
    try {
      response = await fetcher(path, {
        method,
        headers: body === undefined ? {} : { "Content-Type": "application/json" },
        ...(body === undefined ? {} : { body: JSON.stringify(body) }),
      });
    } catch {
      throw unavailable(0);
    }
    if (response.status === 204) return null;
    let payload;
    try {
      payload = await response.json();
    } catch {
      throw unavailable(response.status);
    }
    if (!response.ok)
      throw Object.assign(new Error(payload?.title ?? payload?.detail ?? "People request failed."), {
        code: payload?.code ?? "request_failed",
        status: response.status,
      });
    return payload;
  }
  const person = (id) => `/api/people/${encodeURIComponent(id)}`;
  const requestPath = (id) => `/api/requests/${encodeURIComponent(id)}`;
  const query = (values) => {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(values)) if (value !== null && value !== undefined && value !== "") params.set(key, String(value));
    const text = params.toString();
    return text ? `?${text}` : "";
  };
  return {
    me: () => request("/api/me"),
    search: ({ text, status, page, size }) => request(`/api/people${query({ text, status, page, size })}`),
    person: (id) => request(person(id)),
    create: (body) => request("/api/people", "POST", body),
    change: (id, body) => request(person(id), "PUT", body),
    changePeriod: (id, start, body) => request(`${person(id)}/periods/${encodeURIComponent(start)}`, "PUT", body),
    rehire: (id, body) => request(`${person(id)}/rehire`, "POST", body),
    changeNumber: (id, body) => request(`${person(id)}/employee-number`, "PUT", body),
    linkLogin: (id, body) => request(`${person(id)}/login`, "PUT", body),
    remove: (id, body) => request(`${person(id)}/delete`, "POST", body),
    logins: () => request("/api/logins"),
    requests: () => request("/api/requests"),
    submitRequest: (body) => request("/api/requests", "POST", body),
    duplicates: (id) => request(`${requestPath(id)}/duplicates`),
    approve: (id, body) => request(`${requestPath(id)}/approve`, "POST", body),
    decline: (id, body) => request(`${requestPath(id)}/decline`, "POST", body),
    withdraw: (id) => request(`${requestPath(id)}/withdraw`, "POST"),
    loadSample: () => request("/api/sample", "POST"),
    bootstrap: () => request("/presentation/bootstrap"),
  };
}
