import test from "node:test";
import assert from "node:assert/strict";
import {
  PeopleViewModel,
  contactsFromText,
  contactsToText,
  personBody,
} from "../../../src/People/People/wwwroot/people-view-model.js";

// ---- Fixture -------------------------------------------------------------------------------

const ann = {
  id: "ann", visibility: "full", displayName: "Annie Lee", employeeNumber: "E000001", revision: 3, login: "ann",
  profile: { id: "ann", version: 3, displayName: "Annie Lee", employmentType: "employee", status: "active", start: "2024-02-01", end: null, deleted: false },
  details: {
    legalGivenNames: "Ann Marie", familyName: "Lee", preferredName: "Annie", workEmail: "ann@work.example", workPhone: null,
    personalEmail: null, personalPhone: "0400", homeAddress: ["1 Home St", "Brisbane"], dateOfBirth: "1990-01-02",
    emergencyContacts: [{ name: "Sam Lee", relationship: "Partner", phone: "0411", email: null }],
  },
  emergencyContacts: [{ name: "Sam Lee", relationship: "Partner", phone: "0411", email: null }],
  periods: [{ type: "contractor", start: "2020-01-01", end: "2023-12-31" }, { type: "employee", start: "2024-02-01", end: null }],
};
const bo = { id: "bo", visibility: "basic", displayName: "Bo Ng", employeeNumber: "E000002" };
const pending = {
  id: "r1", state: "pending", requester: "mei", submittedAt: "2026-12-11T00:00:00Z",
  submitted: { details: { legalGivenNames: "Nina", familyName: "Novak", homeAddress: [], emergencyContacts: [] }, type: "employee", start: "2027-01-10", note: "Graduate" },
};

const login = { subject: "account-1", username: "ann.lee", email: "ann@work.example", firstSeen: "2026-12-10T00:00:00Z", suggestion: { id: "ann", displayName: "Ann Lee", employeeNumber: "E000001", revision: 3 } };

function fakeService(overrides = {}) {
  const calls = [];
  const record = (name) => async (...args) => {
    calls.push([name, ...args]);
    return overrides[name] ? overrides[name](...args) : {};
  };
  return {
    calls,
    me: async () => (calls.push(["me"]), overrides.me?.() ?? { subject: "hr", hrRights: true, isHr: true, bootstrap: false, person: null }),
    search: async (query) => (calls.push(["search", query]), overrides.search?.(query) ?? { items: [ann, bo], total: 2, page: query.page, size: 25 }),
    person: async (id) => (calls.push(["person", id]), overrides.person?.(id) ?? structuredClone(ann)),
    requests: async () => (calls.push(["requests"]), overrides.requests?.() ?? { items: [structuredClone(pending)] }),
    logins: async () => (calls.push(["logins"]), overrides.logins?.() ?? { items: [structuredClone(login)] }),
    duplicates: async (id) => (calls.push(["duplicates", id]), overrides.duplicates?.(id) ?? { items: [structuredClone(ann)] }),
    create: record("create"),
    change: record("change"),
    changePeriod: record("changePeriod"),
    rehire: record("rehire"),
    changeNumber: record("changeNumber"),
    linkLogin: record("linkLogin"),
    remove: record("remove"),
    submitRequest: record("submitRequest"),
    approve: record("approve"),
    decline: record("decline"),
    withdraw: record("withdraw"),
    loadSample: async () => (calls.push(["loadSample"]), { people: 30, facts: 40 }),
  };
}

async function ready(service = fakeService(), options = {}) {
  const vm = new PeopleViewModel(service, { today: "2026-12-11", ...options });
  await vm.initialize();
  return vm;
}

// ---- Pure helpers ----------------------------------------------------------------------------

test("emergency contacts are edited one per line as name | relationship | phone | email", () => {
  const text = contactsToText(ann.details.emergencyContacts);
  assert.equal(text, "Sam Lee | Partner | 0411 | ");
  assert.deepEqual(contactsFromText("Sam Lee | Partner | 0411\n\n Kim | | 0422 | kim@x.example "), [
    { name: "Sam Lee", relationship: "Partner", phone: "0411", email: null },
    { name: "Kim", relationship: null, phone: "0422", email: "kim@x.example" },
  ]);
});

