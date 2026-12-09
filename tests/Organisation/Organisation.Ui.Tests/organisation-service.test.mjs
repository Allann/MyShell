import test from "node:test";
import assert from "node:assert/strict";
import { httpOrganisationService } from "../../../src/Organisation/Organisation/wwwroot/organisation-service.js";

function recorder(response = { status: 200, body: [] }) {
  const requests = [];
  const fetcher = async (path, init) => {
    requests.push({ path, method: init.method, body: init.body ? JSON.parse(init.body) : undefined });
    return { ok: response.status < 400, status: response.status, json: async () => response.body };
  };
  return { requests, service: httpOrganisationService(fetcher) };
}

test("lists, history and reporting lines carry the as-at date in the query", async () => {
  const { requests, service } = recorder();

  await service.list("units", "2026-12-09");
  await service.history("positions", "p1");
  await service.reportingLine("person-1", "2027-01-01");

  assert.deepEqual(requests.map((r) => [r.method, r.path]), [
    ["GET", "/api/units?asAt=2026-12-09"],
    ["GET", "/api/positions/p1"],
    ["GET", "/api/people/person-1/reporting-line?asAt=2027-01-01"],
  ]);
});

test("changes go to the agreed endpoints with JSON bodies", async () => {
  const { requests, service } = recorder({ status: 200, body: {} });

  await service.create("units", { code: "A" });
  await service.change("units", "u1", { revision: 1 });
  await service.correct("units", "u1", "2026-01-01", { revision: 2 });
  await service.close("units", "u1", { revision: 3, lastDay: "2026-12-31" });
  await service.close("placements", "p1", { revision: 1, lastDay: "2026-12-31" });
  await service.link({ unit: "u1", location: "l1", from: "2026-01-01" });
  await service.unlink({ unit: "u1", location: "l1", lastDay: "2026-12-31" });
  await service.loadSample();

  assert.deepEqual(requests.map((r) => [r.method, r.path]), [
    ["POST", "/api/units"],
    ["PUT", "/api/units/u1"],
    ["PUT", "/api/units/u1/versions/2026-01-01"],
    ["POST", "/api/units/u1/close"],
    ["POST", "/api/placements/p1/end"],
    ["POST", "/api/unit-locations"],
    ["POST", "/api/unit-locations/end"],
    ["POST", "/api/sample"],
  ]);
  assert.deepEqual(requests[0].body, { code: "A" });
});

test("problem responses become errors carrying the server's code and message", async () => {
  const { service } = recorder({ status: 409, body: { title: "Stale revision.", code: "stale_revision" } });

  await assert.rejects(service.change("units", "u1", {}), (error) => error.code === "stale_revision" && error.status === 409 && error.message === "Stale revision.");
});

test("an unreachable service reports that Organisation is unavailable", async () => {
  const service = httpOrganisationService(async () => { throw new TypeError("network"); });

  await assert.rejects(service.list("units", "2026-12-09"), (error) => error.code === "unavailable" && /Organisation service unavailable/.test(error.message));
});
