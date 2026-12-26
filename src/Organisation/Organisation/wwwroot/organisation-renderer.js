// Pure HTML rendering of view-model state; every action is a data-action, every input a data-field.
import { calendarLabel, locationPaths, stepLabel } from "./organisation-view-model.js";

export const escapeHtml = (value) =>
  String(value ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
const e = escapeHtml;

const viewTitles = { structure: "Structure", unit: "Unit", locations: "Locations", "reporting-line": "Reporting line" };
const roleLabels = { acting: "Acting", covered: "Covered by acting", substantive: "" };
const badge = (text, kind = "") => `<span class="badge ${kind}">${e(text)}</span>`;
const button = (action, label, attributes = "") =>
  `<button type="button" data-action="${action}" ${attributes}>${e(label)}</button>`;
/** Buttons that change something: only for people who may (the API refuses everyone else too). */
const changeButton = (state) => (state.canChange ? button : () => "");
const title = (s) => s.charAt(0).toUpperCase() + s.slice(1);

export function renderOrganisation(state) {
  const body = {
    structure: structureView,
    unit: unitView,
    locations: locationsView,
    "reporting-line": reportingLineView,
  }[state.view](state);
  return `
    <header class="page-header">
      <div><p class="eyebrow">Organisation</p><h1>${e(viewTitles[state.view])}</h1></div>
      <div class="toolbar">
        <label>As at <input type="date" data-field="asAt" data-focus="asAt" value="${e(state.asAt)}" /></label>
        ${button("refresh", "Refresh")}
      </div>
    </header>
    <nav>${Object.entries(viewTitles)
      .map(([id, label]) => `<a href="/views/${id}" data-view="${id}" ${id === state.view ? 'aria-current="page"' : ""}>${e(label)}</a>`)
      .join("")}</nav>
    ${state.busy ? '<p class="status" role="status">Loading…</p>' : ""}
    ${state.error ? `<p class="error" role="alert">${e(state.error)}</p>` : ""}
    ${state.notice ? `<p class="notice" role="status">${e(state.notice)}</p>` : ""}
    ${state.editor ? editor(state) : ""}
    <section>${body}</section>`;
}

// ---- Structure ---------------------------------------------------------------------------

function structureView(state) {
  const change = changeButton(state);
  if (!state.tree.length)
    return `<p class="empty">No units are open on ${e(state.asAt)}.</p>${change("new", "New unit", 'data-resource="units"')}`;
  return `<div class="actions">${change("new", "New unit", 'data-resource="units"')}</div>
    <ul class="tree">${state.tree.map(unitNode).join("")}</ul>`;
}

function unitNode(unit) {
  return `<li class="unit">
    <div class="unit-heading">
      <a href="/views/unit" data-action="select-unit" data-id="${e(unit.id)}">${e(unit.name)}</a>
      <span class="code">${e(unit.code)}</span>${badge(title(unit.type), "type")}
      ${unit.designation ? badge(unit.designation, "designation") : ""}
    </div>
    ${unit.positions.length ? `<ul class="positions">${unit.positions.map(positionRow).join("")}</ul>` : ""}
    ${unit.children.length ? `<ul class="tree">${unit.children.map(unitNode).join("")}</ul>` : ""}
  </li>`;
}

function positionRow(position) {
  const markers = [
    position.isHead ? badge("Head", "head") : "",
    position.jobShare ? badge("Job share", "share") : "",
    position.vacant ? badge("Vacant", "vacant") : "",
  ].join("");
  const people = position.occupants
    .map((o) => `<a href="/views/reporting-line" data-action="select-person" data-id="${e(o.person)}">${e(o.name)}</a>${roleLabels[o.role] ? ` ${badge(roleLabels[o.role], o.role)}` : ""}`)
    .join(", ");
  return `<li class="position"><span>${e(position.title)} <span class="code">${e(position.code)}</span></span> ${markers} <span class="occupants">${people}</span></li>`;
}

// ---- Unit --------------------------------------------------------------------------------

function unitView(state) {
  const unit = state.unit;
  const change = changeButton(state);
  if (!unit) return `<p class="empty">Choose a unit in the Structure view. If you chose one, it is not open on ${e(state.asAt)}.</p>`;
  const people = new Map(state.people.map((p) => [p.id, p.name]));
  const positions = new Map(state.positions.map((p) => [p.id, p.details.code]));
  const locations = locationPaths(state.locations);
  const record = (resource, id) => `data-resource="${resource}" data-id="${e(id)}"`;
  return `
    <div class="unit-summary">
      <h2>${e(unit.name)} <span class="code">${e(unit.code)}</span></h2>
      <p>${e(title(unit.type))}${unit.designation ? ` · designation ${e(unit.designation)}` : ""}</p>
      <div class="actions">
        ${change("edit", "Change from a date", record("units", unit.id))}
        ${change("correct", "Correct this version", record("units", unit.id))}
        ${change("close", "Close", record("units", unit.id))}
        ${change("new", "New child unit", 'data-resource="units"')}
      </div>
    </div>
    <h2>Positions</h2>
    <div class="actions">${change("new", "New position", 'data-resource="positions"')}</div>
    <table><thead><tr><th>Code</th><th>Title</th><th>FTE</th><th>Held by</th><th></th></tr></thead><tbody>
    ${unit.positions
      .map((p) => `<tr><td>${e(p.code)}${p.isHead ? ` ${badge("Head", "head")}` : ""}</td><td>${e(p.title)}</td><td>${e(p.fte)}</td>
        <td>${p.vacant ? badge("Vacant", "vacant") : p.occupants.map((o) => `${e(o.name)}${roleLabels[o.role] ? ` ${badge(roleLabels[o.role], o.role)}` : ""}`).join(", ")}</td>
        <td class="actions">${change("edit", "Change", record("positions", p.id))}${change("correct", "Correct", record("positions", p.id))}${change("close", "Close", record("positions", p.id))}${change("new-placement", "Place someone", `data-id="${e(p.id)}"`)}</td></tr>`)
      .join("")}
    </tbody></table>
    <h2>Placements</h2>
    <table><thead><tr><th>Person</th><th>Position</th><th>Location</th><th>FTE</th><th>Type</th><th>From</th><th>To</th><th></th></tr></thead><tbody>
    ${unit.placements
      .map((p) => `<tr><td>${e(people.get(p.details.person) ?? "Unknown person")}${p.details.isPrimary ? ` ${badge("Primary")}` : ""}</td>
        <td>${e(positions.get(p.details.position))}</td><td>${e(locations.get(p.details.location))}</td><td>${e(p.details.fte)}</td>
        <td>${e(title(p.details.type))}</td><td>${e(p.start)}</td><td>${e(p.end ?? "Open")}</td>
        <td class="actions">${change("edit", "Change", record("placements", p.id))}${change("correct", "Correct", record("placements", p.id))}${change("close", "End", record("placements", p.id))}</td></tr>`)
      .join("")}
    </tbody></table>
    <h2>Locations</h2>
    <div class="actions">${change("new", "Link a location", 'data-resource="unit-locations"')}</div>
    <ul>${unit.links
      .map((l) => `<li>${e(locations.get(l.location) ?? "Unknown location")} from ${e(l.from)}${l.to ? ` to ${e(l.to)}` : ""} ${change("unlink", "End link", `data-unit="${e(l.unit)}" data-location="${e(l.location)}"`)}</li>`)
      .join("")}</ul>`;
}

// ---- Locations ---------------------------------------------------------------------------

function locationsView(state) {
  const change = changeButton(state);
  const actions = `<div class="actions">${change("new", "New location", 'data-resource="locations"')}</div>`;
  if (!state.locationTree.length) return `${actions}<p class="empty">No locations are open on ${e(state.asAt)}.</p>`;
  return `${actions}<ul class="tree">${state.locationTree.map((location) => locationNode(location, change)).join("")}</ul>`;
}

function locationNode(location, change) {
  const record = `data-resource="locations" data-id="${e(location.id)}"`;
  return `<li class="location">
    <div><strong>${e(location.name)}</strong> <span class="code">${e(location.code)}</span> ${badge(title(location.type), "type")}
      ${location.needsAttention ? badge("Needs attention: calendar retired", "attention") : ""}</div>
    <div class="details">
      Calendar: ${location.calendar ? `${e(location.calendar)}${location.inherited ? " (inherited)" : ""}` : "none"}
      ${location.zone ? ` · ${e(location.zone)}` : ""}${location.address ? ` · ${e(location.address)}` : ""}
      ${location.unitNames.length ? ` · Units: ${location.unitNames.map(e).join(", ")}` : ""}
    </div>
    <div class="actions">${change("edit", "Change", record)}${change("correct", "Correct", record)}${change("close", "Close", record)}</div>
    ${location.children.length ? `<ul class="tree">${location.children.map((child) => locationNode(child, change)).join("")}</ul>` : ""}
  </li>`;
}

// ---- Reporting line ----------------------------------------------------------------------

function reportingLineView(state) {
  const picker = `<label>Person <select data-field="personId" data-focus="personId">
      <option value="">Choose a person</option>
      ${state.people.map((p) => `<option value="${e(p.id)}" ${p.id === state.personId ? "selected" : ""}>${e(p.name)}</option>`).join("")}
    </select></label>`;
  const line = state.reportingLine;
  if (!line) return picker;
  const managers = line.managers.length
    ? `<p>Manager${line.managers.length > 1 ? "s" : ""}: <strong>${line.managers.map((m) => e(m.name)).join(", ")}</strong> in ${e(line.managingPosition.title)} (${e(line.managingPosition.code)})</p>`
    : `<p>${e(line.person.name)} has no manager on ${e(state.asAt)}: no position above them is filled, or they hold no placement.</p>`;
  return `${picker}
    <h2>${e(line.person.name)}</h2>
    ${managers}
    ${line.steps.length ? `<ol class="steps">${line.steps.map((step) => `<li>${e(stepLabel(step))}</li>`).join("")}</ol>` : ""}`;
}

// ---- Editor ------------------------------------------------------------------------------

const verbs = { create: "New", change: "Change", correct: "Correct", close: "End" };
const nouns = { units: "unit", positions: "position", locations: "location", placements: "placement", "unit-locations": "location link" };

function editor(state) {
  const { resource, mode, draft, error, saving, from } = state.editor;
  const fields = mode === "close" ? [dateField("lastDay", "Last day", draft.lastDay)] : resourceFields(state, resource, draft, mode);
  const intro = {
    change: "Changes take effect from the date you give and carry forward through later versions.",
    correct: `Corrects the version that starts on ${e(from)} in place, without a new effective date.`,
    close: "Ends the record after this day.",
    create: "",
  }[mode];
  return `<form id="editor-form" class="editor" aria-label="${verbs[mode]} ${nouns[resource]}">
    <h2>${verbs[mode]} ${nouns[resource]}</h2>
    ${intro ? `<p class="hint">${intro}</p>` : ""}
    ${error ? `<p class="error" role="alert">${e(error)}</p>` : ""}
    ${fields.join("")}
    <div class="actions">
      <button type="submit" ${saving ? "disabled" : ""}>Save</button>
      ${button("cancel", "Cancel")}
    </div>
  </form>`;
}

const textField = (key, label, value) =>
  `<label>${e(label)} <input type="text" data-field="${key}" data-focus="${key}" value="${e(value)}" /></label>`;
const numberField = (key, label, value) =>
  `<label>${e(label)} <input type="number" step="0.01" min="0.01" data-field="${key}" data-focus="${key}" value="${e(value)}" /></label>`;
const dateField = (key, label, value) =>
  `<label>${e(label)} <input type="date" data-field="${key}" data-focus="${key}" value="${e(value)}" /></label>`;
const checkField = (key, label, value) =>
  `<label><input type="checkbox" data-field="${key}" ${value ? "checked" : ""} /> ${e(label)}</label>`;
const selectField = (key, label, value, options, blank = "None") =>
  `<label>${e(label)} <select data-field="${key}" data-focus="${key}">
    ${blank === null ? "" : `<option value="">${e(blank)}</option>`}
    ${options.map(([id, text]) => `<option value="${e(id)}" ${id === value ? "selected" : ""}>${e(text)}</option>`).join("")}
  </select></label>`;
const enumOptions = (values) => values.map((v) => [v, title(v)]);

function resourceFields(state, resource, draft, mode) {
  const effective = mode === "change" ? [dateField("effectiveFrom", "Effective from", draft.effectiveFrom)] : [];
  const units = state.units.map((u) => [u.id, `${u.details.name} (${u.details.code})`]);
  const positions = state.positions.map((p) => [p.id, `${p.details.title} (${p.details.code})`]);
  const paths = locationPaths(state.locations);
  const locations = [...state.locations]
    .sort((a, b) => paths.get(a.id).localeCompare(paths.get(b.id)))
    .map((l) => [l.id, `${paths.get(l.id)} (${l.details.code})`]);
  // New placements only for people People knows; a placement being changed keeps the person it already names.
  const people = state.people.filter((p) => (p.standing ?? "known") === "known" || p.id === draft.person).map((p) => [p.id, p.name]);
  switch (resource) {
    case "units":
      return [
        textField("code", "Code", draft.code), textField("name", "Name", draft.name),
        selectField("type", "Type", draft.type, enumOptions(["company", "division", "department", "team"]), null),
        selectField("parent", "Parent unit", draft.parent, units),
        textField("designation", "Designation (e.g. HR)", draft.designation),
        ...(mode === "create" ? [dateField("effectiveFrom", "Effective from", draft.effectiveFrom)] : effective),
      ];
    case "positions":
      return [
        textField("code", "Code", draft.code), textField("title", "Title", draft.title), numberField("fte", "FTE", draft.fte),
        selectField("unit", "Unit", draft.unit, units, null), checkField("isHead", "Head of the unit", draft.isHead),
        selectField("reportsTo", "Reports to (overrides the unit head)", draft.reportsTo, positions),
        ...(mode === "create" ? [dateField("effectiveFrom", "Effective from", draft.effectiveFrom)] : effective),
      ];
    case "locations":
      return [
        textField("code", "Code", draft.code), textField("name", "Name", draft.name),
        selectField("type", "Type", draft.type, enumOptions(["site", "building", "floor"]), null),
        selectField("parent", "Parent location", draft.parent, locations),
        textField("address", "Address", draft.address), textField("timeZone", "Time zone (e.g. Australia/Brisbane)", draft.timeZone),
        selectField("calendar", "Calendar (blank inherits the parent's)", draft.calendar, state.calendars.filter((c) => !c.isRetired || c.id === draft.calendar).map((c) => [c.id, calendarLabel(c)]), "Inherit"),
        ...(mode === "create" ? [dateField("effectiveFrom", "Effective from", draft.effectiveFrom)] : effective),
      ];
    case "placements":
      return [
        selectField("person", "Person", draft.person, people, "Choose"), selectField("position", "Position", draft.position, positions, "Choose"),
        selectField("location", "Location", draft.location, locations, "Choose"), numberField("fte", "FTE", draft.fte),
        selectField("type", "Type", draft.type, enumOptions(["substantive", "acting"]), null),
        selectField("covers", "Covers (acting only)", draft.covers, state.placements.map((p) => [p.id, `${state.people.find((x) => x.id === p.details.person)?.name ?? "Unknown"} in ${positions.find(([id]) => id === p.details.position)?.[1] ?? "?"}`])),
        checkField("isPrimary", "Primary placement", draft.isPrimary),
        ...(mode === "create" ? [dateField("start", "Start", draft.start), dateField("end", "End (optional)", draft.end)] : effective),
      ];
    case "unit-locations":
      return [selectField("unit", "Unit", draft.unit, units, "Choose"), selectField("location", "Location", draft.location, locations, "Choose"), dateField("from", "From", draft.from)];
    default:
      return [];
  }
}
