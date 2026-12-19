import test from "node:test";
import assert from "node:assert/strict";
import { httpLeaveService } from "../../../src/Leave/Leave/wwwroot/leave-service.js";

function recorder(response = { status: 200, ok: true, json: async () => ({ ok: true }) }) {
  const calls = [];
  const fetcher = async (path, init) => (calls.push([path, init.method, init.body === undefined ? undefined : JSON.parse(init.body)]), response);
  return { calls, service: httpLeaveService(fetcher) };
}

test("each operation calls its API path with the right method and body", async () => {
  const { calls, service } = recorder();

  await service.me();
  await service.myLeave();
  await service.preview({ type: "ANNUAL", from: "2027-01-04", to: "2027-01-04" });
  await service.submit({ type: "ANNUAL" });
  await service.approve("r/1", 2);
  await service.decline("r1", 2, "Busy");
  await service.cancel("r1", 3);
  await service.approvals();
  await service.units();
  await service.whosAway({ unit: "u1", from: "2027-01-01", to: "2027-01-31" });
  await service.leaveTypes();
  await service.changeLeaveType("ANNUAL", { revision: 1 });
  await service.people();
  await service.personLeave("p1");
  await service.openingBalance("p1", { type: "ANNUAL" });
  await service.adjust("p1", { type: "ANNUAL" });
  await service.hoursPerDay("p1", { hours: 8 });
  await service.loadSample();

  assert.deepEqual(calls, [
    ["/api/me", "GET", undefined],
    ["/api/my-leave", "GET", undefined],
    ["/api/requests/preview", "POST", { type: "ANNUAL", from: "2027-01-04", to: "2027-01-04" }],
    ["/api/requests", "POST", { type: "ANNUAL" }],
    ["/api/requests/r%2F1/approve", "POST", { revision: 2 }],
    ["/api/requests/r1/decline", "POST", { revision: 2, reason: "Busy" }],
    ["/api/requests/r1/cancel", "POST", { revision: 3 }],
    ["/api/approvals", "GET", undefined],
    ["/api/units", "GET", undefined],
    ["/api/whos-away?unit=u1&from=2027-01-01&to=2027-01-31", "GET", undefined],
    ["/api/leave-types", "GET", undefined],
    ["/api/leave-types/ANNUAL", "PUT", { revision: 1 }],
    ["/api/people", "GET", undefined],
    ["/api/people/p1/leave", "GET", undefined],
    ["/api/people/p1/opening-balances", "POST", { type: "ANNUAL" }],
    ["/api/people/p1/adjustments", "POST", { type: "ANNUAL" }],
    ["/api/people/p1/hours-per-day", "PUT", { hours: 8 }],
    ["/api/sample", "POST", undefined],
  ]);
});

test("a refusal becomes an error carrying the server's title and code", async () => {
  const { service } = recorder({ status: 400, ok: false, json: async () => ({ title: "You already have leave on one of those days.", code: "overlap" }) });

  await assert.rejects(service.submit({}), (error) => error.message === "You already have leave on one of those days." && error.code === "overlap" && error.status === 400);
});

test("an unreachable or unreadable service reports Leave as unavailable", async () => {
  const offline = httpLeaveService(async () => { throw new Error("offline"); });
  const garbled = httpLeaveService(async () => ({ status: 502, ok: false, json: async () => { throw new Error("not json"); } }));

  await assert.rejects(offline.me(), { code: "unavailable", status: 0 });
  await assert.rejects(garbled.me(), { code: "unavailable", status: 502 });
});
