// View state for the Directory, Profile and Requests views. The API owns the rules, including who may see what;
// this only arranges what it returns and turns editor drafts into request bodies.

const views = ["directory", "profile", "requests"];
const pageSize = 25;
const personFields = ["legalGivenNames", "familyName", "preferredName", "workEmail", "workPhone", "personalEmail", "personalPhone", "dateOfBirth"];

/** Emergency contacts as editable text: one per line, "name | relationship | phone | email". */
export const contactsToText = (contacts = []) =>
  contacts.map((c) => [c.name, c.relationship ?? "", c.phone, c.email ?? ""].join(" | ")).join("\n");

export function contactsFromText(text = "") {
  return text
    .split("\n")
    .map((line) => line.trim())
    .filter(Boolean)
    .map((line) => {
      const [name, relationship, phone, email] = line.split("|").map((part) => part.trim());
      return { name: name || null, relationship: relationship || null, phone: phone || null, email: email || null };
    });
}

/** Turns a person draft into the API's body: blanks become null, address text becomes lines, contact text becomes contacts. */
export function personBody(draft) {
  const body = {};
  for (const [key, value] of Object.entries(draft)) {
    if (key === "contacts") body.emergencyContacts = contactsFromText(value);
    else if (key === "homeAddress") body.homeAddress = String(value ?? "").split("\n").map((line) => line.trim()).filter(Boolean);
    else body[key] = value === "" ? null : value;
  }
  return body;
}

const blankPerson = () => ({ ...Object.fromEntries(personFields.map((field) => [field, ""])), homeAddress: "", contacts: "" });

function draftFromDetails(details) {
  return {
    ...Object.fromEntries(personFields.map((field) => [field, details[field] ?? ""])),
    homeAddress: (details.homeAddress ?? []).join("\n"),
    contacts: contactsToText(details.emergencyContacts ?? []),
  };
}

const currentPeriod = (person) => [...(person.periods ?? [])].sort((a, b) => a.start.localeCompare(b.start)).at(-1);

const messageOf = (error) =>
  error.code === "stale_revision" ? "This person was changed by someone else since you opened them. Refresh and try again." : error.message;

export class PeopleViewModel {
  #listeners = new Set();
  #loads = 0;

