/**
 * A holiday's display name: descendant-only holidays name their jurisdictions. An additional weekday names
 * the day it adds to; a kept weekend date of a holiday moved to Monday is its additional public holiday.
 */
export function holidayLabel(holiday, date) {
  const where =
    holiday.source === "subdivision" && holiday.jurisdictions?.length
      ? ` — ${holiday.jurisdictions.join(", ")}`
      : "";
  const additionalDay = holiday.additionalDate ?? (holiday.isAdditional ? holiday.observedDate : undefined);
  if (date !== undefined && date === additionalDay && additionalDay === holiday.calculatedDate)
    return `Additional public holiday for ${holiday.name}${where}`;
  const additional =
    date !== undefined && date === additionalDay
      ? ` (additional day for ${holiday.calculatedDate})`
      : "";
  return `${holiday.name}${where}${additional}`;
}
export class CalendarViewModel {
  constructor(service, options = {}) {
    this.service = service;
    this.state = {
      section: options.section ?? "calendars",
      items: [],
      total: 0,
      page: 1,
      pageSize: 20,
      search: "",
      isActive: "",
      includeRetired: false,
      order: "name",
      busy: false,
      error: null,
      editor: null,
    };
    // Whether the viewer may change Calendar: null until the service says, and no changes are offered before that.
    this.state.canChange = null;
    this.listeners = new Set();
    this.listRequest = 0;
    this.editorKey = 0;
    this.datesRequest = 0;
    this.today = options.today ?? new Date().toISOString().slice(0, 10);
    this.state = {
      ...this.state,
      year: Number(this.today.slice(0, 4)),
      month: Number(this.today.slice(5, 7)),
      viewMode: "month",
      dates: [],
      jurisdictions: [],
      calendars: [],
      definitions: [],
      preview: [],
      generation: [],
      conflicts: [],
      filters: {},
    };
  }
  subscribe(listener) {
    this.listeners.add(listener);
    listener(this.state);
    return () => this.listeners.delete(listener);
  }
  set(patch) {
    this.state = { ...this.state, ...patch };
    for (const listener of this.listeners) listener(this.state);
  }
  async refresh(patch = {}) {
    const request = ++this.listRequest;
    this.set({ ...patch, busy: true, error: null });
    const { section, page, pageSize, search, isActive, order, includeRetired } =
      this.state;
    try {
      const result = await this.service.list(section, {
        page,
        pageSize,
        search,
        isActive,
        order,
        // Retired calendars stay hidden unless Show retired is ticked (event delivery AC-8).
        ...(section === "calendars" && includeRetired
          ? { includeRetired: true }
          : {}),
        ...this.state.filters,
      });
      if (request === this.listRequest)
        this.set({ items: result.items, total: result.total, busy: false });
    } catch (error) {
      if (request === this.listRequest)
        this.set({ busy: false, error: problem(error) });
    }
  }
  search(value) {
    return this.refresh({ search: value, page: 1 });
  }
  navigate(section) {
    ++this.editorKey;
    return this.refresh({
      section,
      search: "",
      filters: {},
      includeRetired: false,
      page: 1,
      editor: null,
      pendingDelete: null,
      previewOpen: false,
      generationOpen: false,
      message: null,
    });
  }
  turnPage(offset) {
    return this.refresh({ page: Math.max(1, this.state.page + offset) });
  }
  cancelDelete() {
    this.set({ pendingDelete: null, error: null });
  }
  openPreview(record) {
    this.set({
      previewOpen: true,
      previewDefinition: record,
      preview: [],
      error: null,
    });
  }
  closePreview() {
    this.set({ previewOpen: false, error: null });
  }
  calculatePreview() {
    return this.previewDefinition({
      years: String(
        this.state.previewYears ?? `${this.state.year},${this.state.year + 1}`,
      )
        .split(/[\s,;]+/)
        .filter(Boolean)
        .map(Number),
      substituteRule: this.state.previewSubstitute,
    });
  }
  openGeneration() {
    this.set({ generationOpen: true, error: null });
  }
  closeGeneration() {
    this.set({ generationOpen: false, error: null });
  }
  calculateGeneration() {
    return this.generateHolidays({
      jurisdictionId:
        this.state.generationJurisdiction ?? this.state.jurisdictions[0]?.id,
      year: Number(this.state.generationYear ?? this.state.year),
      definitionId: this.state.generationDefinition || undefined,
    });
  }
  changeView(viewMode) {
    return this.setPeriod({
      viewMode,
      rangeFrom: this.state.rangeFrom ?? `${this.state.year}-01-01`,
      rangeTo: this.state.rangeTo ?? `${this.state.year}-12-31`,
    });
  }
  updateField(key, raw) {
    let value = raw;
    if (
      ["parentJurisdictionId", "effectiveFrom", "effectiveTo"].includes(
        key.split(".").at(-1),
      ) &&
      value === ""
    )
      value = null;
    if (key === "search") return this.search(value);
    if (key.startsWith("filter."))
      return this.refresh({
        filters: { ...this.state.filters, [key.slice(7)]: value },
        page: 1,
      });
    if (key === "includeRetired")
      return this.refresh({ includeRetired: Boolean(value), page: 1 });
    if (["isActive", "order"].includes(key) && !this.state.editor)
      return this.refresh({ [key]: value, page: 1 });
    if (key === "selectedCalendarId") return this.selectCalendar(value);
    if (["year", "month", "rangeFrom", "rangeTo"].includes(key))
      return this.setPeriod({
        [key]: ["year", "month"].includes(key) ? Number(value) : value,
      });
    if (key.startsWith("preview") || key.startsWith("generation"))
      return this.set({ [key]: value });
    if (key === "customRulesText") return this.setCustomRulesText(value);
    if (key === "rule.kind") return this.setRuleKind(value);
    if (key.startsWith("rule."))
      return this.updateRule({
        [key.slice(5)]: ["week", "dayOfWeek"].includes(key.slice(5))
          ? Number(value)
          : value,
      });
    if (key.startsWith("observation.")) {
      const [, index, property] = key.split(".");
      return this.updateObservationRule(Number(index), { [property]: value });
    }
    if (key.startsWith("weekday.")) {
      const bit = Number(key.slice(8));
      return this.updateDraft({
        workingDays: value
          ? this.state.editor.draft.workingDays | bit
          : this.state.editor.draft.workingDays & ~bit,
      });
    }
    this.updateDraft({ [key]: value });
  }
  newRecord(resource = this.state.section) {
    const draft = blankRecord(
      resource,
      this.state.jurisdictions ?? [],
      this.state.calendars ?? [],
    );
    this.set({
      section: resource,
      error: null,
      editor: { key: ++this.editorKey, resource, draft, saving: false },
    });
  }
  updateDraft(patch) {
    if (!this.state.editor) return;
    this.set({
      editor: {
        ...this.state.editor,
        draft: { ...this.state.editor.draft, ...patch },
      },
    });
  }
  async saveEditor() {
    const editor = this.state.editor;
    if (!editor || editor.saving) return false;
    this.set({ error: null, editor: { ...editor, saving: true } });
    try {
      await this.service.save(editor.resource, preparedDraft(editor));
      if (this.state.editor?.key !== editor.key) return true;
      this.set({ editor: null, message: "Changes saved." });
      await this.refresh();
      await this.loadLookups();
      return true;
    } catch (error) {
      if (this.state.editor?.key === editor.key)
        this.set({
          error: problem(error),
          editor: { ...this.state.editor, saving: false },
        });
      return false;
    }
  }
  async editRecord(record) {
    const resource = this.state.section;
    const key = ++this.editorKey;
    try {
      const draft = await this.service.get(resource, record.id);
      if (key === this.editorKey)
        this.set({
          error: null,
          editor: {
            key,
            resource,
            draft: structuredClone(draft),
            saving: false,
          },
        });
    } catch (error) {
      this.set({ error: problem(error) });
    }
  }
  closeEditor() {
    ++this.editorKey;
    this.set({ editor: null, error: null });
  }
  /** Calendars are retired, never deleted: consumers keep copies of them (event delivery AC-8). */
  askDelete(record) {
    const resource = this.state.section;
    this.set({
      pendingDelete: { ...record, resource, retire: resource === "calendars" },
      error: null,
    });
  }
  async confirmDelete() {
    const record = this.state.pendingDelete;
    if (!record) return false;
    try {
      if (record.retire) await this.service.retire(record.id, record.version);
      else await this.service.remove(record.resource, record.id, record.version);
      this.set({
        pendingDelete: null,
        error: null,
        message: record.retire ? "Calendar retired." : "Record deleted.",
      });
      await this.refresh();
      await this.loadLookups();
      return true;
    } catch (error) {
      this.set({ error: problem(error) });
      return false;
    }
  }
  setRuleKind(kind) {
    const defaults = {
      fixed: { kind: "fixed", month: 1, day: 1 },
      relativeWeekday: {
        kind: "relativeWeekday",
        month: 10,
        week: 1,
        dayOfWeek: 1,
      },
      easter: { kind: "easter", offset: -2 },
      lunar: {
        kind: "lunar",
        calendar: "Chinese",
        month: 1,
        day: 1,
        isLeapMonth: false,
      },
      custom: {
        kind: "custom",
        rules: { ruleType: "Formula", formula: "EASTER - 2" },
      },
    };
    if (!defaults[kind] || !this.state.editor) return;
    this.set({
      editor: {
        ...this.state.editor,
        customRulesText: undefined,
        draft: { ...this.state.editor.draft, rule: defaults[kind] },
      },
    });
  }
  updateRule(patch) {
    if (this.state.editor)
      this.updateDraft({ rule: { ...this.state.editor.draft.rule, ...patch } });
  }
  setCustomRulesText(value) {
    if (this.state.editor)
      this.set({ editor: { ...this.state.editor, customRulesText: value } });
  }
  addObservationRule() {
    if (!this.state.editor) return;
    const rules = this.state.editor.draft.jurisdictionRules ?? [];
    this.updateDraft({
      jurisdictionRules: [
        ...rules,
        {
          jurisdictionId: this.state.jurisdictions?.[0]?.id ?? "",
          isObserved: true,
          substituteRule: "noSubstitute",
          localName: "",
          effectiveFrom: null,
          effectiveTo: null,
          notes: "",
        },
      ],
    });
  }
  updateObservationRule(index, patch) {
    if (!this.state.editor) return;
    this.updateDraft({
      jurisdictionRules: this.state.editor.draft.jurisdictionRules.map(
        (rule, position) => (position === index ? { ...rule, ...patch } : rule),
      ),
    });
  }
  removeObservationRule(index) {
    if (this.state.editor)
      this.updateDraft({
        jurisdictionRules: this.state.editor.draft.jurisdictionRules.filter(
          (_rule, position) => position !== index,
        ),
      });
  }
  async previewDefinition(request = {}) {
    this.set({ previewBusy: true, error: null });
    try {
      const definition = request.rule
        ? request
        : this.state.editor
          ? preparedDraft(this.state.editor)
          : this.state.previewDefinition;
      if (!definition?.rule)
        throw Object.assign(new Error("Choose a holiday definition first."), {
          code: "definition_required",
        });
      const result = await this.service.preview({
        name: definition.name || "Preview",
        rule: definition.rule,
        years: request.years,
        substituteRule: request.substituteRule ?? "noSubstitute",
      });
      this.set({
        preview: result.items,
        previewBusy: false,
        previewOpen: true,
      });
      return true;
    } catch (error) {
      this.set({ previewBusy: false, error: problem(error) });
      return false;
    }
  }
  async generateHolidays(request) {
    this.set({ generationBusy: true, error: null });
    try {
      const result = await this.service.generate(request);
      this.set({
        generation: result.items,
        conflicts: result.conflicts ?? [],
        generationBusy: false,
        generationOpen: true,
      });
      return true;
    } catch (error) {
      this.set({ generationBusy: false, error: problem(error) });
      return false;
    }
  }
  /** Developer-only: loads the Australian sample data, then shows the calendars. */
  loadAustralianHolidays() {
    this.loading = (async () => {
      this.set({ busy: true, error: null, message: null });
      try {
        const { created } = await this.service.loadAustralianHolidays();
        this.set({
          message: created
            ? `Loaded ${created} Australian holiday records.`
            : "Australian holidays are already loaded.",
        });
        await this.loadLookups();
        await this.refresh({ section: "calendars" });
      } catch (error) {
        this.set({ busy: false, error: problem(error) });
      }
    })();
    return this.loading;
  }
  async initialize() {
    await Promise.all([this.refresh(), this.loadLookups(), this.loadRights()]);
  }
  async loadRights() {
    try {
      this.set({ canChange: (await this.service.me()).canChange });
    } catch (error) {
      this.set({ error: problem(error) });
    }
  }
  async loadLookups() {
    const all = async (resource) => {
      const items = [];
      let page = 1;
      while (true) {
        const result = await this.service.list(resource, {
          page,
          pageSize: 200,
          order: "name",
        });
        items.push(...result.items);
        if (!result.items.length || items.length >= result.total) return items;
        page++;
      }
    };
    try {
      const [jurisdictions, calendars, definitions] = await Promise.all(
        ["jurisdictions", "calendars", "holiday-definitions"].map(all),
      );
      this.set({ jurisdictions, calendars, definitions });
    } catch (error) {
      this.set({ error: problem(error) });
    }
  }
  selectCalendar(id) {
    this.set({ selectedCalendarId: id });
    return this.loadDates();
  }
  setPeriod(patch) {
    this.set(patch);
    return this.loadDates();
  }
  async loadDates() {
    const id = this.state.selectedCalendarId;
    const request = ++this.datesRequest;
    if (!id) {
      this.set({ dates: [], calendar: null });
      return;
    }
    this.set({ datesBusy: true, error: null });
    try {
      const range = selectedRange(this.state);
      const result = await this.service.dates(id, range);
      if (request === this.datesRequest)
        this.set({
          dates: result.items,
          calendar: result.calendar,
          datesBusy: false,
          dateConflicts: result.conflicts ?? [],
        });
    } catch (error) {
      if (request === this.datesRequest)
        this.set({ datesBusy: false, error: problem(error) });
    }
  }
  execute(command) {
    const changes = command.startsWith("new-") || command === "load-australian-holidays";
    if (changes && this.state.canChange === false) {
      this.set({ error: { code: "forbidden", message: "Only a platform administrator can change Calendar." } });
      return true;
    }
    const create = {
      "new-calendar": "calendars",
      "new-jurisdiction": "jurisdictions",
      "new-definition": "holiday-definitions",
      "new-holiday": "calendar-holidays",
    };
    if (create[command]) {
      this.newRecord(create[command]);
      return true;
    }
    const refresh = {
      "refresh-calendars": "calendars",
      "refresh-jurisdictions": "jurisdictions",
      "refresh-definitions": "holiday-definitions",
      "refresh-holidays": "calendar-holidays",
    };
    if (refresh[command]) {
      void this.refresh({ section: refresh[command] });
      return true;
    }
    if (command === "generate-holidays") {
      this.openGeneration();
      return true;
    }
    if (command === "load-australian-holidays") {
      void this.loadAustralianHolidays();
      return true;
    }
    return false;
  }
}

