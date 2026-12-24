import test from "node:test";
import assert from "node:assert/strict";
import {
  CalendarViewModel,
  holidayLabel,
  monthCells,
} from "../../../src/Calendar/Calendars/wwwroot/calendar-view-model.js";

import { renderCalendar } from "../../../src/Calendar/Calendars/wwwroot/calendar-renderer.js";

function service(overrides = {}) {
  return {
    async list(resource, query) {
      return {
        items: [{ id: resource, name: "Workshop", version: 1 }],
        total: 1,
        page: query.page,
        pageSize: query.pageSize,
      };
    },
    ...overrides,
  };
}

test("dialog and navigation actions keep view logic in the view model", async () => {
  const previews = [];
  const generations = [];
  const vm = new CalendarViewModel(
    service({
      async preview(request) {
        previews.push(request);
        return { items: [] };
      },
      async generate(request) {
        generations.push(request);
        return { items: [], conflicts: [] };
      },
    }),
    { today: "2027-12-15" },
  );
  vm.set({ jurisdictions: [{ id: "national" }], search: "old", page: 3 });
  const record = {
    name: "Fixture",
    rule: { kind: "fixed", month: 12, day: 25 },
  };
  vm.openPreview(record);
  vm.updateField("previewYears", "2026, 2027;2028");
  await vm.calculatePreview();
  assert.deepEqual(previews[0].years, [2026, 2027, 2028]);
  assert.deepEqual(previews[0].rule, record.rule);
  vm.closePreview();
  assert.equal(vm.state.previewOpen, false);
  vm.openGeneration();
  vm.updateField("generationYear", 2028);
  await vm.calculateGeneration();
  assert.deepEqual(generations[0], {
    jurisdictionId: "national",
    year: 2028,
    definitionId: undefined,
  });
  vm.closeGeneration();
  assert.equal(vm.state.generationOpen, false);
  await vm.navigate("jurisdictions");
  assert.equal(vm.state.section, "jurisdictions");
  assert.equal(vm.state.search, "");
  assert.equal(vm.state.page, 1);
});

test("resource filters and draft field conversions are shared by all presentation controls", async () => {
  const queries = [];
  const vm = new CalendarViewModel(
    service({
      async list(_resource, query) {
        queries.push(query);
        return { items: [], total: 0 };
      },
    }),
    { section: "calendar-holidays" },
  );
  await vm.updateField("filter.calendarId", "workshop");
  await vm.updateField("filter.holidayType", "bankHoliday");
  assert.equal(queries.at(-1).calendarId, "workshop");
  assert.equal(queries.at(-1).holidayType, "bankHoliday");
  vm.newRecord("calendars");
  vm.updateField("weekday.32", true);
  vm.updateField("weekday.1", false);
  assert.equal(vm.state.editor.draft.workingDays, 62);
  vm.newRecord("holiday-definitions");
  vm.updateField("rule.kind", "relativeWeekday");
  vm.updateField("rule.week", "-1");
  assert.equal(vm.state.editor.draft.rule.week, -1);
  vm.addObservationRule();
  vm.updateField("observation.0.localName", "Local");
  vm.updateField("observation.0.effectiveFrom", "");
  assert.equal(vm.state.editor.draft.jurisdictionRules[0].localName, "Local");
  assert.equal(vm.state.editor.draft.jurisdictionRules[0].effectiveFrom, null);
});

test("loads a bounded filtered resource list and publishes loading/result states", async () => {
  const queries = [];
  const vm = new CalendarViewModel(
    service({
      async list(resource, query) {
        queries.push({ resource, query });
        return { items: [{ id: "one", name: "Workshop" }], total: 1 };
      },
    }),
  );
  const seen = [];
  vm.subscribe((state) => seen.push(state.busy));
  await vm.search("Work");
  assert.equal(vm.state.items[0]?.name, "Workshop");
  assert.equal(queries[0].resource, "calendars");
  assert.equal(queries[0].query.search, "Work");
  assert.equal(queries[0].query.pageSize, 20);
  assert.deepEqual(seen, [false, true, false]);
});

