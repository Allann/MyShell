import { holidayLabel, monthCells } from "./calendar-view-model.js";

const sections = {
  calendars: ["Calendars", "calendar"],
  jurisdictions: ["Jurisdictions", "jurisdiction"],
  "holiday-definitions": ["Holiday definitions", "definition"],
  "calendar-holidays": ["Calendar holidays", "holiday"],
};
const months = [
  "January",
  "February",
  "March",
  "April",
  "May",
  "June",
  "July",
  "August",
  "September",
  "October",
  "November",
  "December",
];
const weekdays = [
  "Monday",
  "Tuesday",
  "Wednesday",
  "Thursday",
  "Friday",
  "Saturday",
  "Sunday",
];
const substitutes = [
  ["noSubstitute", "No substitution"],
  ["moveToMonday", "Move to Monday"],
  ["moveToFriday", "Move to Friday"],
  ["sacredDate", "Sacred date"],
  ["moveToNearestWorkday", "Nearest workday"],
  ["customRule", "Custom rule"],
];
const ruleKinds = [
  ["fixed", "Fixed date"],
  ["relativeWeekday", "Nth or last weekday"],
  ["easter", "Easter offset"],
  ["lunar", "Lunar"],
  ["custom", "Custom formula / conditional / composite"],
];
export const escapeHtml = (value) =>
  String(value ?? "").replace(
    /[&<>"']/g,
    (c) =>
      ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[
        c
      ],
  );
const e = escapeHtml;
const option = (value, label, selected) =>
  `<option value="${e(value)}"${String(value) === String(selected) ? " selected" : ""}>${e(label)}</option>`;
const options = (entries, selected) =>
  entries
    .map((entry) =>
      option(...(Array.isArray(entry) ? entry : [entry, entry]), selected),
    )
    .join("");
const lookups = (entries, selected, empty = "Choose…") =>
  option("", empty, selected) +
  entries.map((entry) => option(entry.id, entry.name, selected)).join("");
const field = (label, key, value, type = "text", extra = "") =>
  `<label>${e(label)}<input data-field="${e(key)}" data-focus="${e(key)}" type="${type}" value="${e(value)}" ${extra}></label>`;
const select = (label, key, content) =>
  `<label>${e(label)}<select aria-label="${e(label)}" data-field="${e(key)}" data-focus="${e(key)}">${content}</select></label>`;
const check = (label, key, value) =>
  `<label class="check"><input data-field="${e(key)}" data-focus="${e(key)}" type="checkbox" ${value ? "checked" : ""}>${e(label)}</label>`;
const area = (label, key, value) =>
  `<label class="wide">${e(label)}<textarea aria-label="${e(label)}" data-field="${e(key)}" data-focus="${e(key)}" rows="5">${e(value)}</textarea></label>`;
const button = (text, action, extra = "") =>
  `<button type="button" data-action="${action}" ${extra}>${e(text)}</button>`;
const modal = (title, body, footer) =>
  `<div class="scrim"><section class="dialog" role="dialog" aria-modal="true" aria-label="${e(title)}"><header><h2>${e(title)}</h2></header>${body}<footer>${footer}</footer></section></div>`;

export function renderCalendar(state) {
  const [title, singular] = sections[state.section];
  return `<header class="page-header"><div><p class="eyebrow">Calendar workspace</p><h1>${title}</h1></div><span class="tag">Independent widget</span></header>
  <nav aria-label="Calendar workspace">${Object.entries(sections)
    .map(
      ([key, [label]]) =>
        `<a href="/views/${key}" data-section="${key}" ${key === state.section ? 'aria-current="page"' : ""}>${label}</a>`,
    )
    .join("")}</nav>
  ${state.error ? `<p class="error" role="alert">${e(state.error.message)} <small>${e(state.error.code)}</small></p>` : ""}
  ${state.message ? `<p class="notice" role="status">${e(state.message)}</p>` : ""}
  <section class="panel"><div class="toolbar"><div class="filters">${field("Search", "search", state.search, "search")}${select(
    "Active status",
    "isActive",
    options(
      [
        ["", "All records"],
        ["true", "Active"],
        ["false", "Inactive"],
      ],
      state.isActive,
    ),
  )}${select(
    "Order",
    "order",
    options(
      [
        ["name", "Name"],
        ["name_desc", "Name descending"],
      ],
      state.order,
    ),
  )}</div><div class="actions">${button("Refresh", "refresh")}${state.section === "holiday-definitions" ? button("Generate holidays", "open-generation") : ""}${state.canChange ? button(`New ${singular}`, "new", 'class="primary"') : ""}</div></div>
  ${resourceFilters(state)}${state.busy ? '<p role="status">Loading records…</p>' : ""}${list(state)}<div class="pager"><span>${state.total} records · Page ${state.page}</span>${button("Previous page", "previous", state.page <= 1 ? "disabled" : "")}${button("Next page", "next", state.page * state.pageSize >= state.total ? "disabled" : "")}</div></section>
  ${state.section === "calendars" ? calendarView(state) : ""}${state.editor ? editor(state) : ""}${state.pendingDelete ? removal(state.pendingDelete) : ""}${state.previewOpen ? preview(state) : ""}${state.generationOpen ? generation(state) : ""}`;
}
/** Calendars are retired, never deleted; other records are deleted once nothing references them. */
function removal(record) {
  if (record.retire)
    return modal("Retire calendar", `<p>Retire <strong>${e(record.name)}</strong>? Retirement is final: the calendar keeps its holidays and date queries but can no longer be changed, and other widgets see it as retired.</p>`, button("Cancel retirement", "cancel-delete") + button("Retire calendar", "delete", 'class="danger"'));
  return modal("Delete record", `<p>Delete <strong>${e(record.name)}</strong>? Referenced records must be removed first.</p>`, button("Cancel deletion", "cancel-delete") + button("Delete record", "delete", 'class="danger"'));
}
function resourceFilters(state) {
  const filters = state.filters ?? {};
  if (state.section === "calendars")
    return `<div class="filters resource-filters">${check("Show retired", "includeRetired", state.includeRetired)}</div>`;
  if (state.section === "holiday-definitions")
    return `<div class="filters resource-filters">${select("Filter calculation method", "filter.calculationMethod", option("", "All methods", filters.calculationMethod) + options(ruleKinds, filters.calculationMethod))}</div>`;
  if (state.section !== "calendar-holidays") return "";
  return `<div class="filters resource-filters">${select("Filter calendar", "filter.calendarId", lookups(state.calendars, filters.calendarId, "All calendars"))}${select(
    "Filter holiday type",
    "filter.holidayType",
    options(
      [
        ["", "All types"],
        ["publicHoliday", "Public holiday"],
        ["bankHoliday", "Bank holiday"],
        ["restrictedTradingDay", "Restricted trading day"],
        ["custom", "Custom"],
        ["optionalHoliday", "Optional holiday"],
      ],
      filters.holidayType,
    ),
  )}${field("Filter from date", "filter.from", filters.from, "date")}${field("Filter to date", "filter.to", filters.to, "date")}</div>`;
}
const status = (r) =>
  r.isRetired
    ? '<span class="status retired">Retired</span>'
    : `<span class="status ${r.isActive ? "active" : ""}">${r.isActive ? "Active" : "Inactive"}</span>`;
function list(state) {
  if (!state.items.length)
    return `<div class="empty"><h2>No records found</h2><p>${state.canChange ? "Create a record or change the filters to get started." : "Change the filters to see more."}</p></div>`;
  const detail = (r) =>
    state.section === "jurisdictions"
      ? `${r.code} · ${r.type}`
      : state.section === "holiday-definitions"
        ? (ruleKinds.find(([key]) => key === r.rule?.kind)?.[1] ?? "")
        : state.section === "calendar-holidays"
          ? `${r.date} · ${r.holidayType}${r.isRecurring ? " · Annual" : ""}`
          : `${r.timeZone} · ${r.workingDayStart}:00–${r.workingDayEnd}:00`;
  return `<div class="table-scroll"><table><thead><tr><th>Name</th><th>Details</th><th>Status</th><th><span class="sr-only">Actions</span></th></tr></thead><tbody>${state.items.map((r) => `<tr><td>${e(r.name)}</td><td>${e(detail(r))}</td><td>${status(r)}</td><td class="row-actions">${state.section === "calendars" ? button("View", "view", `data-id="${e(r.id)}" aria-label="View ${e(r.name)}"`) : ""}${state.section === "holiday-definitions" ? button("Preview", "open-preview", `data-id="${e(r.id)}" aria-label="Preview ${e(r.name)}"`) : ""}${r.isRetired || !state.canChange ? "" : button("Edit", "edit", `data-id="${e(r.id)}" aria-label="Edit ${e(r.name)}"`)}${r.isRetired || !state.canChange ? "" : state.section === "calendars" ? button("Retire", "ask-delete", `data-id="${e(r.id)}" aria-label="Retire ${e(r.name)}"`) : button("Delete", "ask-delete", `data-id="${e(r.id)}" aria-label="Delete ${e(r.name)}"`)}</td></tr>`).join("")}</tbody></table></div>`;
}
function editor(state) {
  const { resource, draft, saving } = state.editor;
  let body = field(
    "Name",
    "name",
    draft.name,
    "text",
    'required maxlength="200"',
  );
  if (resource === "jurisdictions")
    body +=
      field("Code", "code", draft.code, "text", "required") +
      select(
        "Type",
        "type",
        options(
          ["federal", "state", "territory", "local", "regional", "special"],
          draft.type,
        ),
      ) +
      select(
        "Parent jurisdiction",
        "parentJurisdictionId",
        lookups(
          state.jurisdictions.filter((r) => r.id !== draft.id),
          draft.parentJurisdictionId,
          "No parent",
        ),
      ) +
      field("Default time zone", "defaultTimeZone", draft.defaultTimeZone);
  if (resource === "calendars")
    body +=
      select(
        "Primary jurisdiction",
        "primaryJurisdictionId",
        lookups(state.jurisdictions, draft.primaryJurisdictionId),
      ) +
      field("Time zone", "timeZone", draft.timeZone) +
      `<fieldset class="wide"><legend>Working weekdays</legend><div class="weekdays">${weekdays.map((day, index) => check(day, `weekday.${2 ** index}`, (draft.workingDays & (2 ** index)) !== 0)).join("")}</div></fieldset>` +
      field(
        "Working day start",
        "workingDayStart",
        draft.workingDayStart,
        "number",
        'min="0" max="23"',
      ) +
      field(
        "Working day end",
        "workingDayEnd",
        draft.workingDayEnd,
        "number",
        'min="1" max="24"',
      );
  if (resource === "holiday-definitions") body += definitionFields(state);
  if (resource === "calendar-holidays")
    body +=
      select(
        "Calendar",
        "calendarId",
        lookups(state.calendars, draft.calendarId),
      ) +
      field("Date", "date", draft.date, "date") +
      select(
        "Holiday type",
        "holidayType",
        options(
          [
            ["publicHoliday", "Public holiday"],
            ["bankHoliday", "Bank holiday"],
            ["restrictedTradingDay", "Restricted trading day"],
            ["custom", "Custom"],
            ["optionalHoliday", "Optional holiday"],
          ],
          draft.holidayType,
        ),
      ) +
      check("Repeats annually", "isRecurring", draft.isRecurring) +
      area("Notes", "notes", draft.notes);
  body += check("Active", "isActive", draft.isActive);
  return modal(
    `${draft.id ? "Edit" : "New"} ${sections[resource][1]}`,
    `<form id="editor-form"><div class="form-grid">${body}</div></form>`,
    button("Cancel", "cancel") +
      button(
        saving ? "Saving…" : "Save",
        "save",
        saving ? "disabled" : 'class="primary"',
      ),
  );
}
function definitionFields(state) {
  const { draft } = state.editor;
  const rule = draft.rule;
  let body = select(
    "Calculation method",
    "rule.kind",
    options(ruleKinds, rule.kind),
  );
  if (["fixed", "relativeWeekday", "lunar"].includes(rule.kind))
    body += field(
      "Month",
      "rule.month",
      rule.month,
      "number",
      `min="1" max="${rule.kind === "lunar" ? 13 : 12}"`,
    );
  if (["fixed", "lunar"].includes(rule.kind))
    body += field("Day", "rule.day", rule.day, "number", 'min="1" max="31"');
  if (rule.kind === "relativeWeekday")
    body +=
      select(
        "Week",
        "rule.week",
        options(
          [
            [1, "First"],
            [2, "Second"],
            [3, "Third"],
            [4, "Fourth"],
            [5, "Fifth"],
            [-1, "Last"],
          ],
          rule.week,
        ),
      ) +
      select(
        "Weekday",
        "rule.dayOfWeek",
        options(
          weekdays.map((day, index) => [index + 1, day]),
          rule.dayOfWeek,
        ),
      );
  if (rule.kind === "easter")
    body += field("Days from Easter", "rule.offset", rule.offset, "number");
  if (rule.kind === "lunar")
    body +=
      select(
        "Lunar calendar",
        "rule.calendar",
        options(["Chinese", "Islamic", "Hebrew"], rule.calendar),
      ) + check("Leap month (Chinese)", "rule.isLeapMonth", rule.isLeapMonth);
  if (rule.kind === "custom")
    body +=
      area(
        "Custom rules JSON",
        "customRulesText",
        state.editor.customRulesText ?? JSON.stringify(rule.rules, null, 2),
      ) +
      '<p class="hint wide">Use Formula, ordered Conditional, or Composite FIRST / LAST / AVERAGE rules. Formulas support EASTER, FIRST_WEEKDAY(month), LAST_WEEKDAY(month), and month/day with day offsets.</p>';
  body +=
    field(
      "Legislative reference",
      "legislativeReference",
      draft.legislativeReference,
    ) +
    `<fieldset class="wide"><legend>Jurisdiction observation rules</legend>${(draft.jurisdictionRules ?? []).map((r, i) => observationFields(state, r, i)).join("")}${button("Add observation rule", "add-observation")}</fieldset>`;
  return body;
}
function observationFields(state, rule, index) {
  const prefix = `observation.${index}.`;
  return `<div class="observation form-grid">${select("Jurisdiction", prefix + "jurisdictionId", lookups(state.jurisdictions, rule.jurisdictionId))}${select("Substitute rule", prefix + "substituteRule", options(substitutes, rule.substituteRule))}${check("Observed", prefix + "isObserved", rule.isObserved)}${field("Local name", prefix + "localName", rule.localName)}${field("Effective from", prefix + "effectiveFrom", rule.effectiveFrom, "date")}${field("Effective to", prefix + "effectiveTo", rule.effectiveTo, "date")}${area("Observation notes", prefix + "notes", rule.notes)}${button("Remove observation rule", "remove-observation", `data-index="${index}"`)}</div>`;
}
function results(items) {
  return items.length
    ? `<div class="table-scroll"><table><thead><tr><th>Year</th><th>Name</th><th>Calculated date</th><th>Observed date</th><th>Method</th></tr></thead><tbody>${items.map((r) => `<tr><td>${e(r.year)}</td><td>${e(r.name)}</td><td>${e(r.calculatedDate)}</td><td>${e(r.observedDate)}${r.isSubstitute ? " (substitute)" : ""}</td><td>${e(r.calculationMethod)}</td></tr>`).join("")}</tbody></table></div>`
    : '<p class="hint">No calculated occurrences.</p>';
}
function preview(state) {
  return modal(
    `Preview ${state.previewDefinition?.name ?? "definition"}`,
    `<div class="form-grid">${field("Years", "previewYears", state.previewYears ?? `${state.year},${state.year + 1}`)}${select("Preview substitute rule", "previewSubstitute", options(substitutes, state.previewSubstitute ?? "noSubstitute"))}</div>${results(state.preview)}`,
    button("Close preview", "close-preview") +
      button(
        state.previewBusy ? "Calculating…" : "Calculate preview",
        "preview",
        state.previewBusy ? "disabled" : 'class="primary"',
      ),
  );
}
function generation(state) {
  return modal(
    "Generate holidays",
    `<div class="form-grid">${select("Generation jurisdiction", "generationJurisdiction", lookups(state.jurisdictions, state.generationJurisdiction ?? state.jurisdictions[0]?.id))}${field("Generation year", "generationYear", state.generationYear ?? state.year, "number", 'min="1" max="9999"')}${select("Definition", "generationDefinition", lookups(state.definitions, state.generationDefinition, "All definitions"))}</div>${conflicts(state.conflicts)}${results(state.generation)}`,
    button("Close generation", "close-generation") +
      button(
        state.generationBusy ? "Generating…" : "Generate",
        "generate",
        state.generationBusy ? "disabled" : 'class="primary"',
      ),
  );
}
function conflicts(values = []) {
  return values.length
    ? `<aside class="conflicts"><h3>Coincident holidays</h3><ul>${values.map((r) => `<li>${e(r.date ?? r.observedDate)} ${e(r.names?.join(", ") ?? r.message ?? JSON.stringify(r))}</li>`).join("")}</ul></aside>`
    : "";
}
function calendarView(state) {
  return `<section class="panel calendar-panel"><div class="toolbar"><h2>Calendar detail</h2>${select("Displayed calendar", "selectedCalendarId", lookups(state.calendars, state.selectedCalendarId))}</div>${
    state.selectedCalendarId
      ? `<div class="toolbar period"><div class="actions">${["month", "year", "range"].map((mode) => button(mode === "range" ? "Date range" : `${mode[0].toUpperCase()}${mode.slice(1)} view`, `period-${mode}`, `aria-pressed="${state.viewMode === mode}"`)).join("")}</div>${field("Year", "year", state.year, "number", 'min="1" max="9999"')}${
          state.viewMode === "month"
            ? select(
                "Month",
                "month",
                options(
                  months.map((m, i) => [i + 1, m]),
                  state.month,
                ),
              )
            : ""
        }${state.viewMode === "range" ? field("From date", "rangeFrom", state.rangeFrom ?? `${state.year}-01-01`, "date") + field("To date", "rangeTo", state.rangeTo ?? `${state.year}-12-31`, "date") : ""}</div>${state.datesBusy ? '<p role="status">Loading calendar dates…</p>' : ""}${state.calendar ? `<p class="hint">${e(state.calendar.name)} · ${e(state.calendar.timeZone)} · Working days ${e(weekdays.filter((_day, index) => (state.calendar.workingDays & (2 ** index)) !== 0).join(", "))} · Working hours ${e(state.calendar.workingDayStart)}:00–${e(state.calendar.workingDayEnd)}:00</p>` : ""}${conflicts(state.dateConflicts)}${state.viewMode === "year" ? `<div class="year-grid">${months.map((m, i) => monthGrid(state, i + 1, m, true)).join("")}</div>` : state.viewMode === "range" ? dateRange(state) : monthGrid(state, state.month, `${months[state.month - 1]} ${state.year}`)}<p class="hint">Tinted dates are working days. Holiday labels show calculated and observed dates when they differ.</p>`
      : '<p class="hint">Open a calendar to browse its working days and holidays.</p>'
  }</section>`;
}
function monthGrid(state, month, title, compact = false) {
  const byDate = new Map(state.dates.map((day) => [day.date, day]));
  return `<section class="month ${compact ? "compact" : ""}"><h${compact ? 3 : 2}>${e(title)}</h${compact ? 3 : 2}><div class="month-grid">${weekdays.map((day) => `<div class="day-heading" aria-label="${day}">${day.slice(0, 3)}</div>`).join("")}${monthCells(
    state.year,
    month,
  )
    .map((date) => {
      const day = byDate.get(date);
      return date
        ? `<div class="day ${day?.isWorkingDay ? "working" : ""} ${day?.holidays?.length ? "holiday" : ""}" aria-label="${date}"><span class="day-number">${Number(date.slice(-2))}</span>${(day?.holidays ?? []).map((h) => `<span class="holiday-name" title="${e(`${holidayLabel(h, date)}: calculated ${h.calculatedDate}, observed ${h.observedDate}${h.jurisdictions?.length ? `; ${h.jurisdictions.join(", ")}` : ""}`)}">${e(holidayLabel(h, date))}${h.calculatedDate !== h.observedDate && !h.isAdditional ? `<small>${e(h.calculatedDate)} → ${e(h.observedDate)}</small>` : ""}</span>`).join("")}</div>`
        : '<div class="day empty-day"></div>';
    })
    .join("")}</div></section>`;
}
function dateRange(state) {
  return `<div class="table-scroll"><table><thead><tr><th>Date</th><th>Working day</th><th>Holidays</th></tr></thead><tbody>${state.dates.map((day) => `<tr><td>${e(day.date)}</td><td>${day.isWorkingDay ? "Yes" : "No"}</td><td>${(day.holidays ?? []).map((h) => `${e(holidayLabel(h, day.date))} (${e(h.calculatedDate)} → ${e(h.observedDate)})`).join("<br>")}</td></tr>`).join("")}</tbody></table></div>`;
}
