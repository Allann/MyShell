import test from "node:test";
import assert from "node:assert/strict";
import { renderLeave } from "../../../src/Leave/Leave/wwwroot/leave-renderer.js";

const liam = { subject: "liam.obrien", person: { id: "liam", displayName: "Liam O'Brien" }, isHrAdministrator: false };
const grace = { subject: "grace.okafor", person: { id: "grace", displayName: "Grace Okafor" }, isHrAdministrator: true };
const request = (id, status, from = "2027-01-04", extra = {}) => ({ id, number: `LR-${id}`, person: "liam", type: "ANNUAL", from, to: from, partDayHours: null, deduction: 7.6, status, revision: 1, ...extra });
const leave = {
  person: "liam", displayName: "<Liam>",
  balances: [{ type: "ANNUAL", typeName: "Annual leave", balance: 120.5, projected: 82.25, ledger: [{ kind: "accrual", date: "2026-11-30", amount: 12.4932, reason: null }] }],
  requests: [request("1", "requested"), request("2", "approved", "2027-02-01"), request("3", "declined", "2027-03-01", { declineReason: "Busy" }), request("4", "approved", "2026-12-01")],
};
const base = {
  view: "my-leave", today: "2026-12-19", busy: false, error: null, notice: null, editor: null, preview: null, previewError: null, me: liam,
  mine: { linked: true, leave }, approvals: [], units: [], unit: null, from: "2026-12-19", to: "2027-01-16", away: [], types: [], people: [], personId: null, person: null,
};

test("my leave shows balances to two places, the ledger and requests, escaping text", () => {
  const html = renderLeave(base);

  assert.match(html, /Annual leave/);
  assert.match(html, /120\.50/);
  assert.match(html, /82\.25/);
  assert.match(html, /12\.49/);
  assert.match(html, /&lt;Liam&gt;/);
  assert.doesNotMatch(html, /<Liam>/);
  assert.match(html, /LR-3[\s\S]*Busy/);
  assert.match(html, /data-action="new-request"/);
});

test("new request is disabled with the reason beside it when no day could be counted", () => {
  const blocked = renderLeave({ ...base, mine: { linked: true, leave, requestsBlocked: "Ask HR to check your <location>." } });

  assert.match(blocked, /<button[^>]*data-action="new-request"[^>]*disabled[^>]*aria-describedby="requests-blocked"/);
  assert.match(blocked, /id="requests-blocked"[^>]*>Ask HR to check your &lt;location&gt;\./);
  assert.doesNotMatch(renderLeave(base), /requests-blocked|disabled/);
});

test("requests can be cancelled while pending or before approved leave starts", () => {
  const html = renderLeave(base);

  assert.match(html, /data-action="cancel" data-id="1"/);
  assert.match(html, /data-action="cancel" data-id="2"/);
  assert.doesNotMatch(html, /data-action="cancel" data-id="3"/);
  assert.doesNotMatch(html, /data-action="cancel" data-id="4"/);
});

test("a linked person People has not described yet is not told to sign in to People again", () => {
  const html = renderLeave({ ...base, mine: { linked: false, waiting: true, message: "Details not received yet." } });

  assert.match(html, /Details not received yet\./);
  assert.doesNotMatch(html, /Open People once/);
});