test("separate presentations keep independent filters and list state", async () => {
  const sharedService = service();
  const first = new CalendarViewModel(sharedService);
  const second = new CalendarViewModel(sharedService, {
    section: "jurisdictions",
  });
  await first.search("Workshop");
  await second.refresh();
  assert.equal(first.state.search, "Workshop");
  assert.equal(second.state.search, "");
  assert.equal(second.state.section, "jurisdictions");
  assert.equal(second.state.items[0]?.id, "jurisdictions");
});

test("an older list response cannot overwrite a newer search", async () => {
  let resolveOld;
  const vm = new CalendarViewModel(
    service({
      async list(_resource, query) {
        if (query.search === "old")
          return new Promise((resolve) => {
            resolveOld = resolve;
          });
        return { items: [{ id: "new" }], total: 1 };
      },
    }),
  );
  const old = vm.search("old");
  await vm.search("new");
  resolveOld({ items: [{ id: "old" }], total: 1 });
  await old;
  assert.equal(vm.state.items[0]?.id, "new");
  assert.equal(vm.state.search, "new");
});

test("a failed load is visible and can be retried without losing presentation state", async () => {
  let fail = true;
  const vm = new CalendarViewModel(
    service({
      async list() {
        if (fail)
          throw Object.assign(new Error("Service unavailable"), {
            code: "unavailable",
          });
        return { items: [], total: 0 };
      },
    }),
  );
  await vm.search("keep this");
  assert.equal(vm.state.error?.code, "unavailable");
  assert.equal(vm.state.busy, false);
  assert.equal(vm.state.search, "keep this");
  fail = false;
  await vm.refresh();
  assert.equal(vm.state.error, null);
  assert.deepEqual(vm.state.items, []);
});

test("every record family has a standalone create/save workflow", async () => {
  const saved = [];
  const vm = new CalendarViewModel(
    service({
      async save(resource, draft) {
        saved.push({ resource, draft });
        return { ...draft, id: "saved", version: 1 };
      },
    }),
  );
  for (const resource of [
    "calendars",
    "jurisdictions",
    "holiday-definitions",
    "calendar-holidays",
  ]) {
    vm.newRecord(resource);
    assert.equal(vm.state.editor?.resource, resource);
    vm.updateDraft({ name: `New ${resource}` });
    assert.equal(await vm.saveEditor(), true);
    assert.equal(vm.state.editor, null);
  }
  assert.equal(saved.length, 4);
  assert.equal(saved[0].draft.name, "New calendars");
  assert.ok(!JSON.stringify(saved).match(/organization|organisation|siteId/i));
});

test("stale-edit failures retain user input and the original version", async () => {
  const vm = new CalendarViewModel(
    service({
      async get() {
        return { id: "calendar", name: "Original", version: 4 };
      },
      async save() {
        throw Object.assign(new Error("Another editor saved a newer version"), {
          code: "stale_version",
        });
      },
    }),
  );
  await vm.editRecord({ id: "calendar" });
  assert.equal(vm.state.editor?.draft.version, 4);
  vm.updateDraft({ name: "Unsaved input" });
  assert.equal(await vm.saveEditor(), false);
  assert.equal(vm.state.editor?.draft.name, "Unsaved input");
  assert.equal(vm.state.editor?.draft.version, 4);
  assert.equal(vm.state.error?.code, "stale_version");
});

test("delete uses the displayed record revision and shows in-use failures", async () => {
  let args;
  const vm = new CalendarViewModel(
    service({
      async remove(...values) {
        args = values;
        throw Object.assign(new Error("Jurisdiction is in use"), {
          code: "record_in_use",
        });
      },
    }),
    { section: "jurisdictions" },
  );
  vm.askDelete({ id: "jurisdiction", name: "Queensland", version: 7 });
  assert.equal(vm.state.pendingDelete?.retire, false);
  assert.equal(await vm.confirmDelete(), false);
  assert.deepEqual(args, ["jurisdictions", "jurisdiction", 7]);
  assert.equal(vm.state.error?.code, "record_in_use");
  assert.equal(vm.state.pendingDelete?.name, "Queensland");
});