export function monthCells(year, month) {
  if (
    !Number.isInteger(year) ||
    year < 1 ||
    year > 9999 ||
    !Number.isInteger(month) ||
    month < 1 ||
    month > 12
  )
    return [];
  const first = utcDate(year, month, 1);
  const padding = (first.getUTCDay() + 6) % 7;
  const count = utcDate(year, month + 1, 0).getUTCDate();
  return [
    ...Array(padding).fill(null),
    ...Array.from({ length: count }, (_value, day) =>
      isoDate(year, month, day + 1),
    ),
  ];
}

function selectedRange(state) {
  const year = state.year;
  if (!Number.isInteger(year) || year < 1 || year > 9999)
    throw Object.assign(new Error("Choose a year from 1 to 9999."), {
      code: "invalid_year",
    });
  if (state.viewMode === "year")
    return { from: isoDate(year, 1, 1), to: isoDate(year, 12, 31) };
  if (state.viewMode === "range") {
    if (!state.rangeFrom || !state.rangeTo || state.rangeFrom > state.rangeTo)
      throw Object.assign(new Error("Choose a valid date range."), {
        code: "invalid_range",
      });
    return { from: state.rangeFrom, to: state.rangeTo };
  }
  const month = state.month;
  if (!Number.isInteger(month) || month < 1 || month > 12)
    throw Object.assign(new Error("Choose a valid month."), {
      code: "invalid_month",
    });
  return {
    from: isoDate(year, month, 1),
    to: isoDate(year, month, utcDate(year, month + 1, 0).getUTCDate()),
  };
}
function utcDate(year, month, day) {
  const date = new Date(0);
  date.setUTCFullYear(year, month - 1, day);
  date.setUTCHours(0, 0, 0, 0);
  return date;
}
function isoDate(year, month, day) {
  return `${String(year).padStart(4, "0")}-${String(month).padStart(2, "0")}-${String(day).padStart(2, "0")}`;
}

