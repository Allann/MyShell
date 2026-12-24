// Pure HTML rendering of view-model state; every action is a data-action, every input a data-field.
// The API decides what each viewer may see; this shows whatever sections it returned.

export const escapeHtml = (value) =>
  String(value ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
const e = escapeHtml;

const viewTitles = { directory: "Directory", profile: "Profile", requests: "Requests" };
const statusLabels = { pending: "Pending", active: "Active", departed: "Departed" };
const typeLabels = { employee: "Employee", contractor: "Contractor" };
const requestStates = { pending: "Pending", approved: "Approved", declined: "Declined", withdrawn: "Withdrawn" };
const button = (action, label, attributes = "") => `<button type="button" data-action="${action}" ${attributes}>${e(label)}</button>`;
const badge = (text, kind = "") => `<span class="badge ${kind}">${e(text)}</span>`;
const row = (label, value) => (value === null || value === undefined || value === "" ? "" : `<dt>${e(label)}</dt><dd>${e(value)}</dd>`);

export function renderPeople(state) {
  const body = { directory: directoryView, profile: profileView, requests: requestsView }[state.view](state);
  return `
    <header class="page-header">
      <div><p class="eyebrow">People</p><h1>${e(viewTitles[state.view])}</h1></div>
      <div class="toolbar">${viewer(state.me)} ${button("refresh", "Refresh")}</div>
    </header>
    <nav>${Object.entries(viewTitles)
      .map(([id, label]) => `<a href="/views/${id}" data-view="${id}" ${id === state.view ? 'aria-current="page"' : ""}>${e(label)}</a>`)
      .join("")}</nav>
    ${state.busy ? '<p class="status" role="status">Loading…</p>' : ""}
    ${state.error ? `<p class="error" role="alert">${e(state.error)}</p>` : ""}
    ${state.notice ? `<p class="notice" role="status">${e(state.notice)}</p>` : ""}
    ${unlinked(state.me)}
    ${state.editor ? editor(state) : ""}
    <section>${body}</section>`;
}

function viewer(me) {
  if (!me) return "";
  const who = me.person ? e(me.person.displayName) : `${e(me.username ?? me.subject ?? "Anonymous")} <span class="hint">(not linked to a person)</span>`;
  const role = me.localOwner ? badge("Local owner with HR rights", "hr") : me.bootstrap ? badge("Bootstrap mode: installing administrator with HR rights", "bootstrap") : me.hrRights ? badge("HR", "hr") : "";
  return `<span class="viewer">Signed in as ${who} ${role}</span>`;
}

function unlinked(me) {
  if (!me || me.person || me.localOwner) return "";
  return `<p class="notice" role="note">Your login isn't linked to a person yet. HR sees that you have signed in and confirms who you are; until then, People and Leave can't show you your own records.</p>`;
}

// ---- Directory ---------------------------------------------------------------------------

function directoryView(state) {
  const { items, total, page, size } = state.results;
  const pages = Math.max(1, Math.ceil(total / size));
  const actions = [state.me?.hrRights ? button("new-person", "New person") : "", button("new-request", "New request")].join(" ");
  const rows = items
    .map((p) => `<tr>
      <td><a href="/views/profile" data-action="select-person" data-id="${e(p.id)}">${e(p.displayName)}</a></td>
      <td class="code">${e(p.employeeNumber)}</td>
      <td>${p.profile ? badge(statusLabels[p.profile.status] ?? p.profile.status, p.profile.status) : ""}</td>
      <td>${p.profile ? e(typeLabels[p.profile.employmentType] ?? p.profile.employmentType) : ""}</td>
    </tr>`)
    .join("");
  return `
    <div class="filters">
      <label>Search <input type="search" data-field="text" data-focus="text" value="${e(state.text)}" placeholder="Name or employee number" /></label>
      <label>Status <select data-field="status" data-focus="status">
        <option value="" ${state.status ? "" : "selected"}>Any</option>
        ${Object.entries(statusLabels).map(([value, label]) => `<option value="${value}" ${state.status === value ? "selected" : ""}>${label}</option>`).join("")}
      </select></label>
      <div class="actions">${actions}</div>
    </div>
    <p class="hint">Status and employment show only for you, your reports and, for HR, everyone.</p>
    ${items.length
      ? `<table><thead><tr><th>Name</th><th>Employee number</th><th>Status</th><th>Employment</th></tr></thead><tbody>${rows}</tbody></table>`
      : `<p class="empty">No people match.</p>`}
    <div class="pager">
      ${page > 1 ? button("page", "Previous", `data-page="${page - 1}"`) : ""}
      <span>Page ${page} of ${pages} (${total} ${total === 1 ? "person" : "people"})</span>
      ${page < pages ? button("page", "Next", `data-page="${page + 1}"`) : ""}
    </div>`;
}

// ---- Profile -----------------------------------------------------------------------------

function profileView(state) {
  const person = state.person;
  if (!person) return `<p class="empty">Choose a person in the ${'<a href="/views/directory" data-view="directory">directory</a>'}.</p>`;
  const notes = {
    basic: "You see only their name and employee number.",
    manager: "As their manager, you see their work profile and emergency contacts, not their personal details.",
    full: "",
  };
  const profile = person.profile;
  const canEdit = state.me?.hrRights && person.visibility === "full" && !profile?.deleted;
  return `
    <h2>${e(person.displayName)} <span class="code">${e(person.employeeNumber)}</span>
      ${profile ? badge(statusLabels[profile.status] ?? profile.status, profile.status) : ""}${profile?.deleted ? badge("Deleted", "deleted") : ""}</h2>
    ${notes[person.visibility] ? `<p class="hint">${e(notes[person.visibility])}</p>` : ""}
    ${canEdit ? `<div class="actions">${[
      ["edit", "Edit"], ["end", "Record end date"], ["rehire", "Re-hire"], ["number", "Change employee number"], ["login", "Link login"], ["delete", "Delete"],
    ].map(([kind, label]) => button("open-editor", label, `data-kind="${kind}"`)).join(" ")}</div>` : ""}
    ${profile ? `<h3>Work</h3><dl>
      ${row("Preferred name", profile.preferredName)}${row("Work email", profile.workEmail)}${row("Work phone", profile.workPhone)}
      ${row("Employment", typeLabels[profile.employmentType] ?? profile.employmentType)}${row("Started", profile.start)}${row("Last day", profile.end)}
    </dl>` : ""}
    ${person.details ? personalSection(person) : ""}
    ${person.emergencyContacts ? contactsSection(person.emergencyContacts) : ""}
    ${person.periods ? periodsSection(person.periods) : ""}`;
}

function personalSection(person) {
  const d = person.details;
  return `<h3>Personal</h3><dl>
    ${row("Legal given names", d.legalGivenNames)}${row("Family name", d.familyName)}${row("Date of birth", d.dateOfBirth)}
    ${row("Personal email", d.personalEmail)}${row("Personal phone", d.personalPhone)}
    ${d.homeAddress?.length ? `<dt>Home address</dt><dd>${d.homeAddress.map(e).join("<br />")}</dd>` : ""}
    ${row("Login", person.loginName ? `${person.loginName} (${person.login})` : person.login)}
  </dl>`;
}

function contactsSection(contacts) {
  if (!contacts.length) return `<h3>Emergency contacts</h3><p class="empty">None recorded.</p>`;
  return `<h3>Emergency contacts</h3><ul>${contacts
    .map((c) => `<li>${e(c.name)}${c.relationship ? ` (${e(c.relationship)})` : ""}: ${e(c.phone)}${c.email ? `, ${e(c.email)}` : ""}</li>`)
    .join("")}</ul>`;
}

function periodsSection(periods) {
  return `<h3>Employment periods</h3><table><thead><tr><th>Type</th><th>Start</th><th>Last day</th></tr></thead><tbody>${periods
    .map((p) => `<tr><td>${e(typeLabels[p.type] ?? p.type)}</td><td>${e(p.start)}</td><td>${e(p.end ?? "Open")}</td></tr>`)
    .join("")}</tbody></table>`;
}

// ---- Requests ----------------------------------------------------------------------------

function requestsView(state) {
  const hr = state.me?.hrRights;
  const intro = hr ? "Every request, most recent first. Approve or decline pending ones." : "Your requests, most recent first.";
  const items = state.requests
    .map((r) => {
      const d = r.submitted.details;
      const pending = r.state === "pending";
      const actions = [
        hr && pending ? button("review", "Review", `data-id="${e(r.id)}"`) : "",
        hr && pending ? button("decline", "Decline", `data-id="${e(r.id)}"`) : "",
        pending && r.requester === state.me?.subject ? button("withdraw", "Withdraw", `data-id="${e(r.id)}"`) : "",
      ].join(" ");
      return `<li class="request">
        <div><strong>${e(d.legalGivenNames)} ${e(d.familyName)}</strong> ${badge(requestStates[r.state] ?? r.state, r.state)}</div>
        <div class="hint">${e(typeLabels[r.submitted.type] ?? r.submitted.type)} from ${e(r.submitted.start)}, requested by ${e(state.requesters[r.requester] ?? r.requester)}</div>
        ${r.submitted.note ? `<p>${e(r.submitted.note)}</p>` : ""}
        ${r.reason ? `<p class="hint">Reason: ${e(r.reason)}</p>` : ""}
        ${r.person ? `<a href="/views/profile" data-action="select-person" data-id="${e(r.person)}">Open the person</a>` : ""}
        <div class="actions">${actions}</div>
      </li>`;
    })
    .join("");
  return `${hr ? loginsSection(state.logins) : ""}<p class="hint">${e(intro)}</p><div class="actions">${button("new-request", "New request")}</div>
    ${items ? `<ul class="requests">${items}</ul>` : '<p class="empty">No requests.</p>'}`;
}

/** Who has signed in without being linked to a person. A matching work email is only a suggestion: HR decides. */
function loginsSection(logins) {
  if (!logins.length) return "";
  const items = logins
    .map((l) => `<li class="request">
      <div><strong>${e(l.username ?? l.subject)}</strong> ${badge("Not linked", "pending")}</div>
      <div class="hint">${l.email ? `${e(l.email)}, ` : ""}first seen ${e(l.firstSeen.slice(0, 10))}</div>
      ${l.suggestion ? `<p>${e(l.suggestion.displayName)} <span class="code">${e(l.suggestion.employeeNumber)}</span> has the same work email.</p>` : ""}
      <div class="actions">${l.suggestion ? button("link-suggested", `Link to ${l.suggestion.displayName}`, `data-id="${e(l.subject)}"`) : ""}
        ${button("choose-person", l.suggestion ? "Choose another person" : "Choose a person", `data-id="${e(l.subject)}"`)}</div>
    </li>`)
    .join("");
  return `<h2>Logins to link</h2><p class="hint">These people have signed in. Check who they are before linking: from then on, the login acts as that person.</p><ul class="requests">${items}</ul><h2>New-person requests</h2>`;
}

// ---- Editors -----------------------------------------------------------------------------

const editorTitles = {
  "create-person": "New person", edit: "Edit person", end: "Record end date", rehire: "Re-hire", number: "Change employee number",
  login: "Link login", delete: "Delete person", "new-request": "New request", approve: "Review request", decline: "Decline request", "choose-person": "Link login to a person",
};

function input(draft, field, label, type = "text") {
  return `<label>${e(label)} <input type="${type}" data-field="${field}" data-focus="${field}" value="${e(draft[field])}" /></label>`;
}

function textarea(draft, field, label, hint = "") {
  return `<label>${e(label)}${hint ? ` <span class="hint">${e(hint)}</span>` : ""} <textarea data-field="${field}" data-focus="${field}" rows="3">${e(draft[field])}</textarea></label>`;
}

function typeSelect(draft) {
  return `<label>Employment <select data-field="employmentType" data-focus="employmentType">${Object.entries(typeLabels)
    .map(([value, label]) => `<option value="${value}" ${draft.employmentType === value ? "selected" : ""}>${label}</option>`)
    .join("")}</select></label>`;
}

function personFields(draft) {
  return [
    input(draft, "legalGivenNames", "Legal given names (required)"), input(draft, "familyName", "Family name (required)"), input(draft, "preferredName", "Preferred name"),
    input(draft, "workEmail", "Work email", "email"), input(draft, "workPhone", "Work phone"),
    input(draft, "personalEmail", "Personal email", "email"), input(draft, "personalPhone", "Personal phone"), input(draft, "dateOfBirth", "Date of birth", "date"),
    textarea(draft, "homeAddress", "Home address", "one line per address line"),
    textarea(draft, "contacts", "Emergency contacts", "one per line: name | relationship | phone | email"),
  ].join("");
}

function editor(state) {
  const { kind, draft, error, saving } = state.editor;
  const fields = {
    "create-person": () => personFields(draft) + typeSelect(draft) + input(draft, "start", "Start date", "date"),
    edit: () => personFields(draft),
    end: () => `<p class="hint">The person is departed from the day after their last day. Clear the date to undo a departure.</p>${typeSelect(draft)}${input(draft, "start", "Start date", "date")}${input(draft, "end", "Last day", "date")}`,
    rehire: () => `<p class="hint">Adds a new period to the same person, keeping their employee number.</p>${typeSelect(draft)}${input(draft, "start", "Start date", "date")}`,
    number: () => input(draft, "employeeNumber", "Employee number"),
    login: () => `${input(draft, "loginSubject", "Login subject")}<p class="hint">Leave blank to remove the link. One login links to at most one person.</p>`,
    "choose-person": () => choosePersonFields(state.editor),
    delete: () => `<p>Delete this person, entered in error? They will disappear from searches; references keep showing their name. Nothing is erased.</p>`,
    "new-request": () => personFields(draft) + typeSelect(draft) + input(draft, "start", "Proposed start date", "date") + textarea(draft, "note", "Note"),
    approve: () => approveFields(state.editor),
    decline: () => textarea(draft, "reason", "Reason (required)"),
  }[kind];
  return `<form id="editor-form" class="editor">
    <h2>${e(editorTitles[kind])}</h2>
    ${error ? `<p class="error" role="alert">${e(error)}</p>` : ""}
    ${fields()}
    <div class="actions">
      <button type="submit" ${saving ? "disabled" : ""}>${kind === "delete" ? "Delete" : kind === "approve" ? "Approve" : "Save"}</button>
      ${button("cancel", "Cancel")}
    </div>
  </form>`;
}

function choosePersonFields({ name, draft, matches }) {
  const options = matches.map((p) => `<option value="${e(p.id)}"${draft.person === p.id ? " selected" : ""}>${e(p.displayName)} (${e(p.employeeNumber)})</option>`).join("");
  return `<p>Who signs in as <strong>${e(name)}</strong>?</p>${input(draft, "personText", "Search name or employee number", "search")}
    <label>Person <select data-field="person" data-focus="person"><option value="">Choose…</option>${options}</select></label>`;
}

function approveFields({ draft, duplicates }) {
  const choices = [
    `<option value="new" ${draft.as === "new" ? "selected" : ""}>Create a new person</option>`,
    ...duplicates.map((p) => `<option value="rehire:${e(p.id)}" ${draft.as === `rehire:${p.id}` ? "selected" : ""}>Re-hire ${e(p.displayName)} (${e(p.employeeNumber)})</option>`),
  ].join("");
  const warning = duplicates.length
    ? `<div class="warning"><strong>Likely the same person:</strong><ul>${duplicates
        .map((p) => `<li>${e(p.displayName)} <span class="code">${e(p.employeeNumber)}</span> ${p.profile ? badge(statusLabels[p.profile.status] ?? p.profile.status, p.profile.status) : ""}</li>`)
        .join("")}</ul><p class="hint">Only a person whose latest employment has ended can be re-hired.</p></div>`
    : `<p class="hint">No likely duplicates found.</p>`;
  return `${warning}<label>Approve as <select data-field="as" data-focus="as">${choices}</select></label>
    <p class="hint">Correct the request's values if needed; the request keeps what was submitted.</p>
    ${personFields(draft)}${typeSelect(draft)}${input(draft, "start", "Start date", "date")}`;
}
