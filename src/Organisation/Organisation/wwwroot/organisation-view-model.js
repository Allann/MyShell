// View state for the four Organisation views. The API owns the rules; this only arranges what it returns.

const byCode = (a, b) => a.code.localeCompare(b.code);
const byName = (a, b) => a.name.localeCompare(b.name);

/** Units nested by parent; each lists its positions (heads first) with who fills them. */
export function structureTree(units, positions, placements, people) {
  const coveredIds = new Set(placements.filter((p) => p.details.covers).map((p) => p.details.covers));
  const describePosition = (position) => {
    const filling = placements.filter((p) => p.details.position === position.id);
    const occupant = (p) => ({
      person: p.details.person,
      name: people.get(p.details.person) ?? "Unknown person",
      placement: p.id,
      fte: p.details.fte,
      role: p.details.type === "acting" ? "acting" : coveredIds.has(p.id) ? "covered" : "substantive",
    });
    const own = filling.filter((p) => p.details.type !== "acting").map(occupant).sort(byName);
    const acting = filling.filter((p) => p.details.type === "acting").map(occupant).sort(byName);
    return {
      id: position.id,
      revision: position.revision,
      code: position.details.code,
      title: position.details.title,
      fte: position.details.fte,
      isHead: position.details.isHead,
      reportsTo: position.details.reportsTo,
      occupants: [...own, ...acting],
      jobShare: own.length > 1,
      vacant: own.length + acting.length === 0,
    };
  };
  const known = new Set(units.map((u) => u.id));
  const node = (unit) => ({
    id: unit.id,
    revision: unit.revision,
    code: unit.details.code,
    name: unit.details.name,
    type: unit.details.type,
    designation: unit.details.designation ?? null,
    positions: positions
      .filter((p) => p.details.unit === unit.id)
      .map(describePosition)
      .sort((a, b) => Number(b.isHead) - Number(a.isHead) || byCode(a, b)),
    children: units.filter((u) => u.details.parent === unit.id).map(node).sort(byCode),
  });
  return units.filter((u) => !u.details.parent || !known.has(u.details.parent)).map(node).sort(byCode);
}

/** A calendar's name as shown, marking one Calendar has deactivated. */
export const calendarLabel = (calendar) => (calendar.isActive === false ? `${calendar.name} (inactive)` : calendar.name);

/** Each location's full path by id, largest place first, because a name such as "Level 10" can occur in many buildings. */
export function locationPaths(locations) {
  const byId = new Map(locations.map((l) => [l.id, l]));
  const path = ({ details }) => {
    const parent = byId.get(details.parent);
    return parent ? `${path(parent)} › ${details.name}` : details.name;
  };
  return new Map(locations.map((l) => [l.id, path(l)]));
}

/** Locations nested by parent, with the calendar in force and whether it is inherited. */
export function locationTree(locations, calendars, unitNames) {
  const calendarNames = new Map(calendars.map((c) => [c.id, calendarLabel(c)]));
  const known = new Set(locations.map((l) => l.id));
  const node = (location) => ({
    id: location.id,
    revision: location.revision,
    code: location.details.code,
    name: location.details.name,
    type: location.details.type,
    address: location.details.address ?? null,
    zone: location.details.zone ?? null,
    calendar: location.effectiveCalendar ? (calendarNames.get(location.effectiveCalendar) ?? "Unknown calendar") : null,
    inherited: !location.details.calendar && Boolean(location.effectiveCalendar),
    needsAttention: location.needsAttention,
    unitNames: (location.units ?? []).map((id) => unitNames.get(id) ?? "Unknown unit"),
    children: locations.filter((l) => l.details.parent === location.id).map(node).sort(byCode),
  });
  return locations.filter((l) => !l.details.parent || !known.has(l.details.parent)).map(node).sort(byCode);
}

const reasons = { explicitReportsTo: "Explicit reports to", unitHead: "Unit head", headAbove: "Head above" };

/** One reporting-line step as a sentence. */
export function stepLabel(step) {
  const position = step.position ? `${step.position.title} (${step.position.code})` : "Unknown position";
  return `${reasons[step.reason] ?? step.reason}: ${position}${step.vacant ? ", vacant, so the line escalates" : ""}`;
}

const views = ["structure", "unit", "locations", "reporting-line"];
const lists = { units: "units", positions: "positions", placements: "placements", locations: "locations", links: "unit-locations" };
const singular = { units: "unit", positions: "position", locations: "location", placements: "placement", "unit-locations": "link" };

