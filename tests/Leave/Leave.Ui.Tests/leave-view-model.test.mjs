import test from "node:test";
import assert from "node:assert/strict";
import { LeaveViewModel, requestBody } from "../../../src/Leave/Leave/wwwroot/leave-view-model.js";

// ---- Fixture -------------------------------------------------------------------------------

const pending = { id: "r1", number: "LR-000001", person: "liam", type: "ANNUAL", from: "2027-01-04", to: "2027-01-08", partDayHours: null, deduction: 38, status: "requested", revision: 1 };
const approved = { ...pending, id: "r2", number: "LR-000002", status: "approved", revision: 2 };
const liamLeave = {
  person: "liam", displayName: "Liam O'Brien",
  balances: [{ type: "ANNUAL", typeName: "Annual leave", balance: 120, projected: 82, ledger: [{ kind: "opening", date: "2026-01-01", amount: 53.2, reason: "Opening balance" }] }],
  requests: [pending, approved],
};
const annual = { code: "ANNUAL", settings: { name: "Annual leave", annualRateAtFullTime: 152, negativeLimit: 0, requiresApproval: true, isActive: true }, revision: 4 };

function fakeService(overrides = {}) {
  const calls = [];
  const answer = (name, fallback) => async (...args) => (calls.push([name, ...args]), overrides[name] ? overrides[name](...args) : structuredClone(fallback));
  return {
    calls,
    me: answer("me", { subject: "liam.obrien", person: { id: "liam", displayName: "Liam O'Brien" }, isHrAdministrator: false }),
    myLeave: answer("myLeave", { linked: true, leave: liamLeave }),
    preview: answer("preview", { deduction: 38, projectedBalance: 82, remaining: 44 }),
    submit: answer("submit", { ...pending, number: "LR-000003" }),
    approve: answer("approve", {}),
    decline: answer("decline", {}),
    cancel: answer("cancel", {}),
    approvals: answer("approvals", { items: [{ request: pending, displayName: "Liam O'Brien", projectedBalance: 82, goesToHr: false }] }),
    units: answer("units", { items: [{ id: "pay", name: "Payroll" }, { id: "sup", name: "Customer Support" }] }),
    whosAway: answer("whosAway", { items: [{ person: "jack", displayName: "Jack Wilson", request: pending }] }),
    leaveTypes: answer("leaveTypes", { items: [annual] }),
    changeLeaveType: answer("changeLeaveType", {}),
    people: answer("people", { items: [{ id: "liam", displayName: "Liam O'Brien" }] }),
    personLeave: answer("personLeave", liamLeave),
    openingBalance: answer("openingBalance", {}),
    adjust: answer("adjust", {}),
    hoursPerDay: answer("hoursPerDay", {}),
    loadSample: answer("loadSample", { position: 120 }),
  };
}

const hrMe = { subject: "grace.okafor", person: { id: "grace", displayName: "Grace Okafor" }, isHrAdministrator: true };

async function ready(service = fakeService(), options = {}) {
  const vm = new LeaveViewModel(service, { today: "2026-12-19", ...options });
  await vm.initialize();
  return vm;
}

// ---- My leave ------------------------------------------------------------------------------

test("my leave loads who the viewer is and their balances and requests", async () => {
  const vm = await ready();

  assert.equal(vm.state.me.person.displayName, "Liam O'Brien");
  assert.equal(vm.state.mine.leave.balances[0].projected, 82);
  assert.equal(vm.state.busy, false);
});

test("an unlinked login keeps the server's message", async () => {
  const vm = await ready(fakeService({ myLeave: () => ({ linked: false, message: "Your login isn't linked to a person" }) }));

  assert.equal(vm.state.mine.linked, false);
  assert.equal(vm.state.mine.message, "Your login isn't linked to a person");
});

test("a part-day request body covers one day; whole days send no hours", () => {
  assert.deepEqual(requestBody({ type: "ANNUAL", from: "2027-01-05", to: "2027-01-09", partDayHours: "3.5" }), { type: "ANNUAL", from: "2027-01-05", to: "2027-01-05", partDayHours: 3.5 });
  assert.deepEqual(requestBody({ type: "PERSONAL", from: "2027-01-05", to: "2027-01-09", partDayHours: "" }), { type: "PERSONAL", from: "2027-01-05", to: "2027-01-09", partDayHours: null });
});

test("a new request previews its deduction and projected balance as fields change", async () => {
  const service = fakeService();
  const vm = await ready(service);

  vm.newRequest();
  await vm.updateField("to", "2027-01-08");

  assert.deepEqual(service.calls.at(-1), ["preview", { type: "ANNUAL", from: "2026-12-19", to: "2027-01-08", partDayHours: null }]);
  assert.deepEqual(vm.state.preview, { deduction: 38, projectedBalance: 82, remaining: 44 });
});