  constructor(service, options = {}) {
    this.service = service;
    this.state = {
      view: views.includes(options.view) ? options.view : "directory",
      today: options.today ?? new Date().toISOString().slice(0, 10),
      busy: false,
      error: null,
      notice: null,
      editor: null,
      me: null,
      text: "",
      status: null,
      page: 1,
      results: { items: [], total: 0, page: 1, size: pageSize },
      personId: options.personId ?? null,
      person: null,
      requests: [],
      requesters: {},
      logins: [],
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

  /** Reloads who the viewer is and the current view's data; a later load wins over a slower earlier one. */
  async refresh() {
    const load = ++this.#loads;
    this.set({ busy: true, error: null });
    try {
      const me = await this.service.me();
      const data = await this.#viewData(me);
      if (load !== this.#loads) return;
      this.set({ me, ...data, busy: false });
    } catch (error) {
      if (load === this.#loads) this.set({ busy: false, error: error.message });
    }
  }

  async #viewData(me) {
    const { view, text, status, page, personId } = this.state;
    if (view === "directory") return { results: await this.service.search({ text, status, page, size: pageSize }) };
    if (view === "profile") return { person: personId ? await this.service.person(personId) : null };
    const [{ items, requesters }, logins] = await Promise.all([this.service.requests(), me.hrRights ? this.service.logins() : { items: [] }]);
    return { requests: items, requesters: requesters ?? {}, logins: logins.items };
  }

  async #search() {
    const load = ++this.#loads;
    const { text, status, page } = this.state;
    try {
      const results = await this.service.search({ text, status, page, size: pageSize });
      if (load === this.#loads) this.set({ results, error: null });
    } catch (error) {
      if (load === this.#loads) this.set({ error: error.message });
    }
  }

  navigate(view) {
    if (!views.includes(view)) return Promise.resolve();
    this.set({ view, editor: null, notice: null });
    return this.refresh();
  }

  goToPage(page) {
    this.set({ page: Math.max(1, page) });
    return this.#search();
  }

  async selectPerson(personId) {
    this.set({ view: "profile", personId, person: null, editor: null });
    const load = ++this.#loads;
    try {
      const person = await this.service.person(personId);
      if (load === this.#loads) this.set({ person, error: null });
    } catch (error) {
      if (load === this.#loads) this.set({ error: error.message });
    }
  }

  updateField(key, value) {
    if (key === "text") {
      this.set({ text: value, page: 1 });
      return this.#search();
    }
    if (key === "status") {
      this.set({ status: value || null, page: 1 });
      return this.#search();
    }
    if (!this.state.editor) return Promise.resolve();
    // The box already shows what was typed: redrawing the form would only move the cursor.
    this.state = { ...this.state, editor: { ...this.state.editor, draft: { ...this.state.editor.draft, [key]: value } } };
    return key === "personText" ? this.#findPeople(value) : Promise.resolve();
  }

  // ---- Editors -------------------------------------------------------------------------------

  #open(kind, draft, extra = {}) {
    this.set({ notice: null, editor: { kind, draft, error: null, saving: false, ...extra } });
  }

  newPerson() {
    this.#open("create-person", { ...blankPerson(), employmentType: "employee", start: this.state.today });
  }

  newRequest() {
    this.#open("new-request", { ...blankPerson(), employmentType: "employee", start: this.state.today, note: "" });
  }

  /** Opens one of the profile's HR editors for the person on screen. */
  openEditor(kind) {
    const person = this.state.person;
    if (!person) return;
    const revision = person.revision;
    const period = currentPeriod(person);
    const drafts = {
      edit: () => ({ ...draftFromDetails(person.details ?? {}), revision }),
      end: () => ({ revision, periodStart: period.start, employmentType: period.type, start: period.start, end: period.end ?? this.state.today }),
      rehire: () => ({ revision, employmentType: "employee", start: this.state.today }),
      number: () => ({ revision, employeeNumber: person.employeeNumber }),
      login: () => ({ revision, loginSubject: person.login ?? "" }),
      delete: () => ({ revision }),
    };
    if (drafts[kind]) this.#open(kind, drafts[kind](), { id: person.id });
  }

  /** HR reviews a pending request: its values, ready to correct, and the people it is likely to be. */
  async review(requestId) {
    const request = this.state.requests.find((r) => r.id === requestId);
    if (!request) return;
    try {
      const { items } = await this.service.duplicates(requestId);
      const { details, type, start, note } = request.submitted;
      this.#open(
        "approve",
        { as: "new", ...draftFromDetails(details), employmentType: type, start, note: note ?? "" },
        { id: requestId, duplicates: items },
      );
    } catch (error) {
      this.set({ error: error.message });
    }
  }

  // ---- Logins (HR) ---------------------------------------------------------------------------

  /** HR confirms that a login belongs to the person People suggested. */
  async linkSuggested(subject) {
    const login = this.state.logins.find((l) => l.subject === subject);
    if (!login?.suggestion) return;
    try {
      this.set({ notice: await this.#link(login, login.suggestion) });
      await this.refresh();
    } catch (error) {
      this.set({ error: messageOf(error) });
    }
  }

  choosePerson(subject) {
    const login = this.state.logins.find((l) => l.subject === subject);
    if (login) this.#open("choose-person", { personText: "", person: "" }, { id: subject, name: login.username ?? subject, matches: [] });
  }

  async #findPeople(text) {
    const { items } = text.trim() ? await this.service.search({ text, status: null, page: 1, size: pageSize }) : { items: [] };
    const editor = this.state.editor;
    // A slower answer to an earlier text, or to an editor closed since, is dropped.
    if (editor?.kind === "choose-person" && editor.draft.personText === text) this.set({ editor: { ...editor, matches: items } });
  }

  async #link(login, person) {
    await this.service.linkLogin(person.id, { revision: person.revision, loginSubject: login.subject });
    return `Linked ${login.username ?? login.subject} to ${person.displayName}.`;
  }

  openDecline(requestId) {
    this.#open("decline", { reason: "" }, { id: requestId });
  }

  closeEditor() {
    this.set({ editor: null });
  }

  async withdraw(requestId) {
    try {
      await this.service.withdraw(requestId);
      this.set({ notice: "Withdrew the request." });
      await this.refresh();
    } catch (error) {
      this.set({ error: error.message });
    }
  }

  async saveEditor() {
    const editor = this.state.editor;
    if (!editor) return;
    const { kind, id, draft } = editor;
    const { as, periodStart, ...values } = draft;
    const actions = {
      "create-person": async () => {
        const created = await this.service.create(personBody(draft));
        this.set({ editor: null });
        await this.selectPerson(created.id);
        return `Created ${created.displayName}.`;
      },
      edit: async () => (await this.service.change(id, personBody(draft)), "Saved the record."),
      end: async () => (await this.service.changePeriod(id, periodStart, values), "Recorded the end date."),
      rehire: async () => (await this.service.rehire(id, draft), "Re-hired."),
      number: async () => (await this.service.changeNumber(id, draft), "Changed the employee number."),
      login: async () => (await this.service.linkLogin(id, { ...draft, loginSubject: draft.loginSubject || null }), "Saved the login link."),
      "choose-person": async () => {
        const person = editor.matches.find((p) => p.id === draft.person);
        if (!person) throw new Error("Choose a person to link.");
        return this.#link({ subject: id, username: editor.name }, person);
      },
      delete: async () => {
        await this.service.remove(id, draft);
        this.set({ editor: null, view: "directory", personId: null, person: null });
        return "Deleted the person. They no longer appear in searches, and references still show their name.";
      },
      "new-request": async () => (await this.service.submitRequest(personBody(draft)), `Submitted the request for ${draft.legalGivenNames} ${draft.familyName}.`),
      approve: async () => {
        const corrected = personBody(values);
        if (as === "new") await this.service.approve(id, { as: "new", corrected });
        else {
          const person = editor.duplicates.find((p) => `rehire:${p.id}` === as);
          await this.service.approve(id, { as: "rehire", person: person.id, revision: person.revision, corrected });
        }
        return as === "new" ? "Approved: created the person." : "Approved: re-hired the person.";
      },
      decline: async () => (await this.service.decline(id, draft), "Declined the request."),
    };
    this.set({ editor: { ...editor, saving: true, error: null } });
    try {
      const notice = await actions[kind]();
      if (kind === "create-person") return this.set({ notice });
      this.set({ editor: null, notice });
      await this.refresh();
    } catch (error) {
      this.set({ editor: { ...editor, saving: false, error: messageOf(error) } });
    }
  }

  async loadSample() {
    try {
      const result = await this.service.loadSample();
      this.set({ notice: `Loaded the sample people (${result.people} people). A rerun adds nothing.` });
      await this.refresh();
    } catch (error) {
      this.set({ error: error.message });
    }
  }

  execute(command) {
    const commands = {
      "refresh-directory": () => this.refresh(),
      "refresh-profile": () => this.refresh(),
      "refresh-requests": () => this.refresh(),
      "new-person": () => this.newPerson(),
      "new-request": () => this.newRequest(),
      "load-sample-people": () => this.loadSample(),
    };
    return Promise.resolve(commands[command]?.());
  }
}