test("a calendar's row action retires it with the displayed revision instead of deleting it", async () => {
  const retired = [];
  const removed = [];
  const lists = [];
  const vm = new CalendarViewModel(
    service({
      async list(resource, query) {
        lists.push({ resource, query });
        return { items: [], total: 0 };
      },
      async retire(...values) {
        retired.push(values);
        return { id: "calendar", version: 8, isRetired: true };
      },
      async remove(...values) {
        removed.push(values);
      },
    }),
  );
  vm.askDelete({ id: "calendar", name: "Workshop", version: 7 });
  assert.equal(vm.state.pendingDelete?.retire, true);
  assert.equal(await vm.confirmDelete(), true);
  assert.deepEqual(retired, [["calendar", 7]]);
  assert.deepEqual(removed, []);
  assert.equal(vm.state.pendingDelete, null);
  assert.equal(vm.state.message, "Calendar retired.");
  assert.ok(lists.some((call) => call.resource === "calendars"));
});

test("a stale or already retired calendar keeps the retire confirmation open with the problem", async () => {
  const vm = new CalendarViewModel(
    service({
      async retire() {
        throw Object.assign(new Error("The calendar is retired"), {
          code: "calendar_retired",
        });
      },
    }),
  );
  vm.askDelete({ id: "calendar", name: "Workshop", version: 7 });
  assert.equal(await vm.confirmDelete(), false);
  assert.equal(vm.state.error?.code, "calendar_retired");
  assert.equal(vm.state.pendingDelete?.name, "Workshop");
});

test("show retired lists retired calendars only while chosen and resets on navigation", async () => {
  const queries = [];
  const vm = new CalendarViewModel(
    service({
      async list(resource, query) {
        queries.push({ resource, query });
        return { items: [], total: 0 };
      },
    }),
  );
  await vm.refresh();
  assert.equal(queries.at(-1).query.includeRetired, undefined);
  await vm.updateField("includeRetired", true);
  assert.equal(vm.state.includeRetired, true);
  assert.equal(queries.at(-1).resource, "calendars");
  assert.equal(queries.at(-1).query.includeRetired, true);
  assert.equal(vm.state.page, 1);
  await vm.navigate("jurisdictions");
  assert.equal(vm.state.includeRetired, false);
  assert.equal(queries.at(-1).query.includeRetired, undefined);
});

test("lunar editor and observations retain the complete rule for preview", async () => {
  let request;
  const vm = new CalendarViewModel(
    service({
      async preview(body) {
        request = body;
        return {
          items: [
            {
              year: 2026,
              calculatedDate: "2026-02-17",
              observedDate: "2026-02-17",
            },
          ],
        };
      },
    }),
    { section: "holiday-definitions" },
  );
  vm.newRecord();
  vm.updateDraft({ name: "Lunar fixture" });
  vm.setRuleKind("lunar");
  vm.updateRule({ calendar: "Chinese", month: 1, day: 1, isLeapMonth: false });
  vm.addObservationRule();
  vm.updateObservationRule(0, {
    jurisdictionId: "qld",
    substituteRule: "moveToMonday",
    effectiveFrom: "2026-01-01",
    notes: "Fixture",
  });
  assert.equal(vm.state.editor.draft.jurisdictionRules[0]?.notes, "Fixture");
  assert.equal(
    await vm.previewDefinition({
      years: [2026, 2027],
      substituteRule: "moveToMonday",
    }),
    true,
  );
  assert.equal(request.rule.kind, "lunar");
  assert.equal(request.rule.calendar, "Chinese");
  assert.deepEqual(request.years, [2026, 2027]);
  assert.equal(vm.state.preview[0]?.calculatedDate, "2026-02-17");
  vm.removeObservationRule(0);
  assert.deepEqual(vm.state.editor.draft.jurisdictionRules, []);
});

test("custom conditional and composite rule documents are submitted intact", async () => {
  const bodies = [];
  const vm = new CalendarViewModel(
    service({
      async preview(body) {
        bodies.push(body);
        return { items: [] };
      },
    }),
    { section: "holiday-definitions" },
  );
  vm.newRecord();
  vm.setRuleKind("custom");
  for (const rules of [
    {
      ruleType: "Conditional",
      conditions: [{ condition: "LEAP", formula: "1/1 + 1" }],
      defaultFormula: "EASTER - 2",
    },
    {
      ruleType: "Composite",
      compositeOperation: "AVERAGE",
      subRules: [
        { name: "first", formula: "1/1 + 1" },
        { name: "second", formula: "1/1 + 2" },
      ],
    },
  ]) {
    vm.setCustomRulesText(JSON.stringify(rules));
    assert.equal(await vm.previewDefinition({ years: [2026] }), true);
    assert.deepEqual(bodies.at(-1).rule.rules, rules);
  }
});