test("a person draft becomes the API body: blanks are null, address lines are split and contacts parsed", () => {
  assert.deepEqual(
    personBody({ legalGivenNames: "Ann", familyName: "Lee", preferredName: "", homeAddress: "1 Home St\n\nBrisbane", contacts: "Sam | Partner | 0411", revision: 2 }),
    { legalGivenNames: "Ann", familyName: "Lee", preferredName: null, homeAddress: ["1 Home St", "Brisbane"], emergencyContacts: [{ name: "Sam", relationship: "Partner", phone: "0411", email: null }], revision: 2 },
  );
});

// ---- Directory ---------------------------------------------------------------------------------

test("initialising loads who the viewer is and the first page of the directory", async () => {
  const service = fakeService();
  const vm = await ready(service);

  assert.equal(vm.state.view, "directory");
  assert.equal(vm.state.me.hrRights, true);
  assert.deepEqual(vm.state.results.items.map((p) => p.displayName), ["Annie Lee", "Bo Ng"]);
  assert.deepEqual(service.calls.find((c) => c[0] === "search")[1], { text: "", status: null, page: 1, size: 25 });
});

test("searching resets to the first page, the status filter applies, and paging moves through results", async () => {
  const service = fakeService({ search: (q) => ({ items: [], total: 60, page: q.page, size: 25 }) });
  const vm = await ready(service);

  await vm.updateField("text", "lee");
  await vm.updateField("status", "departed");
  await vm.goToPage(2);
  assert.deepEqual(service.calls.filter((c) => c[0] === "search").at(-1)[1], { text: "lee", status: "departed", page: 2, size: 25 });
  await vm.updateField("text", "ann");
  assert.equal(service.calls.filter((c) => c[0] === "search").at(-1)[1].page, 1);
  await vm.goToPage(0);
  assert.equal(service.calls.filter((c) => c[0] === "search").at(-1)[1].page, 1);
});

test("a slower earlier search does not overwrite a later one", async () => {
  let release;
  const slow = new Promise((resolve) => (release = resolve));
  const service = fakeService({
    search: (q) => (q.text === "slow" ? slow.then(() => ({ items: [bo], total: 1, page: 1, size: 25 })) : { items: [ann], total: 1, page: 1, size: 25 }),
  });
  const vm = await ready(service);

  const first = vm.updateField("text", "slow");
  await vm.updateField("text", "fast");
  release();
  await first;

  assert.deepEqual(vm.state.results.items.map((p) => p.id), ["ann"]);
});

// ---- Profile -----------------------------------------------------------------------------------

test("selecting a person opens their profile", async () => {
  const service = fakeService();
  const vm = await ready(service);

  await vm.selectPerson("ann");

  assert.equal(vm.state.view, "profile");
  assert.equal(vm.state.person.displayName, "Annie Lee");
  assert.ok(service.calls.some((c) => c[0] === "person" && c[1] === "ann"));
});

test("a new person is created from the editor with its employment and opens on save", async () => {
  const service = fakeService({ create: () => ({ ...ann, id: "new" }) });
  const vm = await ready(service);

  vm.execute("new-person");
  assert.equal(vm.state.editor.kind, "create-person");
  assert.equal(vm.state.editor.draft.start, "2026-12-11");
  assert.equal(vm.state.editor.draft.employmentType, "employee");
  for (const [key, value] of Object.entries({ legalGivenNames: "Nina", familyName: "Novak", workEmail: "", contacts: "Kim | Friend | 0422" }))
    await vm.updateField(key, value);
  await vm.saveEditor();

  const [, body] = service.calls.find((c) => c[0] === "create");
  assert.equal(body.legalGivenNames, "Nina");
  assert.equal(body.workEmail, null);
  assert.equal(body.employmentType, "employee");
  assert.deepEqual(body.emergencyContacts, [{ name: "Kim", relationship: "Friend", phone: "0422", email: null }]);
  assert.equal(vm.state.editor, null);
  assert.equal(vm.state.view, "profile");
  assert.match(vm.state.notice, /Created Annie Lee/);
});