test("an unlinked login sees the message, not an error", () => {
  const html = renderLeave({ ...base, mine: { linked: false, message: "Your login isn't linked to a person" } });

  assert.match(html, /Your login isn&#39;t linked to a person/);
  assert.match(html, /Open People once/);
  assert.doesNotMatch(html, /role="alert"/);
  assert.doesNotMatch(html, /data-action="new-request"/);
});

test("the request form shows the preview, or why it would be refused", () => {
  const editor = { kind: "request", draft: { type: "ANNUAL", from: "2027-01-04", to: "2027-01-08", partDayHours: "" } };

  const previewed = renderLeave({ ...base, editor, preview: { deduction: 38, projectedBalance: 82, remaining: 44 } });
  const refused = renderLeave({ ...base, editor, previewError: "You already have leave on one of those days." });

  assert.match(previewed, /Deduction[\s\S]*38\.00/);
  assert.match(previewed, /Projected balance[\s\S]*82\.00/);
  assert.match(previewed, /Remaining[\s\S]*44\.00/);
  assert.match(previewed, /data-field="partDayHours"/);
  assert.match(refused, /You already have leave on one of those days\./);
});

test("the approval queue offers approve and decline, and marks HR fallback requests", () => {
  const html = renderLeave({ ...base, view: "approvals", approvals: [{ request: request("1", "requested"), displayName: "Jack Wilson", projectedBalance: 40, goesToHr: true }] });

  assert.match(html, /Jack Wilson/);
  assert.match(html, /data-action="approve" data-id="1"/);
  assert.match(html, /data-action="decline" data-id="1"/);
  assert.match(html, /No manager/);
  assert.match(renderLeave({ ...base, view: "approvals" }), /Nothing is waiting for your approval/);
});

test("who's away has a unit picker and range, and marks approved and pending leave", () => {
  const html = renderLeave({
    ...base, view: "whos-away", units: [{ id: "pay", name: "Payroll" }, { id: "sup", name: "Customer Support" }], unit: "pay",
    away: [{ person: "jack", displayName: "Jack Wilson", request: request("1", "requested") }, { person: "zara", displayName: "Zara Ahmed", request: request("2", "approved") }],
  });

  assert.match(html, /<option value="pay" selected>Payroll<\/option>/);
  assert.match(html, /data-field="from"[^>]*value="2026-12-19"/);
  assert.match(html, /Jack Wilson[\s\S]*Pending/);
  assert.match(html, /Zara Ahmed[\s\S]*Approved/);
});

test("leave administration is for HR administrators only", () => {
  const types = [{ code: "ANNUAL", settings: { name: "Annual leave", annualRateAtFullTime: 152, negativeLimit: 0, requiresApproval: true, isActive: true }, revision: 1 }];

  const refused = renderLeave({ ...base, view: "administration" });
  const hr = renderLeave({ ...base, view: "administration", me: grace, types, people: [{ id: "liam", displayName: "Liam O'Brien" }], personId: "liam", person: leave });

  assert.match(refused, /Only HR administrators/);
  assert.match(hr, /data-action="open-editor" data-kind="type" data-code="ANNUAL"/);
  assert.match(hr, /<option value="liam" selected>Liam O&#39;Brien<\/option>/);
  assert.match(hr, /data-action="open-editor" data-kind="opening"/);
  assert.match(hr, /data-action="open-editor" data-kind="adjust"/);
  assert.match(hr, /data-action="open-editor" data-kind="hours"/);
  assert.match(hr, /data-action="cancel" data-id="4"/);
});

test("the opening balance form asks for hours on the day counting started, not for a date", () => {
  const state = { ...base, view: "administration", me: grace, personId: "liam", person: { ...leave, countedFrom: "2026-12-21" } };

  const opening = renderLeave({ ...state, editor: { kind: "opening", draft: { type: "ANNUAL", hours: "" } } });
  const adjust = renderLeave({ ...state, editor: { kind: "adjust", draft: { type: "ANNUAL", date: "2026-12-25", hours: "", reason: "" } } });

  assert.match(opening, /Balance on 2026-12-21/);
  assert.match(opening, /data-field="hours"/);
  assert.doesNotMatch(opening, /type="date"/);
  assert.match(adjust, /data-field="date"/);
});

test("the viewer, errors and notices are shown, and the current view is marked", () => {
  const html = renderLeave({ ...base, me: grace, error: "Leave service unavailable.", notice: "Requested LR-000003." });

  assert.match(html, /Grace Okafor/);
  assert.match(html, /HR administrator/);
  assert.match(html, /role="alert">Leave service unavailable\./);
  assert.match(html, /Requested LR-000003\./);
  assert.match(html, /data-view="my-leave" aria-current="page"/);
});