test("malformed custom JSON does not save or lose editor input", async () => {
  let writes = 0;
  const vm = new CalendarViewModel(
    service({
      async save() {
        writes++;
      },
    }),
    { section: "holiday-definitions" },
  );
  vm.newRecord();
  vm.setRuleKind("custom");
  vm.setCustomRulesText("{broken");
  assert.equal(await vm.saveEditor(), false);
  assert.equal(writes, 0);
  assert.equal(vm.state.error?.code, "invalid_rule_document");
  assert.equal(vm.state.editor?.customRulesText, "{broken");
});

test("generation sends explicit year, jurisdiction and optional definition without saving records", async () => {
  let body;
  const vm = new CalendarViewModel(
    service({
      async generate(request) {
        body = request;
        return {
          items: [{ name: "Fixture", observedDate: "2027-01-01" }],
          conflicts: [],
        };
      },
    }),
  );
  assert.equal(
    await vm.generateHolidays({
      jurisdictionId: "local",
      year: 2027,
      definitionId: "holiday",
    }),
    true,
  );
  assert.deepEqual(body, {
    jurisdictionId: "local",
    year: 2027,
    definitionId: "holiday",
  });
  assert.equal(vm.state.generation[0]?.name, "Fixture");
});

test("initialization loads lookup catalogs and keeps future edits outside the backend", async () => {
  const vm = new CalendarViewModel(service());
  await vm.initialize();
  assert.equal(vm.state.jurisdictions?.[0].id, "jurisdictions");
  assert.equal(vm.state.calendars?.[0].id, "calendars");
});

test("month/year/range selection requests exact date-only bounds independently per view", async () => {
  const ranges = [];
  const api = service({
    async dates(id, range) {
      ranges.push({ id, ...range });
      return {
        calendar: { id, name: "Workshop" },
        items: [{ date: range.from, isWorkingDay: false, holidays: [] }],
      };
    },
  });
  const first = new CalendarViewModel(api, { today: "2027-12-15" });
  const second = new CalendarViewModel(api, { today: "2028-03-10" });
  await first.selectCalendar("workshop");
  assert.deepEqual(ranges[0], {
    id: "workshop",
    from: "2027-12-01",
    to: "2027-12-31",
  });
  await first.setPeriod({ viewMode: "year", year: 2028 });
  assert.deepEqual(ranges[1], {
    id: "workshop",
    from: "2028-01-01",
    to: "2028-12-31",
  });
  await second.selectCalendar("other");
  assert.equal(second.state.month, 3);
  assert.equal(first.state.year, 2028);
  assert.equal(first.state.viewMode, "year");
  await first.setPeriod({
    viewMode: "range",
    rangeFrom: "2021-12-31",
    rangeTo: "2022-01-01",
  });
  assert.equal(ranges.at(-1).from, "2021-12-31");
  assert.equal(first.state.dates[0].date, "2021-12-31");
});

test("calendar grid uses date-only weekdays including years below 100 and leap years", () => {
  assert.equal(monthCells(2027, 12)[2], "2027-12-01");
  assert.equal(monthCells(2027, 12).filter(Boolean).length, 31);
  assert.ok(monthCells(2028, 2).includes("2028-02-29"));
  assert.equal(monthCells(1, 1)[0], "0001-01-01");
});

test("declared shell commands invoke the same editor actions as visible controls", () => {
  const vm = new CalendarViewModel(service());
  assert.equal(vm.execute("new-definition"), true);
  assert.equal(vm.state.editor?.resource, "holiday-definitions");
  assert.equal(vm.execute("new-calendar"), true);
  assert.equal(vm.state.editor?.resource, "calendars");
  assert.equal(vm.execute("new-jurisdiction"), true);
  assert.equal(vm.state.editor?.resource, "jurisdictions");
  assert.equal(vm.execute("new-holiday"), true);
  assert.equal(vm.state.editor?.resource, "calendar-holidays");
  const before = vm.state;
  assert.equal(vm.execute("undeclared"), false);
  assert.equal(vm.state, before);
});