test("editing a person starts from their record and sends the revision", async () => {
  const service = fakeService();
  const vm = await ready(service);
  await vm.selectPerson("ann");

  vm.openEditor("edit");
  assert.equal(vm.state.editor.draft.homeAddress, "1 Home St\nBrisbane");
  assert.equal(vm.state.editor.draft.contacts, "Sam Lee | Partner | 0411 | ");
  await vm.updateField("preferredName", "");
  await vm.saveEditor();

  const [, id, body] = service.calls.find((c) => c[0] === "change");
  assert.equal(id, "ann");
  assert.equal(body.revision, 3);
  assert.equal(body.preferredName, null);
  assert.equal(body.dateOfBirth, "1990-01-02");
});

test("recording an end date changes the current period, and re-hiring adds one", async () => {
  const service = fakeService();
  const vm = await ready(service);
  await vm.selectPerson("ann");

  vm.openEditor("end");
  assert.equal(vm.state.editor.draft.end, "2026-12-11");
  await vm.saveEditor();
  vm.openEditor("rehire");
  await vm.updateField("employmentType", "contractor");
  await vm.saveEditor();

  const [, id, start, period] = service.calls.find((c) => c[0] === "changePeriod");
  assert.deepEqual([id, start, period], ["ann", "2024-02-01", { revision: 3, employmentType: "employee", start: "2024-02-01", end: "2026-12-11" }]);
  assert.deepEqual(service.calls.find((c) => c[0] === "rehire").slice(1), ["ann", { revision: 3, employmentType: "contractor", start: "2026-12-11" }]);
});

test("the employee number, login link and deletion each have an editor", async () => {
  const service = fakeService();
  const vm = await ready(service);
  await vm.selectPerson("ann");

  vm.openEditor("number");
  await vm.updateField("employeeNumber", "A-1");
  await vm.saveEditor();
  vm.openEditor("login");
  assert.equal(vm.state.editor.draft.loginSubject, "ann");
  await vm.updateField("loginSubject", "");
  await vm.saveEditor();
  vm.openEditor("delete");
  await vm.saveEditor();

  assert.deepEqual(service.calls.find((c) => c[0] === "changeNumber").slice(1), ["ann", { revision: 3, employeeNumber: "A-1" }]);
  assert.deepEqual(service.calls.find((c) => c[0] === "linkLogin").slice(1), ["ann", { revision: 3, loginSubject: null }]);
  assert.deepEqual(service.calls.find((c) => c[0] === "remove").slice(1), ["ann", { revision: 3 }]);
  assert.equal(vm.state.view, "directory");
});

test("a stale revision is explained and a rejected editor stays open with the server message", async () => {
  const stale = Object.assign(new Error("Stale revision."), { code: "stale_revision" });
  const duplicate = Object.assign(new Error("Duplicate work email."), { code: "duplicate_work_email" });
  let error = stale;
  const vm = await ready(fakeService({ change: () => Promise.reject(error) }));
  await vm.selectPerson("ann");

  vm.openEditor("edit");
  await vm.saveEditor();
  assert.match(vm.state.editor.error, /changed by someone else/);
  error = duplicate;
  await vm.saveEditor();
  assert.equal(vm.state.editor.error, "Duplicate work email.");
  assert.equal(vm.state.editor.saving, false);
});

// ---- Requests ----------------------------------------------------------------------------------

test("the requests view loads the queue, and anyone can submit a new request", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "requests" });

  assert.deepEqual(vm.state.requests.map((r) => r.id), ["r1"]);
  vm.execute("new-request");
  assert.equal(vm.state.editor.kind, "new-request");
  for (const [key, value] of Object.entries({ legalGivenNames: "Omar", familyName: "Odu", note: "Support officer" })) await vm.updateField(key, value);
  await vm.saveEditor();

  const [, body] = service.calls.find((c) => c[0] === "submitRequest");
  assert.deepEqual([body.legalGivenNames, body.note, body.start, body.employmentType], ["Omar", "Support officer", "2026-12-11", "employee"]);
  assert.match(vm.state.notice, /Submitted/);
});

