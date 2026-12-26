import test from "node:test";
import assert from "node:assert/strict";
import {
  OrganisationViewModel,
  structureTree,
  locationPaths,
  locationTree,
  stepLabel,
} from "../../../src/Organisation/Organisation/wwwroot/organisation-view-model.js";

// ---- Fixture: Company → Team, a job-shared head, acting cover and a vacancy ----------------

const unit = (id, code, parent = null, designation = null) => ({
  id, revision: 1, details: { code, name: code + " name", type: parent ? "team" : "company", parent, designation },
});
const position = (id, code, unitId, isHead = false, fte = 1) => ({
  id, revision: 1, details: { code, title: code + " title", fte, unit: unitId, isHead, reportsTo: null },
});
const placement = (id, person, positionId, extra = {}) => ({
  id, revision: 1, start: "2026-01-01", end: null,
  details: { person, position: positionId, location: "bne", fte: 1, type: "substantive", covers: null, isPrimary: true, ...extra },
});

const data = {
  units: [unit("co", "CO"), unit("team", "TEAM", "co", "HR")],
  positions: [
    position("ceo", "CEO", "co", true),
    position("lead", "LEAD", "team", true),
    position("staff", "STAFF", "team"),
    position("spare", "SPARE", "team"),
  ],
  placements: [
    placement("p-ceo", "ann", "ceo"),
    placement("p-lead1", "bob", "lead", { fte: 0.5 }),
    placement("p-lead2", "cat", "lead", { fte: 0.5 }),
    placement("p-staff", "dan", "staff"),
    placement("p-act", "eve", "staff", { type: "acting", covers: "p-staff", isPrimary: false }),
  ],
  people: [
    { id: "ann", name: "Ann" }, { id: "bob", name: "Bob" }, { id: "cat", name: "Cat" },
    { id: "dan", name: "Dan" }, { id: "eve", name: "Eve" },
  ],
  locations: [
    { id: "bne", revision: 1, needsAttention: false, effectiveCalendar: "aus", units: ["co", "team"], details: { code: "BNE", name: "Brisbane", type: "site", parent: null, calendar: "aus" } },
    { id: "f1", revision: 1, needsAttention: false, effectiveCalendar: "aus", units: [], details: { code: "F1", name: "Floor 1", type: "floor", parent: "bne", calendar: null } },
    { id: "par", revision: 1, needsAttention: true, effectiveCalendar: "old", units: [], details: { code: "PAR", name: "Paris", type: "site", parent: null, calendar: "old" } },
  ],
  calendars: [
    { id: "aus", name: "Aussie", isActive: true, isRetired: false },
    { id: "old", name: "Old France", isActive: true, isRetired: true },
  ],
  links: [{ unit: "team", location: "bne", from: "2026-01-01", to: null }],
};

function fakeService(overrides = {}) {
  const calls = [];
  const service = {
    calls,
    async list(resource, asAt) {
      calls.push(["list", resource, asAt]);
      return structuredClone(data[resource === "unit-locations" ? "links" : resource]);
    },
    async people() { return structuredClone(data.people); },
    async me() { return { canChange: true }; },
    async calendars() { return structuredClone(data.calendars); },
    async history(resource, id) {
      calls.push(["history", resource, id]);
      return { id, revision: 1, versions: [{ from: "2026-01-01", to: "9999-12-31", details: data.units.find((u) => u.id === id)?.details }] };
    },
    async create(resource, body) { calls.push(["create", resource, body]); return { id: "new" }; },
    async change(resource, id, body) { calls.push(["change", resource, id, body]); return { id }; },
    async correct(resource, id, from, body) { calls.push(["correct", resource, id, from, body]); return { id }; },
    async close(resource, id, body) { calls.push(["close", resource, id, body]); return { id }; },
    async link(body) { calls.push(["link", body]); },
    async unlink(body) { calls.push(["unlink", body]); },
    async reportingLine(person, asAt) {
      calls.push(["reportingLine", person, asAt]);
      return {
        person: { id: person, name: "Dan" }, asAt,
        managingPosition: { id: "ceo", code: "CEO", title: "CEO title" },
        managers: [{ id: "ann", name: "Ann" }],
        steps: [
          { position: { id: "lead", code: "LEAD", title: "LEAD title" }, reason: "unitHead", vacant: true },
          { position: { id: "ceo", code: "CEO", title: "CEO title" }, reason: "headAbove", vacant: false },
        ],
      };
    },
    async loadSample() { calls.push(["loadSample"]); return { units: 11, people: 25 }; },
    ...overrides,
  };
  return service;
}

