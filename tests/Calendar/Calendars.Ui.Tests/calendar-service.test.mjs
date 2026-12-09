import test from "node:test";
import assert from "node:assert/strict";
import { httpCalendarService } from "../../../src/Calendar/Calendars/wwwroot/calendar-service.js";

test("service adapter carries filtering, revisions and complete rule JSON through the public seam", async () => {
  const calls = [];
  const client = httpCalendarService(async (url, options = {}) => {
    calls.push({ url, options });
    return new Response(
      JSON.stringify({ items: [], total: 0, id: "saved", version: 8 }),
      { status: 200, headers: { "content-type": "application/json" } },
    );
  });
  await client.list("calendar-holidays", {
    page: 2,
    pageSize: 20,
    search: "Annual holiday",
    isActive: false,
    from: "2027-01-01",
    to: "2027-12-31",
  });
  assert.match(calls[0]?.url ?? "", /^\/api\/calendar-holidays\?/);
  const query = new URL(calls[0].url, "http://widget").searchParams;
  assert.equal(query.get("isActive"), "false");
  assert.equal(query.get("search"), "Annual holiday");
  await client.save("holiday-definitions", {
    id: "definition",
    version: 7,
    name: "Lunar",
    rule: { kind: "lunar", calendar: "Hebrew", month: 1, day: 1 },
  });
  assert.equal(calls[1]?.options.method, "PUT");
  assert.equal(JSON.parse(calls[1].options.body).version, 7);
  assert.equal(JSON.parse(calls[1].options.body).rule.calendar, "Hebrew");
  await client.remove("jurisdictions", "jurisdiction", 5);
  assert.equal(calls[2]?.url, "/api/jurisdictions/jurisdiction?version=5");
  assert.equal(calls[2]?.options.method, "DELETE");
});

test("calendars are retired with their displayed revision, never deleted", async () => {
  const calls = [];
  const client = httpCalendarService(async (url, options = {}) => {
    calls.push({ url, options });
    return new Response('{"id":"calendar","version":6,"isRetired":true}');
  });
  await client.retire("calendar", 5);
  assert.equal(calls[0]?.url, "/api/calendars/calendar/retire");
  assert.equal(calls[0]?.options.method, "POST");
  assert.deepEqual(JSON.parse(calls[0].options.body), { version: 5 });
});

test("preview and generation remain separate calculation capabilities", async () => {
  const calls = [];
  const client = httpCalendarService(async (url, options) => {
    calls.push({ url, options });
    return new Response('{"items":[]}');
  });
  await client.preview({
    name: "Custom",
    rule: {
      kind: "custom",
      rules: { ruleType: "Formula", formula: "EASTER - 2" },
    },
    years: [2026],
  });
  await client.generate({ jurisdictionId: "local", year: 2026 });
  await client.dates("calendar", { from: "2026-01-01", to: "2026-12-31" });
  assert.equal(calls[0]?.url, "/api/holiday-definitions/preview");
  assert.equal(calls[1]?.url, "/api/holiday-definitions/generate");
  assert.match(calls[2]?.url ?? "", /^\/api\/calendars\/calendar\/dates\?/);
});

test("typed ProblemDetails survive the HTTP edge as recoverable view-model errors", async () => {
  const client = httpCalendarService(
    async () =>
      new Response(
        JSON.stringify({
          title: "Stale revision",
          code: "stale_version",
          errors: { version: ["Reload this record"] },
        }),
        { status: 409 },
      ),
  );
  await assert.rejects(
    () => client.save("calendars", { id: "one", version: 1 }),
    (error) =>
      error.code === "stale_version" &&
      error.message === "Stale revision" &&
      error.status === 409,
  );
});

test("non-JSON server failures remain actionable service errors", async () => {
  const client = httpCalendarService(
    async () => new Response("Service unavailable", { status: 503 }),
  );
  await assert.rejects(
    () => client.list("calendars"),
    (error) =>
      error.code === "unavailable" &&
      error.status === 503 &&
      error.message === "Calendar service unavailable.",
  );
});
