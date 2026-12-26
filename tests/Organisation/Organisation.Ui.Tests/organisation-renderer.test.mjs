import test from "node:test";
import assert from "node:assert/strict";
import { renderOrganisation } from "../../../src/Organisation/Organisation/wwwroot/organisation-renderer.js";

const base = {
  view: "structure", asAt: "2026-12-09", busy: false, error: null, notice: null, editor: null,
  units: [], positions: [], placements: [], people: [], locations: [], calendars: [], links: [],
  tree: [], locationTree: [], unit: null, reportingLine: null, canChange: true,
};

test("the structure view marks heads, job shares, acting cover and vacancies, and escapes text", () => {
  const html = renderOrganisation({
    ...base,
    tree: [{
      id: "co", code: "CO", name: "<Co>", type: "company", designation: "HR", children: [],
      positions: [
        { id: "lead", code: "LEAD", title: "Lead", isHead: true, vacant: false, jobShare: true, occupants: [{ person: "bob", name: "Bob", role: "substantive" }, { person: "cat", name: "Cat", role: "substantive" }] },
        { id: "staff", code: "STAFF", title: "Staff", isHead: false, vacant: false, jobShare: false, occupants: [{ person: "dan", name: "Dan", role: "covered" }, { person: "eve", name: "Eve", role: "acting" }] },
        { id: "spare", code: "SPARE", title: "Spare", isHead: false, vacant: true, jobShare: false, occupants: [] },
      ],
    }],
  });

  assert.match(html, /&lt;Co&gt;/);
  assert.doesNotMatch(html, /<Co>/);
  for (const marker of ["Head", "Job share", "Acting", "Vacant", "HR"]) assert.match(html, new RegExp(marker));
  assert.match(html, /data-action="select-unit" data-id="co"/);
  assert.match(html, /data-action="select-person" data-id="eve"/);
  assert.match(html, /type="date"[^>]*data-field="asAt"[^>]*value="2026-12-09"|value="2026-12-09"[^>]*data-field="asAt"/);
});

test("the reporting-line view lists each step and the managers", () => {
  const html = renderOrganisation({
    ...base, view: "reporting-line",
    reportingLine: {
      person: { id: "dan", name: "Dan" },
      managingPosition: { code: "CEO", title: "Chief" }, managers: [{ id: "ann", name: "Ann" }],
      steps: [{ position: { code: "LEAD", title: "Lead" }, reason: "unitHead", vacant: true }],
    },
  });

  assert.match(html, /Unit head: Lead \(LEAD\), vacant, so the line escalates/);
  assert.match(html, /Ann/);
});

test("a person with no manager is told so plainly", () => {
  const html = renderOrganisation({
    ...base, view: "reporting-line",
    reportingLine: { person: { id: "ann", name: "Ann" }, managingPosition: null, managers: [], steps: [] },
  });

  assert.match(html, /no manager/i);
});

test("the locations view flags a retired calendar that needs attention", () => {
  const html = renderOrganisation({
    ...base, view: "locations",
    locationTree: [{ id: "par", code: "PAR", name: "Paris", type: "site", calendar: "Old France", inherited: false, needsAttention: true, unitNames: [], children: [] }],
  });

  assert.match(html, /Needs attention/);
});

test("the location editor offers inactive calendars marked as inactive and hides retired ones", () => {
  const html = renderOrganisation({
    ...base,
    calendars: [
      { id: "aus", name: "Aussie", isActive: true, isRetired: false },
      { id: "nz", name: "Kiwi", isActive: false, isRetired: false },
      { id: "old", name: "Old France", isActive: true, isRetired: true },
    ],
    editor: { resource: "locations", mode: "create", draft: { code: "", name: "", type: "site", parent: null, address: null, timeZone: null, calendar: null, effectiveFrom: "2026-12-09" }, error: null },
  });

  assert.match(html, />Aussie</);
  assert.match(html, />Kiwi \(inactive\)</);
  assert.doesNotMatch(html, /Old France/);
});

test("an open editor shows its error and the fields for its resource", () => {
  const html = renderOrganisation({
    ...base,
    editor: { resource: "units", mode: "create", draft: { code: "", name: "", type: "team", parent: null, designation: null, effectiveFrom: "2026-12-09" }, error: "Duplicate code." },
  });

  assert.match(html, /id="editor-form"/);
  assert.match(html, /Duplicate code\./);
  assert.match(html, /data-field="code"/);
  assert.match(html, /data-field="effectiveFrom"/);
});