test("a refused preview explains why without closing the form", async () => {
  const refuse = () => { throw Object.assign(new Error("You already have leave on one of those days."), { code: "overlap" }); };
  const vm = await ready(fakeService({ preview: refuse }));

  vm.newRequest();
  await vm.updateField("from", "2027-01-05");

  assert.equal(vm.state.previewError, "You already have leave on one of those days.");
  assert.equal(vm.state.editor.kind, "request");
});

test("submitting a request names its number and reloads my leave", async () => {
  const service = fakeService();
  const vm = await ready(service);
  vm.newRequest();

  await vm.saveEditor();

  assert.equal(vm.state.notice, "Requested LR-000003.");
  assert.equal(vm.state.editor, null);
  assert.equal(service.calls.filter(([name]) => name === "myLeave").length, 2);
});

test("a refused submission keeps the form open with the reason", async () => {
  const vm = await ready(fakeService({ submit: () => { throw new Error("This would take the projected balance below the leave type's limit."); } }));
  vm.newRequest();

  await vm.saveEditor();

  assert.equal(vm.state.error, "This would take the projected balance below the leave type's limit.");
  assert.equal(vm.state.editor.kind, "request");
});

test("cancelling my request sends its revision", async () => {
  const service = fakeService();
  const vm = await ready(service);

  await vm.cancel("r2");

  assert.ok(service.calls.some((call) => JSON.stringify(call) === JSON.stringify(["cancel", "r2", 2])));
  assert.equal(vm.state.notice, "Cancelled LR-000002.");
});

// ---- Approvals -----------------------------------------------------------------------------

test("approving from the queue sends the request's revision", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "approvals" });

  await vm.approve("r1");

  assert.ok(service.calls.some((call) => JSON.stringify(call) === JSON.stringify(["approve", "r1", 1])));
  assert.equal(vm.state.notice, "Approved LR-000001.");
});

test("declining opens a form for the reason and sends it", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "approvals" });

  vm.openDecline("r1");
  await vm.updateField("reason", "Cover needed");
  await vm.saveEditor();

  assert.ok(service.calls.some((call) => JSON.stringify(call) === JSON.stringify(["decline", "r1", 1, "Cover needed"])));
  assert.equal(vm.state.notice, "Declined LR-000001.");
});

// ---- Who's away ----------------------------------------------------------------------------

test("who's away picks the first unit and the next four weeks, and reloads when the range changes", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "whos-away" });

  assert.deepEqual(service.calls.find(([name]) => name === "whosAway"), ["whosAway", { unit: "pay", from: "2026-12-19", to: "2027-01-16" }]);
  await vm.updateField("unit", "sup");

  assert.deepEqual(service.calls.at(-1), ["whosAway", { unit: "sup", from: "2026-12-19", to: "2027-01-16" }]);
  assert.equal(vm.state.away[0].displayName, "Jack Wilson");
});

// ---- Administration ------------------------------------------------------------------------

test("administration loads types and people for HR administrators only", async () => {
  const hr = await ready(fakeService({ me: () => hrMe }), { view: "administration" });
  const service = fakeService();
  const other = await ready(service, { view: "administration" });

  assert.equal(hr.state.types[0].code, "ANNUAL");
  assert.equal(hr.state.people[0].displayName, "Liam O'Brien");
  assert.ok(!service.calls.some(([name]) => name === "leaveTypes" || name === "people"));
  assert.deepEqual(other.state.types, []);
});

test("changing a leave type sends its revision and settings", async () => {
  const service = fakeService({ me: () => hrMe });
  const vm = await ready(service, { view: "administration" });

  vm.openEditor("type", "ANNUAL");
  await vm.updateField("negativeLimit", "38");
  await vm.saveEditor();

  assert.deepEqual(service.calls.find(([name]) => name === "changeLeaveType"),
    ["changeLeaveType", "ANNUAL", { revision: 4, name: "Annual leave", annualRateAtFullTime: 152, negativeLimit: 38, requiresApproval: true, isActive: true }]);
});