const people = new Map(data.people.map((p) => [p.id, p.name]));

// ---- Pure presentation logic ---------------------------------------------------------------

test("a location's path names every place above it, largest first", () => {
  const place = (id, name, parent) => ({ id, details: { name, parent } });

  const paths = locationPaths([place("l10", "Level 10", "t1"), place("bne", "Brisbane", null), place("t1", "Tower One", "bne")]);

  assert.equal(paths.get("l10"), "Brisbane › Tower One › Level 10");
  assert.equal(paths.get("bne"), "Brisbane");
});

test("a location's path starts at the highest place open on the date", () => {
  const paths = locationPaths([
    { id: "l10", details: { name: "Level 10", parent: "t1" } },
    { id: "t1", details: { name: "Tower One", parent: "closed" } },
  ]);

  assert.equal(paths.get("l10"), "Tower One › Level 10");
});

test("an open unit names its locations by their full path", async () => {
  const service = fakeService({
    async list(resource) {
      if (resource === "unit-locations") return [{ unit: "team", location: "f1", from: "2026-01-01", to: null }];
      return structuredClone(data[resource]);
    },
  });
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  vm.set({ unitId: "team" });

  await vm.refresh();

  assert.deepEqual(vm.state.unit.locations, ["Brisbane › Floor 1"]);
});

test("the structure tree nests units and lists heads first with job shares, acting cover and vacancies", () => {
  const [company] = structureTree(data.units, data.positions, data.placements, people);

  assert.equal(company.code, "CO");
  const [team] = company.children;
  assert.equal(team.designation, "HR");
  assert.deepEqual(team.positions.map((p) => p.code), ["LEAD", "SPARE", "STAFF"]);
  const [lead, spare, staff] = team.positions;
  assert.equal(lead.isHead, true);
  assert.equal(lead.jobShare, true);
  assert.deepEqual(lead.occupants.map((o) => o.name), ["Bob", "Cat"]);
  assert.equal(spare.vacant, true);
  assert.deepEqual(staff.occupants.map((o) => [o.name, o.role]), [["Dan", "covered"], ["Eve", "acting"]]);
});

test("the location tree marks an inactive calendar by name", () => {
  const calendars = [{ id: "aus", name: "Aussie", isActive: false, isRetired: false }, data.calendars[1]];
  const [brisbane] = locationTree(data.locations, calendars, new Map());
  assert.equal(brisbane.calendar, "Aussie (inactive)");
  assert.equal(brisbane.children[0].calendar, "Aussie (inactive)");
});

test("the location tree shows own and inherited calendars and flags retired ones", () => {
  const units = new Map(data.units.map((u) => [u.id, u.details.name]));
  const [brisbane, paris] = locationTree(data.locations, data.calendars, units);

  assert.deepEqual([brisbane.calendar, brisbane.inherited, brisbane.unitNames], ["Aussie", false, ["CO name", "TEAM name"]]);
  const [floor] = brisbane.children;
  assert.deepEqual([floor.calendar, floor.inherited], ["Aussie", true]);
  assert.deepEqual([paris.calendar, paris.needsAttention], ["Old France", true]);
});

test("reporting-line steps read as sentences", () => {
  assert.equal(stepLabel({ position: { code: "LEAD", title: "Lead" }, reason: "unitHead", vacant: true }), "Unit head: Lead (LEAD), vacant, so the line escalates");
  assert.equal(stepLabel({ position: { code: "CDO", title: "Chief Data Officer" }, reason: "explicitReportsTo", vacant: false }), "Explicit reports to: Chief Data Officer (CDO)");
  assert.equal(stepLabel({ position: { code: "DIR", title: "Director" }, reason: "headAbove", vacant: false }), "Head above: Director (DIR)");
});

// ---- View model --------------------------------------------------------------------------