function problem(error) {
  return {
    code: error.code ?? "unavailable",
    message: error.message ?? "Calendar service unavailable",
  };
}

function preparedDraft(editor) {
  const draft = structuredClone(editor.draft);
  if (draft.rule?.kind === "custom" && editor.customRulesText !== undefined) {
    try {
      draft.rule.rules = JSON.parse(editor.customRulesText);
    } catch {
      throw Object.assign(new Error("Custom rules must be valid JSON."), {
        code: "invalid_rule_document",
      });
    }
  }
  return draft;
}

function blankRecord(resource, jurisdictions, calendars) {
  const shared = { name: "", isActive: true };
  switch (resource) {
    case "jurisdictions":
      return {
        ...shared,
        code: "",
        type: "state",
        parentJurisdictionId: null,
        defaultTimeZone: "Australia/Brisbane",
      };
    case "holiday-definitions":
      return {
        ...shared,
        rule: { kind: "fixed", month: 1, day: 1 },
        jurisdictionRules: [],
        legislativeReference: "",
      };
    case "calendar-holidays":
      return {
        ...shared,
        calendarId: calendars[0]?.id ?? "",
        holidayType: "custom",
        date: new Date().toISOString().slice(0, 10),
        isRecurring: false,
        notes: "",
      };
    default:
      return {
        ...shared,
        primaryJurisdictionId: jurisdictions[0]?.id ?? "",
        timeZone: "Australia/Brisbane",
        workingDays: 31,
        workingDayStart: 8,
        workingDayEnd: 17,
      };
  }
}