test("selecting a person shows their leave, and balance changes go to that person", async () => {
  const service = fakeService({ me: () => hrMe });
  const vm = await ready(service, { view: "administration" });

  await vm.selectPerson("liam");
  vm.openEditor("adjust");
  await vm.updateField("hours", "-7.6");
  await vm.updateField("reason", "Correction");
  await vm.saveEditor();
  vm.openEditor("opening");
  await vm.updateField("hours", "40");
  await vm.saveEditor();
  vm.openEditor("hours");
  await vm.updateField("hours", "8");
  await vm.saveEditor();

  assert.equal(vm.state.person.displayName, "Liam O'Brien");
  assert.deepEqual(service.calls.find(([name]) => name === "adjust"), ["adjust", "liam", { type: "ANNUAL", date: "2026-12-19", hours: -7.6, reason: "Correction" }]);
  assert.deepEqual(service.calls.find(([name]) => name === "openingBalance"), ["openingBalance", "liam", { type: "ANNUAL", hours: 40 }]);
  assert.deepEqual(service.calls.find(([name]) => name === "hoursPerDay"), ["hoursPerDay", "liam", { effective: "2026-12-19", hours: 8 }]);
});

// ---- Shell commands ------------------------------------------------------------------------

test("shell commands refresh, start a request and load the sample", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "approvals" });

  await vm.execute("new-leave-request");
  assert.equal(vm.state.view, "my-leave");
  assert.equal(vm.state.editor.kind, "request");

  await vm.execute("load-sample-leave");
  assert.ok(service.calls.some(([name]) => name === "loadSample"));
  assert.equal(vm.state.notice, "Sample leave loaded.");
});

test("the shell's new request says why none can be made, and opens the form once it can", async () => {
  let requestsBlocked = "Leave is waiting for working days from Calendar.";
  const vm = await ready(fakeService({ myLeave: () => ({ linked: true, leave: liamLeave, requestsBlocked }) }), { view: "approvals" });

  await vm.execute("new-leave-request");
  assert.equal(vm.state.editor, null);
  assert.equal(vm.state.notice, "Leave is waiting for working days from Calendar.");

  requestsBlocked = null;
  await vm.execute("new-leave-request");
  assert.equal(vm.state.editor.kind, "request");
  assert.equal(vm.state.notice, null);
});

test("the shell's new request tells someone who isn't linked why, or why their leave could not load", async () => {
  const unlinked = await ready(fakeService({ myLeave: () => ({ linked: false, message: "Your login isn't linked to a person" }) }));
  const failing = await ready(fakeService({ myLeave: () => { throw new Error("Leave service unavailable."); } }));

  await unlinked.execute("new-leave-request");
  await failing.execute("new-leave-request");

  assert.deepEqual([unlinked.state.editor, unlinked.state.notice], [null, "Your login isn't linked to a person"]);
  assert.deepEqual([failing.state.editor, failing.state.error], [null, "Leave service unavailable."]);
});

test("the sample says which part was loaded when Leave follows People", async () => {
  const noticeFor = async (skipped) => {
    const vm = await ready(fakeService({ loadSample: () => ({ position: 120, skipped }) }));
    await vm.execute("load-sample-leave");
    return vm.state.notice;
  };

  assert.equal(await noticeFor(null), "Sample leave loaded.");
  assert.equal(await noticeFor(0), "Sample opening balances loaded, and sample requests where working days are known.");
  assert.equal(await noticeFor(1), "Sample opening balances loaded, and sample requests where working days are known. Skipped 1 sample person Leave doesn't know from People.");
  assert.equal(await noticeFor(26), "Sample opening balances loaded, and sample requests where working days are known. Skipped 26 sample people Leave doesn't know from People.");
});

test("a failed load shows the error and stops loading", async () => {
  const vm = await ready(fakeService({ myLeave: () => { throw new Error("Leave service unavailable."); } }));

  assert.equal(vm.state.error, "Leave service unavailable.");
  assert.equal(vm.state.busy, false);
});

// ---- Typing --------------------------------------------------------------------------------

/** What each notification after now says has changed. */
function changesFrom(vm) {
  const changes = [];
  vm.subscribe((_, changed) => changes.push(changed));
  changes.length = 0;
  return changes;
}

test("typing in a form keeps the draft without redrawing the form under the cursor", async () => {
  const vm = await ready(fakeService({ me: () => hrMe }), { view: "administration" });
  vm.openEditor("type", "ANNUAL");
  const changes = changesFrom(vm);

  await vm.updateField("name", "Holiday");

  assert.equal(vm.state.editor.draft.name, "Holiday");
  assert.deepEqual(changes, []);
});

test("typing in the request form says that only the preview changed", async () => {
  const vm = await ready();
  vm.newRequest();
  const changes = changesFrom(vm);

  await vm.updateField("partDayHours", "3.5");

  assert.equal(vm.state.editor.draft.partDayHours, "3.5");
  assert.deepEqual(changes, [{ preview: { deduction: 38, projectedBalance: 82, remaining: 44 }, previewError: null }]);
});