function blankDraft(resource, asAt, defaults) {
  const drafts = {
    units: { code: "", name: "", type: "team", parent: null, designation: null, effectiveFrom: asAt },
    positions: { code: "", title: "", fte: 1, unit: null, isHead: false, reportsTo: null, effectiveFrom: asAt },
    locations: { code: "", name: "", type: "site", parent: null, address: null, timeZone: null, calendar: null, effectiveFrom: asAt },
    placements: { person: null, position: null, location: null, fte: 1, type: "substantive", covers: null, isPrimary: true, start: asAt, end: null },
    "unit-locations": { unit: null, location: null, from: asAt },
  };
  return { ...drafts[resource], ...defaults };
}

// Turns a version's details into the fields the API accepts (a location's zone is sent as timeZone).
function draftFrom(resource, details) {
  if (resource !== "locations") return { ...details };
  const { zone, ...rest } = details;
  return { ...rest, timeZone: zone ?? null };
}

const blankToNull = (draft) =>
  Object.fromEntries(Object.entries(draft).map(([key, value]) => [key, value === "" ? null : value]));

const readOnly = "Only HR can change Organisation. Ask HR to make this change.";
const changing = new Set(["new-unit", "new-position", "new-placement", "new-location", "load-sample-organisation"]);

export class OrganisationViewModel {
  #listeners = new Set();
  #loads = 0;

  constructor(service, options = {}) {
    this.service = service;
    this.state = {
      view: views.includes(options.view) ? options.view : "structure",
      asAt: options.today ?? new Date().toISOString().slice(0, 10),
      busy: false,
      error: null,
      notice: null,
      editor: null,
      units: [], positions: [], placements: [], locations: [], links: [], people: [], calendars: [],
      tree: [], locationTree: [],
      unitId: null, unit: null,
      personId: null, reportingLine: null,
      canChange: null,
    };
  }

  subscribe(listener) {
    this.#listeners.add(listener);
    listener(this.state);
    return () => this.#listeners.delete(listener);
  }

