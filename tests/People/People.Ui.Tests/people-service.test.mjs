import test from "node:test";
import assert from "node:assert/strict";
import { httpPeopleService } from "../../../src/People/People/wwwroot/people-service.js";

function recorder(response = { status: 200, body: {} }) {
  const requests = [];
  const fetcher = async (path, init) => {
    requests.push({ path, method: init.method, body: init.body ? JSON.parse(init.body) : undefined });
    return { ok: response.status < 400, status: response.status, json: async () => response.body };
  };
  return { requests, service: httpPeopleService(fetcher) };
}

test("search carries text, status and paging in the query, leaving out blanks", async () => {
  const { requests, service } = recorder();

  await service.search({ text: "mei chen", status: "active", page: 2, size: 25 });
  await service.search({ text: "", status: null, page: 1 });

  assert.equal(requests[0].path, "/api/people?text=mei+chen&status=active&page=2&size=25");
  assert.equal(requests[1].path, "/api/people?page=1");
});

test("person commands call the agreed routes with their bodies", async () => {
  const { requests, service } = recorder();

  await service.me();
  await service.person("p1");
  await service.create({ familyName: "Lee" });
  await service.change("p1", { revision: 2 });
  await service.changePeriod("p1", "2025-01-01", { revision: 3, end: "2026-12-31" });
  await service.rehire("p1", { revision: 4 });
  await service.changeNumber("p1", { revision: 5, employeeNumber: "A-1" });
  await service.linkLogin("p1", { revision: 6, loginSubject: "ann" });
  await service.remove("p1", { revision: 7 });
  await service.loadSample();

  assert.deepEqual(
    requests.map((r) => `${r.method} ${r.path}`),
    [
      "GET /api/me",
      "GET /api/people/p1",
      "POST /api/people",
      "PUT /api/people/p1",
      "PUT /api/people/p1/periods/2025-01-01",
      "POST /api/people/p1/rehire",
      "PUT /api/people/p1/employee-number",
      "PUT /api/people/p1/login",
      "POST /api/people/p1/delete",
      "POST /api/sample",
    ],
  );
  assert.deepEqual(requests[4].body, { revision: 3, end: "2026-12-31" });
});

test("request commands call the agreed routes", async () => {
  const { requests, service } = recorder();

  await service.requests();
  await service.submitRequest({ familyName: "Novak" });
  await service.duplicates("r1");
  await service.approve("r1", { as: "new" });
  await service.decline("r1", { reason: "No" });
  await service.withdraw("r1");

  assert.deepEqual(
    requests.map((r) => `${r.method} ${r.path}`),
    ["GET /api/requests", "POST /api/requests", "GET /api/requests/r1/duplicates", "POST /api/requests/r1/approve", "POST /api/requests/r1/decline", "POST /api/requests/r1/withdraw"],
  );
});

test("problems become errors carrying the server's code and status", async () => {
  const { service } = recorder({ status: 409, body: { title: "Stale revision.", code: "stale_revision" } });

  await assert.rejects(service.change("p1", {}), (error) => error.code === "stale_revision" && error.status === 409 && error.message === "Stale revision.");
});

test("an unreachable service is reported as unavailable", async () => {
  const service = httpPeopleService(async () => {
    throw new Error("offline");
  });

  await assert.rejects(service.me(), (error) => error.code === "unavailable");
});