test("reviewing a request shows likely duplicates and approves as a new person or as a re-hire", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "requests" });

  await vm.review("r1");
  assert.equal(vm.state.editor.kind, "approve");
  assert.deepEqual(vm.state.editor.duplicates.map((p) => p.id), ["ann"]);
  assert.equal(vm.state.editor.draft.familyName, "Novak");
  await vm.updateField("familyName", "Nowak");
  await vm.saveEditor();
  const [, id, approval] = service.calls.find((c) => c[0] === "approve");
  assert.equal(id, "r1");
  assert.equal(approval.as, "new");
  assert.equal(approval.corrected.familyName, "Nowak");

  await vm.review("r1");
  await vm.updateField("as", "rehire:ann");
  await vm.saveEditor();
  const rehire = service.calls.filter((c) => c[0] === "approve").at(-1)[2];
  assert.deepEqual([rehire.as, rehire.person, rehire.revision], ["rehire", "ann", 3]);
});

test("declining sends the reason and withdrawing needs no editor", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "requests" });

  vm.openDecline("r1");
  await vm.updateField("reason", "Not funded");
  await vm.saveEditor();
  await vm.withdraw("r1");

  assert.deepEqual(service.calls.find((c) => c[0] === "decline").slice(1), ["r1", { reason: "Not funded" }]);
  assert.deepEqual(service.calls.find((c) => c[0] === "withdraw").slice(1), ["r1"]);
});

// ---- Commands ----------------------------------------------------------------------------------

test("every declared command runs, including the developer sample", async () => {
  const service = fakeService();
  const vm = await ready(service);

  for (const command of ["refresh-directory", "refresh-profile", "refresh-requests", "new-person", "new-request", "load-sample-people"])
    await vm.execute(command);

  assert.ok(service.calls.some((c) => c[0] === "loadSample"));
  assert.match(vm.state.notice, /30 people/);
});

// ---- Logins waiting for HR (authentication AC-17, AC-18) ---------------------------------------

test("HR's requests view also loads the logins linked to nobody; nobody else asks for them", async () => {
  const hr = await ready(fakeService(), { view: "requests" });
  const service = fakeService({ me: () => ({ subject: "x", hrRights: false, person: null }) });
  const other = await ready(service, { view: "requests" });

  assert.equal(hr.state.logins[0].subject, "account-1");
  assert.deepEqual(other.state.logins, []);
  assert.ok(!service.calls.some(([name]) => name === "logins"));
});

test("HR confirms the suggested person, at the revision they were shown", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "requests" });

  await vm.linkSuggested("account-1");

  assert.deepEqual(service.calls.find(([name]) => name === "linkLogin"), ["linkLogin", "ann", { revision: 3, loginSubject: "account-1" }]);
  assert.match(vm.state.notice, /Linked ann\.lee to Ann Lee/);
});

test("a person changed since they were suggested is not linked, and HR is told to look again", async () => {
  const stale = () => { throw Object.assign(new Error("Stale revision."), { code: "stale_revision" }); };
  const vm = await ready(fakeService({ linkLogin: stale }), { view: "requests" });

  await vm.linkSuggested("account-1");

  assert.match(vm.state.error, /changed by someone else/);
  assert.equal(vm.state.logins.length, 1);
});

test("HR chooses another person by searching, then links them", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "requests" });

  vm.choosePerson("account-1");
  await vm.updateField("personText", "bo");
  assert.deepEqual(vm.state.editor.matches.map((p) => p.id), ["ann", "bo"]);
  await vm.updateField("person", "ann");
  await vm.saveEditor();

  assert.equal(service.calls.find(([name, query]) => name === "search" && query.text === "bo")[1].page, 1);
  assert.deepEqual(service.calls.find(([name]) => name === "linkLogin"), ["linkLogin", "ann", { revision: 3, loginSubject: "account-1" }]);
  assert.equal(vm.state.editor, null);
});

test("linking without choosing anyone is refused", async () => {
  const service = fakeService();
  const vm = await ready(service, { view: "requests" });

  vm.choosePerson("account-1");
  await vm.saveEditor();

  assert.match(vm.state.editor.error, /Choose a person/);
  assert.ok(!service.calls.some(([name]) => name === "linkLogin"));
});

test("typing in a form keeps the draft without redrawing the form under the cursor", async () => {
  const vm = await ready();
  vm.newPerson();
  let redraws = 0;
  vm.subscribe(() => redraws++);
  redraws = 0;

  await vm.updateField("workEmail", "ann@work.example");

  assert.equal(vm.state.editor.draft.workEmail, "ann@work.example");
  assert.equal(redraws, 0);
});