test("initialising loads everything as at today and builds the tree", async () => {
  const service = fakeService();
  const vm = new OrganisationViewModel(service, { view: "structure", today: "2026-12-09" });

  await vm.initialize();

  assert.equal(vm.state.asAt, "2026-12-09");
  assert.deepEqual(service.calls.filter((c) => c[0] === "list").map((c) => c[2]), Array(5).fill("2026-12-09"));
  assert.equal(vm.state.tree[0].code, "CO");
  assert.equal(vm.state.busy, false);
});

test("changing the as-at date reloads, and a slower earlier load cannot overwrite a newer one", async () => {
  let release;
  const slow = new Promise((resolve) => (release = resolve));
  const service = fakeService({
    async list(resource, asAt) {
      if (asAt === "2026-01-01") await slow;
      return structuredClone(asAt === "2026-01-01" ? [] : data[resource === "unit-locations" ? "links" : resource]);
    },
  });
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });

  const older = vm.setAsAt("2026-01-01");
  await vm.setAsAt("2026-06-01");
  release();
  await older;

  assert.equal(vm.state.asAt, "2026-06-01");
  assert.equal(vm.state.tree.length, 1);
});

test("selecting a unit opens the unit view with its positions, placements and locations", async () => {
  const vm = new OrganisationViewModel(fakeService(), { today: "2026-12-09" });
  await vm.initialize();

  vm.selectUnit("team");

  assert.equal(vm.state.view, "unit");
  assert.equal(vm.state.unit.code, "TEAM");
  assert.deepEqual(vm.state.unit.positions.map((p) => p.code), ["LEAD", "SPARE", "STAFF"]);
  assert.deepEqual(vm.state.unit.locations, ["Brisbane"]);
  assert.equal(vm.state.unit.placements.length, 4);
});

test("selecting a person loads their reporting line as at the chosen date", async () => {
  const service = fakeService();
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();

  await vm.selectPerson("dan");

  assert.equal(vm.state.view, "reporting-line");
  assert.deepEqual(service.calls.at(-1), ["reportingLine", "dan", "2026-12-09"]);
  assert.deepEqual(vm.state.reportingLine.managers.map((m) => m.name), ["Ann"]);
  await vm.setAsAt("2027-01-01");
  assert.deepEqual(service.calls.at(-1), ["reportingLine", "dan", "2027-01-01"]);
});

test("a new unit is created from the as-at date and the view reloads", async () => {
  const service = fakeService();
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();

  vm.newRecord("units");
  vm.updateField("code", "OPS");
  vm.updateField("name", "Operations");
  vm.updateField("type", "department");
  vm.updateField("parent", "co");
  await vm.saveEditor();

  assert.deepEqual(service.calls.find((c) => c[0] === "create"), ["create", "units", { code: "OPS", name: "Operations", type: "department", parent: "co", designation: null, effectiveFrom: "2026-12-09" }]);
  assert.equal(vm.state.editor, null);
  assert.ok(service.calls.filter((c) => c[0] === "list").length > 5);
});

test("editing sends a change from a date with the revision, or corrects the version in force", async () => {
  const service = fakeService();
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();

  vm.editRecord("units", "team");
  vm.updateField("name", "Renamed");
  vm.updateField("effectiveFrom", "2027-01-01");
  await vm.saveEditor();
  const [, , id, body] = service.calls.find((c) => c[0] === "change");
  assert.equal(id, "team");
  assert.deepEqual([body.name, body.revision, body.effectiveFrom], ["Renamed", 1, "2027-01-01"]);

  await vm.editRecord("units", "team", { mode: "correct" });
  vm.updateField("code", "TEAM1");
  await vm.saveEditor();
  const correction = service.calls.find((c) => c[0] === "correct");
  assert.deepEqual([correction[2], correction[3], correction[4].code, correction[4].revision], ["team", "2026-01-01", "TEAM1", 1]);
});

test("closing a record asks for its last day and sends the revision", async () => {
  const service = fakeService();
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();

  vm.closeRecord("positions", "spare");
  vm.updateField("lastDay", "2026-12-31");
  await vm.saveEditor();

  assert.deepEqual(service.calls.find((c) => c[0] === "close"), ["close", "positions", "spare", { revision: 1, lastDay: "2026-12-31" }]);
});

