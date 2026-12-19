// HTTP access to Leave's API; failures become errors carrying the server's problem code.
export function httpLeaveService(fetcher = (...args) => fetch(...args)) {
  async function request(path, method = "GET", body) {
    const unavailable = (status) => Object.assign(new Error("Leave service unavailable."), { code: "unavailable", status });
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
      throw Object.assign(new Error(payload?.title ?? payload?.detail ?? "Leave request failed."), { code: payload?.code ?? "request_failed", status: response.status });
    return payload;
  }
  const requestPath = (id) => `/api/requests/${encodeURIComponent(id)}`;
  const person = (id) => `/api/people/${encodeURIComponent(id)}`;
  return {
    me: () => request("/api/me"),
    myLeave: () => request("/api/my-leave"),
    preview: (body) => request("/api/requests/preview", "POST", body),
    submit: (body) => request("/api/requests", "POST", body),
    approve: (id, revision) => request(`${requestPath(id)}/approve`, "POST", { revision }),
    decline: (id, revision, reason) => request(`${requestPath(id)}/decline`, "POST", { revision, reason }),
    cancel: (id, revision) => request(`${requestPath(id)}/cancel`, "POST", { revision }),
    approvals: () => request("/api/approvals"),
    units: () => request("/api/units"),
    whosAway: ({ unit, from, to }) => request(`/api/whos-away?${new URLSearchParams({ unit, from, to })}`),
    leaveTypes: () => request("/api/leave-types"),
    changeLeaveType: (code, body) => request(`/api/leave-types/${encodeURIComponent(code)}`, "PUT", body),
    people: () => request("/api/people"),
    personLeave: (id) => request(`${person(id)}/leave`),
    openingBalance: (id, body) => request(`${person(id)}/opening-balances`, "POST", body),
    adjust: (id, body) => request(`${person(id)}/adjustments`, "POST", body),
    hoursPerDay: (id, body) => request(`${person(id)}/hours-per-day`, "PUT", body),
    loadSample: () => request("/api/sample", "POST"),
    bootstrap: () => request("/presentation/bootstrap"),
  };
}