test("the developer-only loader adds the Australian sample data and shows what changed", async () => {
  const loads = [];
  const listed = [];
  const vm = new CalendarViewModel(
    service({
      async loadAustralianHolidays() {
        loads.push(true);
        return { created: loads.length === 1 ? 40 : 0 };
      },
      async list(resource, query) {
        listed.push(resource);
        return { items: [], total: 0, page: query.page, pageSize: query.pageSize };
      },
    }),
  );
  assert.equal(vm.execute("load-australian-holidays"), true);
  await vm.loading;
  assert.equal(loads.length, 1);
  assert.equal(vm.state.section, "calendars");
  assert.ok(listed.includes("calendars") && listed.includes("jurisdictions"));
  assert.equal(vm.state.message, "Loaded 40 Australian holiday records.");
  await vm.loadAustralianHolidays();
  assert.equal(vm.state.message, "Australian holidays are already loaded.");
});

test("a failed sample load is reported and nothing else changes", async () => {
  const vm = new CalendarViewModel(
    service({
      async loadAustralianHolidays() {
        throw Object.assign(new Error("Calendar service unavailable"), { status: 503 });
      },
    }),
  );
  await vm.loadAustralianHolidays();
  assert.ok(vm.state.error);
  assert.equal(vm.state.busy, false);
});
test("holidays of state jurisdictions are labelled with them; additional days say so", () => {
  const base = { name: "Labour Day", calculatedDate: "2027-05-03", observedDate: "2027-05-03", isSubstitute: false, isAdditional: false };
  assert.equal(holidayLabel({ ...base, source: "subdivision", jurisdictions: ["NT", "QLD"] }), "Labour Day — NT, QLD");
  assert.equal(holidayLabel({ ...base, source: "public", jurisdictions: ["AU", "ACT"] }), "Labour Day");
  assert.equal(holidayLabel({ ...base, source: "calendar", jurisdictions: [] }), "Labour Day");
  const christmas = { ...base, name: "Christmas Day", source: "public", calculatedDate: "2027-12-25", observedDate: "2027-12-27", isSubstitute: true, isAdditional: true };
  assert.equal(holidayLabel(christmas, "2027-12-27"), "Christmas Day (additional day for 2027-12-25)");
  assert.equal(holidayLabel(christmas, "2027-12-25"), "Christmas Day");
});
test("a holiday moved to Monday names its kept weekend date as the additional public holiday", () => {
  const anzac = { name: "Anzac Day", source: "subdivision", jurisdictions: ["ACT"], calculatedDate: "2027-04-25", observedDate: "2027-04-26", isSubstitute: true, isAdditional: true, additionalDate: "2027-04-25" };
  assert.equal(holidayLabel(anzac, "2027-04-25"), "Additional public holiday for Anzac Day — ACT");
  assert.equal(holidayLabel(anzac, "2027-04-26"), "Anzac Day — ACT");
});

test("someone who may not change Calendar sees no way to, and a shell command says why", async () => {
  const records = { list: async () => ({ items: [{ id: "national", name: "National", version: 1, isActive: true }], total: 1 }) };
  const vm = new CalendarViewModel(service({ ...records, me: async () => ({ canChange: false }) }));
  await vm.initialize();
  assert.doesNotMatch(renderCalendar(vm.state), /New calendar|data-action="edit"|data-action="ask-delete"/);
  assert.match(renderCalendar(vm.state), /data-action="view"/);
  for (const command of ["new-calendar", "new-jurisdiction", "new-definition", "new-holiday", "load-australian-holidays"]) {
    vm.set({ error: null });
    assert.equal(vm.execute(command), true);
    assert.equal(vm.state.editor, null);
    assert.equal(vm.state.error.message, "Only a platform administrator can change Calendar.");
  }
  assert.equal(vm.execute("generate-holidays"), true);
  assert.equal(vm.state.generationOpen, true);
});

test("someone who may change Calendar is offered the changes", async () => {
  const vm = new CalendarViewModel(service({ me: async () => ({ canChange: true }) }));
  await vm.initialize();
  assert.match(renderCalendar(vm.state), /New calendar/);
  assert.match(renderCalendar(vm.state), /data-action="edit"/);
});
