export function httpCalendarService(fetcher = fetch) {
  async function request(path, method = "GET", body) {
    let response;
    try {
      response = await fetcher(path, {
        method,
        headers:
          body === undefined ? {} : { "Content-Type": "application/json" },
        ...(body === undefined ? {} : { body: JSON.stringify(body) }),
      });
    } catch {
      throw Object.assign(new Error("Calendar service unavailable."), {
        code: "unavailable",
        status: 0,
      });
    }
    if (response.status === 204) return null;
    let payload;
    try {
      payload = await response.json();
    } catch {
      throw Object.assign(new Error("Calendar service unavailable."), {
        code: "unavailable",
        status: response.status,
      });
    }
    if (!response.ok)
      throw Object.assign(
        new Error(
          payload.title ?? payload.detail ?? "Calendar request failed.",
        ),
        {
          code: payload.code ?? "request_failed",
          status: response.status,
          fields: payload.errors ?? {},
        },
      );
    return payload;
  }
  const query = (values) =>
    new URLSearchParams(
      Object.entries(values)
        .filter(
          ([_key, value]) =>
            value !== "" && value !== undefined && value !== null,
        )
        .map(([key, value]) => [key, String(value)]),
    ).toString();
  const collection = (resource) => `/api/${resource}`;
  return {
    list: (resource, filters = {}) =>
      request(`${collection(resource)}?${query(filters)}`),
    get: (resource, id) =>
      request(`${collection(resource)}/${encodeURIComponent(id)}`),
    save(resource, draft) {
      const { id, ...body } = draft;
      return request(
        id
          ? `${collection(resource)}/${encodeURIComponent(id)}`
          : collection(resource),
        id ? "PUT" : "POST",
        body,
      );
    },
    remove: (resource, id, version) =>
      request(
        `${collection(resource)}/${encodeURIComponent(id)}?${query({ version })}`,
        "DELETE",
      ),
    retire: (id, version) =>
      request(`/api/calendars/${encodeURIComponent(id)}/retire`, "POST", {
        version,
      }),
    preview: (body) =>
      request("/api/holiday-definitions/preview", "POST", body),
    generate: (body) =>
      request("/api/holiday-definitions/generate", "POST", body),
    dates: (id, range) =>
      request(`/api/calendars/${encodeURIComponent(id)}/dates?${query(range)}`),
    loadAustralianHolidays: () =>
      request("/api/samples/australian-holidays", "POST"),
    me: () => request("/api/me"),
    bootstrap: () => request("/presentation/bootstrap"),
  };
}
