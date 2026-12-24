// HTTP access to Organisation's API; failures become errors carrying the server's problem code.
export function httpOrganisationService(fetcher = (...args) => fetch(...args)) {
  async function request(path, method = "GET", body) {
    const unavailable = (status) =>
      Object.assign(new Error("Organisation service unavailable."), { code: "unavailable", status });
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
      throw Object.assign(new Error(payload?.title ?? payload?.detail ?? "Organisation request failed."), {
        code: payload?.code ?? "request_failed",
        status: response.status,
      });
    return payload;
  }
  const at = (asAt) => (asAt ? `?asAt=${encodeURIComponent(asAt)}` : "");
  const item = (resource, id) => `/api/${resource}/${encodeURIComponent(id)}`;
  return {
    list: (resource, asAt) => request(`/api/${resource}${at(asAt)}`),
    me: () => request("/api/me"),
    people: () => request("/api/people"),
    calendars: () => request("/api/calendars"),
    history: (resource, id) => request(item(resource, id)),
    create: (resource, body) => request(`/api/${resource}`, "POST", body),
    change: (resource, id, body) => request(item(resource, id), "PUT", body),
    correct: (resource, id, from, body) =>
      request(`${item(resource, id)}/versions/${encodeURIComponent(from)}`, "PUT", body),
    close: (resource, id, body) =>
      request(`${item(resource, id)}/${resource === "placements" ? "end" : "close"}`, "POST", body),
    link: (body) => request("/api/unit-locations", "POST", body),
    unlink: (body) => request("/api/unit-locations/end", "POST", body),
    reportingLine: (person, asAt) => request(`${item("people", person)}/reporting-line${at(asAt)}`),
    loadSample: () => request("/api/sample", "POST"),
    bootstrap: () => request("/presentation/bootstrap"),
  };
}