test("the placement editor offers only people People knows, plus the person a placement being changed already names", () => {
  const people = [
    { id: "ann", name: "Ann Lee", standing: "known" },
    { id: "dee", name: "Dee Fox (deleted)", standing: "deleted" },
    { id: "gus", name: "Gus Ray (unknown to People)", standing: "unknownToPeople" },
  ];
  const draft = { person: null, position: null, location: null, fte: 1, type: "substantive", covers: null, isPrimary: true, start: "2026-12-09" };

  const create = renderOrganisation({ ...base, people, editor: { resource: "placements", mode: "create", draft, error: null } });
  assert.match(create, />Ann Lee</);
  assert.doesNotMatch(create, /Dee Fox/);
  assert.doesNotMatch(create, /Gus Ray/);

  const change = renderOrganisation({ ...base, people, editor: { resource: "placements", mode: "change", draft: { ...draft, person: "dee" }, error: null } });
  assert.match(change, /<option value="dee" selected>Dee Fox \(deleted\)</);
  assert.doesNotMatch(change, /Gus Ray/);
});

test("a reader sees every view without a way to change it", () => {
  const position = { id: "lead", code: "LEAD", title: "Lead", fte: 1, isHead: true, vacant: true, jobShare: false, occupants: [] };
  const placement = { id: "p1", start: "2026-01-01", end: null, details: { person: "bob", position: "lead", location: "bne", fte: 1, type: "substantive", isPrimary: true } };
  const unit = { id: "co", code: "CO", name: "Co", type: "company", designation: null, children: [], positions: [position], placements: [placement], links: [{ unit: "co", location: "bne", from: "2026-01-01", to: null }] };
  const location = { id: "bne", code: "BNE", name: "Brisbane", type: "site", calendar: null, needsAttention: false, unitNames: [], children: [] };
  const changes = /data-action="(new|edit|correct|close|unlink|new-placement)"/;

  for (const shown of [{ view: "structure" }, { view: "structure", tree: [unit] }, { view: "unit", unit }, { view: "locations", locationTree: [location] }]) {
    assert.doesNotMatch(renderOrganisation({ ...base, ...shown, canChange: false }), changes);
    assert.match(renderOrganisation({ ...base, ...shown }), changes);
  }
});

// Two buildings each have a Level 10, so the name alone does not say which.
const buildings = [
  { id: "t2-10", details: { code: "T2-10", name: "Level 10", parent: "t2" } },
  { id: "t1-10", details: { code: "T1-10", name: "Level <10>", parent: "t1" } },
  { id: "t2", details: { code: "T2", name: "Tower Two", parent: "bne" } },
  { id: "t1", details: { code: "T1", name: "Tower One", parent: "bne" } },
  { id: "bne", details: { code: "BNE", name: "Brisbane", parent: null } },
];

test("the unit view shows the full path of linked locations and of each placement's location", () => {
  const unit = {
    id: "co", code: "CO", name: "Co", type: "company", designation: null, children: [], positions: [],
    placements: [{ id: "p1", start: "2026-01-01", end: null, details: { person: "bob", position: "lead", location: "t2-10", fte: 1, type: "substantive", isPrimary: true } }],
    links: [{ unit: "co", location: "t1-10", from: "2025-01-01", to: null }],
  };

  const html = renderOrganisation({ ...base, view: "unit", unit, locations: buildings });

  assert.match(html, /<li>Brisbane › Tower One › Level &lt;10&gt; from 2025-01-01/);
  assert.match(html, /<td>Brisbane › Tower Two › Level 10<\/td>/);
});

test("every location choice shows the full path and code, sorted by path", () => {
  const drafts = { placements: "location", "unit-locations": "location", locations: "parent" };

  for (const [resource, field] of Object.entries(drafts)) {
    const html = renderOrganisation({ ...base, locations: buildings, editor: { resource, mode: "create", draft: {}, error: null } });
    const select = html.match(new RegExp(`<select data-field="${field}"[\\s\\S]*?</select>`))[0];
    const choices = [...select.matchAll(/<option value="[^"]+"[^>]*>([^<]*)</g)].map((match) => match[1]);

    assert.deepEqual(choices, [
      "Brisbane (BNE)",
      "Brisbane › Tower One (T1)",
      "Brisbane › Tower One › Level &lt;10&gt; (T1-10)",
      "Brisbane › Tower Two (T2)",
      "Brisbane › Tower Two › Level 10 (T2-10)",
    ], resource);
  }
});
