// View state for My leave, Approvals, Who's away and Leave administration. The API owns Leave's rules, including who may
// approve or administer; this only arranges what it returns and turns form drafts into request bodies.

export const views = ["my-leave", "approvals", "whos-away", "administration"];
const awayDays = 28;

/** Adds days to an ISO date (yyyy-mm-dd). */
export function addDays(iso, days) {
  const date = new Date(`${iso}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

/** A request draft as the API's body: a part day is one day, and blank hours mean whole days. */
export function requestBody(draft) {
  const partDayHours = draft.partDayHours === "" || draft.partDayHours === null || draft.partDayHours === undefined ? null : Number(draft.partDayHours);
  return { type: draft.type, from: draft.from, to: partDayHours === null ? draft.to : draft.from, partDayHours };
}

const asBoolean = (value) => value === true || value === "true" || value === "on";
const text = (value) => (value === "" || value === undefined ? null : value);

/** Once Leave follows People, the sample adds only opening balances and requests, for the sample people Leave knows; before that, everything. */
function sampleNotice(skipped) {
  if (typeof skipped !== "number") return "Sample leave loaded.";
  const missing = skipped === 1 ? "1 sample person" : `${skipped} sample people`;
  return `Sample opening balances loaded, and sample requests where working days are known.${skipped ? ` Skipped ${missing} Leave doesn't know from People.` : ""}`;
}

export class LeaveViewModel {
  #listeners = new Set();
  #loads = 0;
  #previews = 0;

  constructor(service, options = {}) {
    this.service = service;
    const today = options.today ?? new Date().toISOString().slice(0, 10);
    this.state = {
      view: views.includes(options.view) ? options.view : "my-leave",
      today,
      busy: false,
      error: null,
      notice: null,
      editor: null,
      preview: null,
      previewError: null,
      me: null,
      mine: null,
      approvals: [],
      units: [],
      unit: null,
      from: today,
      to: addDays(today, awayDays),
      away: [],
      types: [],
      people: [],
      personId: null,
      person: null,
    };
  }

  subscribe(listener) {
    this.#listeners.add(listener);
    listener(this.state);
    return () => this.#listeners.delete(listener);
  }

  set(changes) {
    this.state = { ...this.state, ...changes };
    for (const listener of this.#listeners) listener(this.state, changes);
  }

  initialize() {
    return this.refresh();
  }

  /** Reloads who the viewer is and the current view's data; a later load wins over a slower earlier one. */
  async refresh() {
    const load = ++this.#loads;
    this.set({ busy: true, error: null });
    try {
      const me = await this.service.me();
      const data = await this.#viewData(me);
      if (load === this.#loads) this.set({ me, ...data, busy: false });
    } catch (error) {
      if (load === this.#loads) this.set({ busy: false, error: error.message });
    }
  }

  async #viewData(me) {
    const { view, unit, from, to, personId } = this.state;
    if (view === "my-leave") return { mine: await this.service.myLeave() };
    if (view === "approvals") return { approvals: (await this.service.approvals()).items };
    if (view === "whos-away") {
      const units = (await this.service.units()).items;
      const chosen = units.some((u) => u.id === unit) ? unit : (units[0]?.id ?? null);
      return { units, unit: chosen, away: chosen ? (await this.service.whosAway({ unit: chosen, from, to })).items : [] };
    }
    if (!me.isHrAdministrator) return { types: [], people: [], person: null };
    return {
      types: (await this.service.leaveTypes()).items,
      people: (await this.service.people()).items,
      person: personId ? await this.service.personLeave(personId) : null,
    };
  }

  navigate(view) {
    if (!views.includes(view)) return Promise.resolve();
    this.set({ view, editor: null, notice: null, preview: null, previewError: null });
    return this.refresh();
  }

  // ---- Forms ---------------------------------------------------------------------------

  newRequest() {
    const { today } = this.state;
    this.set({ editor: { kind: "request", draft: { type: "ANNUAL", from: today, to: today, partDayHours: "" } }, preview: null, previewError: null, notice: null });
  }

  /** The shell can't disable its command, so it says why no request can be made instead; a stale reason is checked again first. */
  async #newRequestFromShell() {
    const unavailable = () => (this.state.mine?.linked === false ? this.state.mine.message : this.state.mine?.requestsBlocked);
    if (!this.state.mine || unavailable()) await this.refresh();
    if (!this.state.mine) return;
    if (unavailable()) return this.set({ editor: null, notice: unavailable() });
    return this.newRequest();
  }

  openDecline(id) {
    const request = this.#find(id);
    if (request) this.set({ editor: { kind: "decline", id, number: request.number, revision: request.revision, draft: { reason: "" } }, notice: null });
  }

  /** Administration forms: a leave type's settings, or a balance change or work arrangement for the selected person. */
  openEditor(kind, code) {
    const { today } = this.state;
    if (kind === "type") {
      const type = this.state.types.find((t) => t.code === code);
      if (type) this.set({ editor: { kind, code, revision: type.revision, draft: { ...type.settings } }, notice: null });
      return;
    }
    const drafts = {
      opening: { type: "ANNUAL", hours: "" },
      adjust: { type: "ANNUAL", date: today, hours: "", reason: "" },
      hours: { effective: today, hours: "7.6" },
    };
    if (drafts[kind] && this.state.personId) this.set({ editor: { kind, draft: drafts[kind] }, notice: null });
  }

  closeEditor() {
    this.set({ editor: null, preview: null, previewError: null });
  }

  /** A form field, or a view filter: the who's-away unit and range, or the person being administered. */
  async updateField(field, value) {
    const { editor } = this.state;
    if (editor) {
      // The box already shows what was typed: redrawing the form would only move the cursor.
      this.state = { ...this.state, editor: { ...editor, draft: { ...editor.draft, [field]: value } } };
      if (editor.kind === "request") await this.#preview();
      return;
    }
    if (field === "personId") return this.selectPerson(value);
    if (["unit", "from", "to"].includes(field)) {
      this.set({ [field]: value });
      return this.#loadAway();
    }
  }

  async #preview() {
    const preview = ++this.#previews;
    try {
      const result = await this.service.preview(requestBody(this.state.editor.draft));
      if (preview === this.#previews) this.set({ preview: result, previewError: null });
    } catch (error) {
      if (preview === this.#previews) this.set({ preview: null, previewError: error.message });
    }
  }

  async #loadAway() {
    const { unit, from, to } = this.state;
    if (!unit || !from || !to) return;
    try {
      this.set({ away: (await this.service.whosAway({ unit, from, to })).items, error: null });
    } catch (error) {
      this.set({ error: error.message });
    }
  }

  async saveEditor() {
    const { editor, personId } = this.state;
    if (!editor) return;
    const d = editor.draft;
    const actions = {
      request: async () => `Requested ${(await this.service.submit(requestBody(d))).number}.`,
      decline: async () => (await this.service.decline(editor.id, editor.revision, d.reason), `Declined ${editor.number}.`),
      type: async () => {
        await this.service.changeLeaveType(editor.code, {
          revision: editor.revision, name: d.name, annualRateAtFullTime: Number(d.annualRateAtFullTime), negativeLimit: Number(d.negativeLimit),
          requiresApproval: asBoolean(d.requiresApproval), isActive: asBoolean(d.isActive),
        });
        return `Saved ${d.name}.`;
      },
      opening: async () => (await this.service.openingBalance(personId, { type: d.type, hours: Number(d.hours) }), "Opening balance recorded."),
      adjust: async () => (await this.service.adjust(personId, { type: d.type, date: d.date, hours: Number(d.hours), reason: text(d.reason) }), "Adjustment recorded."),
      hours: async () => (await this.service.hoursPerDay(personId, { effective: d.effective, hours: Number(d.hours) }), "Hours per day saved."),
    };
    try {
      const notice = await actions[editor.kind]();
      this.set({ editor: null, preview: null, previewError: null });
      await this.refresh();
      this.set({ notice });
    } catch (error) {
      this.set({ error: error.message });
    }
  }

  // ---- Request actions -----------------------------------------------------------------

  #find(id) {
    const { mine, approvals, person } = this.state;
    return [...(mine?.leave?.requests ?? []), ...approvals.map((a) => a.request), ...(person?.requests ?? [])].find((r) => r.id === id);
  }

  approve(id) {
    return this.#decide(id, (r) => this.service.approve(id, r.revision), "Approved");
  }

  cancel(id) {
    return this.#decide(id, (r) => this.service.cancel(id, r.revision), "Cancelled");
  }

  async #decide(id, action, verb) {
    const request = this.#find(id);
    if (!request) return;
    try {
      await action(request);
      await this.refresh();
      this.set({ notice: `${verb} ${request.number}.` });
    } catch (error) {
      this.set({ error: error.message });
    }
  }

  async selectPerson(id) {
    this.set({ personId: id || null, editor: null, notice: null });
    if (!id) return this.set({ person: null });
    try {
      this.set({ person: await this.service.personLeave(id), error: null });
    } catch (error) {
      this.set({ error: error.message });
    }
  }

  // ---- Shell commands ------------------------------------------------------------------

  async execute(command) {
    if (command === "new-leave-request") {
      if (this.state.view !== "my-leave") await this.navigate("my-leave");
      return this.#newRequestFromShell();
    }
    if (command === "load-sample-leave") {
      try {
        const { skipped } = await this.service.loadSample();
        await this.refresh();
        this.set({ notice: sampleNotice(skipped) });
      } catch (error) {
        this.set({ error: error.message });
      }
      return;
    }
    if (command.startsWith("refresh-")) return this.refresh();
  }
}