  set(changes) {
    this.state = { ...this.state, ...changes };
    for (const listener of this.#listeners) listener(this.state);
  }

  initialize() {
    return this.refresh();
  }

  async refresh() {
    const load = ++this.#loads;
    const asAt = this.state.asAt;
    this.set({ busy: true, error: null });
    try {
      const [units, positions, placements, locations, links, people, calendars, me] = await Promise.all([
        ...Object.values(lists).map((resource) => this.service.list(resource, asAt)),
        this.service.people(),
        this.service.calendars(),
        this.service.me(),
      ]);
      if (load !== this.#loads) return;
      this.set({ ...this.#arrange({ units, positions, placements, locations, links, people, calendars }), canChange: me.canChange });
      if (this.state.view === "reporting-line" && this.state.personId) await this.#loadReportingLine(load);
      if (load === this.#loads) this.set({ busy: false });
    } catch (error) {
      if (load === this.#loads) this.set({ busy: false, error: error.message });
    }
  }

  #arrange(data) {
    const people = new Map(data.people.map((p) => [p.id, p.name]));
    const unitNames = new Map(data.units.map((u) => [u.id, u.details.name]));
    const tree = structureTree(data.units, data.positions, data.placements, people);
    return {
      ...data,
      tree,
      locationTree: locationTree(data.locations, data.calendars, unitNames),
      unit: this.#unitDetail(this.state.unitId, data, tree),
    };
  }

  #unitDetail(unitId, data, tree) {
    const find = (nodes) => {
      for (const node of nodes) {
        if (node.id === unitId) return node;
        const found = find(node.children);
        if (found) return found;
      }
      return null;
    };
    const node = unitId ? find(tree) : null;
    if (!node) return null;
    const positionIds = new Set(node.positions.map((p) => p.id));
    const paths = locationPaths(data.locations);
    return {
      ...node,
      parent: data.units.find((u) => u.id === unitId)?.details.parent ?? null,
      placements: data.placements.filter((p) => positionIds.has(p.details.position)),
      links: data.links.filter((l) => l.unit === unitId),
      locations: data.links
        .filter((l) => l.unit === unitId)
        .map((l) => paths.get(l.location) ?? "Unknown location")
        .sort(),
    };
  }

  async #loadReportingLine(load = this.#loads) {
    const line = await this.service.reportingLine(this.state.personId, this.state.asAt);
    if (load === this.#loads) this.set({ reportingLine: line });
  }

  setAsAt(asAt) {
    if (!asAt) return Promise.resolve();
    this.set({ asAt });
    return this.refresh();
  }

  navigate(view) {
    if (views.includes(view)) this.set({ view, editor: null, notice: null });
  }

  selectUnit(unitId) {
    this.set({ view: "unit", unitId, editor: null, unit: this.#unitDetail(unitId, this.state, this.state.tree) });
  }

  async selectPerson(personId) {
    this.set({ view: "reporting-line", personId, reportingLine: null, editor: null });
    if (!personId) return;
    const load = ++this.#loads;
    try {
      await this.#loadReportingLine(load);
    } catch (error) {
      if (load === this.#loads) this.set({ error: error.message });
    }
  }

  #find(resource, id) {
    const key = Object.keys(lists).find((k) => lists[k] === resource);
    return this.state[key]?.find((item) => item.id === id) ?? null;
  }

  newRecord(resource, defaults = {}) {
    const contextual = {
      units: { parent: this.state.view === "unit" ? this.state.unitId : null },
      positions: { unit: this.state.unitId },
      "unit-locations": { unit: this.state.unitId },
    }[resource] ?? {};
    this.set({
      notice: null,
      editor: { resource, mode: "create", id: null, draft: blankDraft(resource, this.state.asAt, { ...contextual, ...defaults }), error: null },
    });
  }

  editRecord(resource, id, { mode = "change" } = {}) {
    if (mode === "correct") return this.#openCorrection(resource, id);
    const record = this.#find(resource, id);
    if (!record) return;
    this.set({
      notice: null,
      editor: {
        resource, mode: "change", id,
        draft: { ...draftFrom(resource, record.details), revision: record.revision, effectiveFrom: this.state.asAt },
        error: null,
      },
    });
  }

  async #openCorrection(resource, id) {
    try {
      const history = await this.service.history(resource, id);
      const version =
        history.versions.find((v) => v.from <= this.state.asAt && this.state.asAt <= v.to) ?? history.versions.at(-1);
      this.set({
        notice: null,
        editor: { resource, mode: "correct", id, from: version.from, draft: { ...draftFrom(resource, version.details), revision: history.revision }, error: null },
      });
    } catch (error) {
      this.set({ error: error.message });
    }
  }

  closeRecord(resource, id, extra = {}) {
    const record = this.#find(resource, id);
    const draft = resource === "unit-locations" ? { ...extra, lastDay: this.state.asAt } : { revision: record?.revision, lastDay: this.state.asAt };
    this.set({ notice: null, editor: { resource, mode: "close", id, draft, error: null } });
  }

  updateField(key, value) {
    if (key === "asAt") return this.setAsAt(value);
    if (key === "personId") return this.selectPerson(value);
    if (!this.state.editor) return;
    // The box already shows what was typed: redrawing the form would only move the cursor.
    this.state = { ...this.state, editor: { ...this.state.editor, draft: { ...this.state.editor.draft, [key]: value } } };
  }

  closeEditor() {
    this.set({ editor: null });
  }

  async saveEditor() {
    const editor = this.state.editor;
    if (!editor) return;
    const body = blankToNull(editor.draft);
    const { resource, id } = editor;
    const actions = {
      create: () => (resource === "unit-locations" ? this.service.link(body) : this.service.create(resource, body)),
      change: () => this.service.change(resource, id, body),
      correct: () => this.service.correct(resource, id, editor.from, body),
      close: () => (resource === "unit-locations" ? this.service.unlink(body) : this.service.close(resource, id, body)),
    };
    this.set({ editor: { ...editor, saving: true, error: null } });
    try {
      await actions[editor.mode]();
      const done = { create: "Saved the new", change: "Changed the", correct: "Corrected the", close: "Ended the" }[editor.mode];
      this.set({ editor: null, notice: `${done} ${singular[resource]}.` });
      await this.refresh();
    } catch (error) {
      const message =
        error.code === "stale_revision"
          ? "This record was changed by someone else since you opened it. Refresh and try again."
          : error.message;
      this.set({ editor: { ...editor, saving: false, error: message } });
    }
  }

  async loadSample() {
    try {
      const result = await this.service.loadSample();
      const skipped = result.skipped ? ` It skipped ${result.skipped} placements for people People does not know.` : "";
      this.set({ notice: `Loaded the sample organisation (${result.units} units, ${result.people} people). A rerun adds only what is missing.${skipped}` });
      await this.refresh();
    } catch (error) {
      this.set({ error: error.message });
    }
  }

  execute(command) {
    // The API refuses too; saying so first saves filling in a form for nothing.
    if (changing.has(command) && this.state.canChange === false) {
      this.set({ error: readOnly });
      return Promise.resolve();
    }
    const commands = {
      "refresh-structure": () => this.refresh(),
      "refresh-unit": () => this.refresh(),
      "refresh-locations": () => this.refresh(),
      "refresh-reporting-line": () => this.refresh(),
      "new-unit": () => this.newRecord("units"),
      "new-position": () => this.newRecord("positions"),
      "new-placement": () => this.newRecord("placements"),
      "new-location": () => this.newRecord("locations"),
      "load-sample-organisation": () => this.loadSample(),
    };
    return Promise.resolve(commands[command]?.());
  }
}
