// Pure HTML rendering of view-model state; every action is a data-action, every input a data-field.
// The API decides who may approve or administer; this shows whatever it returned.

export const escapeHtml = (value) =>
  String(value ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
const e = escapeHtml;

const viewTitles = { "my-leave": "My leave", approvals: "Approvals", "whos-away": "Who's away", administration: "Leave administration" };
const statusLabels = { requested: "Pending", approved: "Approved", declined: "Declined", cancelled: "Cancelled" };
const kindLabels = { opening: "Opening balance", accrual: "Accrual", correction: "Correction", adjustment: "Adjustment", deduction: "Leave taken", reversal: "Reversal" };
const typeLabels = { ANNUAL: "Annual leave", PERSONAL: "Personal/carer's leave" };
const hours = (value) => (value === null || value === undefined ? "" : Number(value).toFixed(2));
const button = (action, label, attributes = "") => `<button type="button" data-action="${action}" ${attributes}>${e(label)}</button>`;
const badge = (text, kind = "") => `<span class="badge ${kind}">${e(text)}</span>`;
const field = (label, name, value, type = "text", extra = "") =>
  `<label>${e(label)} <input type="${type}" data-field="${name}" data-focus="${name}" value="${e(value)}" ${extra} /></label>`;
const options = (items, selected) => items.map(({ value, label }) => `<option value="${e(value)}" ${value === selected ? "selected" : ""}>${e(label)}</option>`).join("");
const typeOptions = (selected) => options(Object.entries(typeLabels).map(([value, label]) => ({ value, label })), selected);

export function renderLeave(state) {
  const body = { "my-leave": myLeaveView, approvals: approvalsView, "whos-away": awayView, administration: administrationView }[state.view](state);
  return `
    <header class="page-header">
      <div><p class="eyebrow">Leave</p><h1>${e(viewTitles[state.view])}</h1></div>
      <div class="toolbar">${viewer(state.me)} ${button("refresh", "Refresh")}</div>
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

function viewer(me) {
  if (!me) return "";
  const who = me.person ? e(me.person.displayName) : `${e(me.subject ?? "Anonymous")} <span class="hint">(not linked to a person)</span>`;
  return `<span class="viewer">Signed in as ${who} ${me.isHrAdministrator ? badge("HR administrator", "hr") : ""}</span>`;
}

// ---- Shared pieces -------------------------------------------------------------------------

function balancesTable(balances) {
  return `<table><thead><tr><th>Leave type</th><th>Balance (hours)</th><th>Projected today</th></tr></thead><tbody>${balances
    .map((b) => `<tr><td>${e(b.typeName)}</td><td class="number">${hours(b.balance)}</td><td class="number">${hours(b.projected)}</td></tr>`)
    .join("")}</tbody></table>`;
}

function ledgers(balances) {
  return balances
    .map((b) => `<details><summary>${e(b.typeName)} ledger (${b.ledger.length} ${b.ledger.length === 1 ? "entry" : "entries"})</summary>
      <table><thead><tr><th>Date</th><th>Entry</th><th>Hours</th><th>Reason</th></tr></thead><tbody>${b.ledger
        .map((l) => `<tr><td>${e(l.date)}</td><td>${e(kindLabels[l.kind] ?? l.kind)}</td><td class="number">${hours(l.amount)}</td><td>${e(l.reason)}</td></tr>`)
        .join("")}</tbody></table></details>`)
    .join("");
}

function requestsTable(requests, canCancel) {
  if (!requests.length) return `<p class="empty">No requests yet.</p>`;
  const rows = requests
    .map((r) => `<tr>
      <td class="code">${e(r.number)}</td><td>${e(typeLabels[r.type] ?? r.type)}</td>
      <td>${e(r.from)}${r.to !== r.from ? ` to ${e(r.to)}` : ""}${r.partDayHours ? ` (${hours(r.partDayHours)} h part day)` : ""}</td>
      <td class="number">${hours(r.deduction)}</td>
      <td>${badge(statusLabels[r.status] ?? r.status, r.status)}${r.declineReason ? ` <span class="hint">${e(r.declineReason)}</span>` : ""}</td>
      <td>${canCancel(r) ? button("cancel", "Cancel", `data-id="${e(r.id)}"`) : ""}</td>
    </tr>`)
    .join("");
  return `<table><thead><tr><th>Number</th><th>Type</th><th>Dates</th><th>Hours</th><th>Status</th><th></th></tr></thead><tbody>${rows}</tbody></table>`;
}

// ---- Views ---------------------------------------------------------------------------------

function myLeaveView(state) {
  if (!state.mine) return "";
  if (!state.mine.linked) return `<p class="empty">${e(state.mine.message)}</p>${state.mine.waiting ? "" : `<p class="hint">Open People once, so that HR sees you have signed in. When HR has confirmed who you are, your leave appears here.</p>`}`;
  const { leave, requestsBlocked } = state.mine;
  const open = (r) => r.status === "requested" || (r.status === "approved" && r.from > state.today);
  return `
    <p class="subtitle">Leave for ${e(leave.displayName)}</p>
    <div class="actions">${button("new-request", "New request", requestsBlocked ? 'disabled aria-describedby="requests-blocked"' : "")}${requestsBlocked ? ` <span class="hint" id="requests-blocked">${e(requestsBlocked)}</span>` : ""}</div>
    <h2>Balances</h2>${balancesTable(leave.balances)}${ledgers(leave.balances)}
    <h2>My requests</h2>${requestsTable(leave.requests, open)}`;
}

function approvalsView(state) {
  if (!state.approvals.length) return `<p class="empty">Nothing is waiting for your approval.</p>`;
  const rows = state.approvals
    .map(({ request: r, displayName, projectedBalance, goesToHr }) => `<tr>
      <td>${e(displayName)} ${goesToHr ? badge("No manager: HR approves", "bootstrap") : ""}</td>
      <td>${e(typeLabels[r.type] ?? r.type)}</td>
      <td>${e(r.from)}${r.to !== r.from ? ` to ${e(r.to)}` : ""}</td>
      <td class="number">${hours(r.deduction)}</td><td class="number">${hours(projectedBalance)}</td>
      <td>${button("approve", "Approve", `data-id="${e(r.id)}"`)} ${button("decline", "Decline", `data-id="${e(r.id)}"`)}</td>
    </tr>`)
    .join("");
  return `<table><thead><tr><th>Person</th><th>Type</th><th>Dates</th><th>Hours</th><th>Projected balance</th><th></th></tr></thead><tbody>${rows}</tbody></table>`;
}

function awayView(state) {
  const unitOptions = options(state.units.map((u) => ({ value: u.id, label: u.name })), state.unit);
  const rows = state.away
    .map(({ displayName, request: r }) => `<tr><td>${e(displayName)}</td><td>${e(r.from)}${r.to !== r.from ? ` to ${e(r.to)}` : ""}</td>
      <td>${e(typeLabels[r.type] ?? r.type)}</td><td>${badge(statusLabels[r.status] ?? r.status, r.status)}</td></tr>`)
    .join("");
  return `
    <div class="filters">
      <label>Unit <select data-field="unit" data-focus="unit">${unitOptions}</select></label>
      ${field("From", "from", state.from, "date")} ${field("To", "to", state.to, "date")}
    </div>
    <p class="hint">Approved and pending leave for people placed in the unit, including acting placements.</p>
    ${state.away.length ? `<table><thead><tr><th>Person</th><th>Dates</th><th>Type</th><th>Status</th></tr></thead><tbody>${rows}</tbody></table>` : `<p class="empty">Nobody is away in that range.</p>`}`;
}

function administrationView(state) {
  if (!state.me?.isHrAdministrator) return `<p class="empty">Only HR administrators can administer leave.</p>`;
  const types = state.types
    .map((t) => `<tr><td>${e(t.settings.name)} <span class="code">${e(t.code)}</span></td>
      <td class="number">${hours(t.settings.annualRateAtFullTime)}</td><td class="number">${hours(t.settings.negativeLimit)}</td>
      <td>${t.settings.requiresApproval ? "Yes" : "No"}</td><td>${t.settings.isActive ? badge("Active", "approved") : badge("Inactive", "declined")}</td>
      <td>${button("open-editor", "Edit", `data-kind="type" data-code="${e(t.code)}"`)}</td></tr>`)
    .join("");
  const person = state.person
    ? `<div class="actions">${button("open-editor", "Opening balance", 'data-kind="opening"')} ${button("open-editor", "Adjust balance", 'data-kind="adjust"')} ${button("open-editor", "Hours per day", 'data-kind="hours"')}</div>
       <h3>${e(state.person.displayName)}</h3>${balancesTable(state.person.balances)}${ledgers(state.person.balances)}
       <h3>Requests</h3>${requestsTable(state.person.requests, (r) => r.status === "requested" || r.status === "approved")}`
    : `<p class="empty">Choose a person to see and change their leave.</p>`;
  return `
    <h2>Leave types</h2>
    <table><thead><tr><th>Type</th><th>Hours a year at 1.0 FTE</th><th>Negative limit</th><th>Needs approval</th><th>State</th><th></th></tr></thead><tbody>${types}</tbody></table>
    <h2>People</h2>
    <label>Person <select data-field="personId" data-focus="personId"><option value="">Choose…</option>${options(state.people.map((p) => ({ value: p.id, label: p.displayName })), state.personId)}</select></label>
    ${person}`;
}

// ---- Forms ---------------------------------------------------------------------------------

function editor(state) {
  const { kind, draft } = state.editor;
  const forms = {
    request: () => `<h2>New request</h2>
      <label>Type <select data-field="type" data-focus="type">${typeOptions(draft.type)}</select></label>
      ${field("From", "from", draft.from, "date")} ${field("To", "to", draft.to, "date")}
      ${field("Part-day hours (optional, one day)", "partDayHours", draft.partDayHours, "number", 'step="0.25" min="0.25"')}
      <div id="preview">${renderPreview(state)}</div>`,
    decline: () => `<h2>Decline ${e(state.editor.number)}</h2>${field("Reason", "reason", draft.reason, "text", "required")}`,
    type: () => `<h2>Edit ${e(draft.name)}</h2>
      ${field("Name", "name", draft.name)} ${field("Hours a year at 1.0 FTE", "annualRateAtFullTime", draft.annualRateAtFullTime, "number", 'step="0.01" min="0"')}
      ${field("Negative limit (hours)", "negativeLimit", draft.negativeLimit, "number", 'step="0.01" min="0"')}
      <label>Needs approval <select data-field="requiresApproval">${options([{ value: "true", label: "Yes" }, { value: "false", label: "No" }], String(draft.requiresApproval))}</select></label>
      <label>State <select data-field="isActive">${options([{ value: "true", label: "Active" }, { value: "false", label: "Inactive" }], String(draft.isActive))}</select></label>`,
    opening: () => openingForm(draft, state.person?.countedFrom),
    adjust: () => adjustForm(draft),
    hours: () => `<h2>Hours per working day</h2>${field("From", "effective", draft.effective, "date")} ${field("Hours", "hours", draft.hours, "number", 'step="0.01" min="0.01"')}`,
  };
  return `<form id="editor-form" class="editor">${forms[kind]()}
    <div class="actions"><button type="submit">Save</button> ${button("close-editor", "Cancel")}</div></form>`;
}

/** What the request being typed would do to the balance, or why it would be refused. */
export function renderPreview({ preview, previewError }) {
  if (previewError) return `<p class="warning">${e(previewError)}</p>`;
  if (!preview) return "";
  return `<dl class="preview"><dt>Deduction</dt><dd>${hours(preview.deduction)} hours</dd>
        <dt>Projected balance</dt><dd>${hours(preview.projectedBalance)} hours</dd>
        <dt>Remaining</dt><dd>${hours(preview.remaining)} hours</dd></dl>`;
}

/** The hours a person had on the day Leave started counting for them; a later payroll figure is an adjustment. */
function openingForm(draft, countedFrom) {
  return `<h2>Opening balance</h2>
    <label>Type <select data-field="type">${typeOptions(draft.type)}</select></label>
    ${field(`Balance on ${countedFrom} (hours)`, "hours", draft.hours, "number", 'step="0.0001"')}
    <p class="hint">Leave counts from this day. For a figure on a later date, use Adjust balance.</p>`;
}

function adjustForm(draft) {
  return `<h2>Adjust balance</h2>
    <label>Type <select data-field="type">${typeOptions(draft.type)}</select></label>
    ${field("Date", "date", draft.date, "date")} ${field("Hours", "hours", draft.hours, "number", 'step="0.0001"')}
    ${field("Reason", "reason", draft.reason, "text", "required")}`;
}