test("a rejected save keeps the editor open with the server's message", async () => {
  const service = fakeService({
    async create() { throw Object.assign(new Error("Duplicate code."), { code: "duplicate_code", status: 400 }); },
  });
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();
  vm.newRecord("units");

  await vm.saveEditor();

  assert.equal(vm.state.editor.error, "Duplicate code.");
});

test("a stale revision explains that someone else changed the record", async () => {
  const service = fakeService({
    async change() { throw Object.assign(new Error("Stale revision."), { code: "stale_revision", status: 409 }); },
  });
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();
  vm.editRecord("units", "team");

  await vm.saveEditor();

  assert.match(vm.state.editor.error, /changed by someone else/);
});

test("a new placement defaults to a primary substantive placement starting on the as-at date", async () => {
  const service = fakeService();
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();

  vm.newRecord("placements", { position: "spare" });
  vm.updateField("person", "dan");
  vm.updateField("location", "bne");
  await vm.saveEditor();

  const [, resource, body] = service.calls.find((c) => c[0] === "create");
  assert.equal(resource, "placements");
  assert.deepEqual(body, { person: "dan", position: "spare", location: "bne", fte: 1, type: "substantive", covers: null, isPrimary: true, start: "2026-12-09", end: null });
});

test("declared shell commands drive the view model, including the developer sample", async () => {
  const service = fakeService();
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();

  await vm.execute("load-sample-organisation");
  assert.ok(service.calls.some((c) => c[0] === "loadSample"));
  assert.match(vm.state.notice, /sample organisation/i);

  await vm.execute("new-unit");
  assert.equal(vm.state.editor.resource, "units");
  await vm.execute("new-location");
  assert.equal(vm.state.editor.resource, "locations");
  await vm.execute("unknown-command");
});

test("choosing a person in the reporting-line picker loads their line", async () => {
  const service = fakeService();
  const vm = new OrganisationViewModel(service, { view: "reporting-line", today: "2026-12-09" });
  await vm.initialize();

  await vm.updateField("personId", "eve");

  assert.deepEqual(service.calls.at(-1), ["reportingLine", "eve", "2026-12-09"]);
  assert.equal(vm.state.personId, "eve");
});

test("the sample notice says how many placements it skipped for people People does not know", async () => {
  const service = fakeService({ async loadSample() { return { units: 11, people: 3, skipped: 4 }; } });
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();

  await vm.execute("load-sample-organisation");
  assert.match(vm.state.notice, /skipped 4 placements for people People does not know/);

  const plain = new OrganisationViewModel(fakeService(), { today: "2026-12-09" });
  await plain.initialize();
  await plain.execute("load-sample-organisation");
  assert.doesNotMatch(plain.state.notice, /skipped/);
});

// ---- Who may change Organisation (authentication AC-21) ---------------------------------------

test("someone who may not change Organisation is told to ask HR, and no form opens", async () => {
  const service = fakeService({ async me() { return { canChange: false }; } });
  const vm = new OrganisationViewModel(service, { today: "2026-12-09" });
  await vm.initialize();

  for (const command of ["new-unit", "new-position", "new-placement", "new-location", "load-sample-organisation"]) {
    vm.set({ error: null });
    await vm.execute(command);
    assert.match(vm.state.error, /Only HR can change Organisation/, command);
  }
  assert.equal(vm.state.editor, null);
  assert.ok(!service.calls.some(([name]) => name === "loadSample"));
  assert.equal(vm.state.tree.length, 1);
});

test("someone who may change Organisation gets the form", async () => {
  const vm = new OrganisationViewModel(fakeService(), { today: "2026-12-09" });
  await vm.initialize();

  await vm.execute("new-unit");

  assert.equal(vm.state.editor.resource, "units");
});

test("typing in a form keeps the draft without redrawing the form under the cursor", async () => {
  const vm = new OrganisationViewModel(fakeService(), { today: "2026-12-09" });
  await vm.initialize();
  vm.newRecord("units");
  let redraws = 0;
  vm.subscribe(() => redraws++);
  redraws = 0;

  vm.updateField("name", "Payroll");

  assert.equal(vm.state.editor.draft.name, "Payroll");
  assert.equal(redraws, 0);
});
