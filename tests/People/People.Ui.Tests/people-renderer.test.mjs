import test from "node:test";
import assert from "node:assert/strict";
import { renderPeople } from "../../../src/People/People/wwwroot/people-renderer.js";

const hr = { subject: "grace", hrRights: true, isHr: true, bootstrap: false, person: { id: "g", displayName: "Grace Okafor" } };
const base = {
  view: "directory", busy: false, error: null, notice: null, editor: null, me: hr,
  text: "", status: null, results: { items: [], total: 0, page: 1, size: 25 }, person: null, requests: [], requesters: {}, logins: [],
};
const full = {
  id: "ann", visibility: "full", displayName: "<Ann> Lee", employeeNumber: "E000001", revision: 3, login: "ann",
  profile: { displayName: "Ann Lee", workEmail: "ann@work.example", employmentType: "employee", status: "active", start: "2024-02-01", end: null, deleted: false },
  details: { legalGivenNames: "Ann", familyName: "Lee", dateOfBirth: "1990-01-02", personalPhone: "0400", homeAddress: ["1 Home St"], emergencyContacts: [] },
  emergencyContacts: [{ name: "Sam Lee", relationship: "Partner", phone: "0411" }],
  periods: [{ type: "employee", start: "2024-02-01", end: null }],
};

test("the directory lists people with links, status where visible, a pager and escapes text", () => {
  const html = renderPeople({
    ...base,
    results: { items: [full, { id: "bo", visibility: "basic", displayName: "Bo Ng", employeeNumber: "E000002" }], total: 60, page: 2, size: 25 },
  });

  assert.match(html, /&lt;Ann&gt; Lee/);
  assert.doesNotMatch(html, /<Ann>/);
  assert.match(html, /data-action="select-person" data-id="ann"/);
  assert.match(html, /Active/);
  assert.match(html, /Page 2 of 3/);
  assert.match(html, /data-action="page" data-page="1"/);
  assert.match(html, /data-action="page" data-page="3"/);
  assert.match(html, /data-field="text"/);
  assert.match(html, /data-field="status"/);
  assert.match(html, /data-action="new-person"/);
});

test("people without HR rights get no New person button, and the viewer is named", () => {
  const html = renderPeople({ ...base, me: { subject: "mei", hrRights: false, person: { displayName: "Mei Chen" } } });

  assert.doesNotMatch(html, /data-action="new-person"/);
  assert.match(html, /Mei Chen/);
  assert.match(html, /data-action="new-request"/);
});

test("the local owner is told why they have HR rights, and may add people", () => {
  const html = renderPeople({ ...base, me: { subject: "administrator", hrRights: true, localOwner: true, bootstrap: false, person: null } });
  assert.match(html, /Local owner with HR rights/);
  assert.match(html, /data-action="new-person"/);
});

test("bootstrap mode and unlinked logins are explained", () => {
  assert.match(renderPeople({ ...base, me: { subject: "installer", hrRights: true, bootstrap: true, person: null } }), /Bootstrap mode/);
  assert.match(renderPeople({ ...base, me: { subject: "x", hrRights: false, person: null } }), /not linked to a person/);
});

test("a full profile shows protected fields and HR actions; a basic one only name and number", () => {
  const html = renderPeople({ ...base, view: "profile", person: full });
  for (const text of ["1990-01-02", "1 Home St", "Sam Lee", "ann@work.example", "Employee", "2024-02-01"]) assert.match(html, new RegExp(text));
  for (const action of ["edit", "end", "rehire", "number", "login", "delete"]) assert.match(html, new RegExp(`data-action="open-editor" data-kind="${action}"`));

  const basic = renderPeople({ ...base, view: "profile", me: { ...hr, hrRights: false }, person: { id: "bo", visibility: "basic", displayName: "Bo Ng", employeeNumber: "E000002" } });
  assert.match(basic, /Bo Ng/);
  assert.match(basic, /E000002/);
  assert.match(basic, /only their name and employee number/);
  assert.doesNotMatch(basic, /data-action="open-editor"/);
});

test("a manager's view shows the profile and emergency contacts but says protected fields are hidden", () => {
  const html = renderPeople({
    ...base, view: "profile", me: { ...hr, hrRights: false },
    person: { ...full, visibility: "manager", details: null, periods: null, login: null, revision: null },
  });

  assert.match(html, /Sam Lee/);
  assert.match(html, /ann@work.example/);
  assert.doesNotMatch(html, /1990-01-02/);
  assert.match(html, /As their manager/);
});

test("the requests view offers HR review and decline, and the requester withdraw, for pending requests", () => {
  const request = {
    id: "r1", state: "pending", requester: "mei", submittedAt: "2026-12-11T00:00:00Z",
    submitted: { details: { legalGivenNames: "Nina", familyName: "Novak" }, type: "employee", start: "2027-01-10", note: "<b>note</b>" },
  };
  const forHr = renderPeople({ ...base, view: "requests", requests: [request, { ...request, id: "r2", state: "declined", reason: "Not funded" }] });
  assert.match(forHr, /data-action="review" data-id="r1"/);
  assert.match(forHr, /data-action="decline" data-id="r1"/);
  assert.doesNotMatch(forHr, /data-id="r2" data-action|data-action="review" data-id="r2"/);
  assert.match(forHr, /Not funded/);
  assert.match(forHr, /&lt;b&gt;note/);

  const forMei = renderPeople({ ...base, view: "requests", me: { subject: "mei", hrRights: false, person: null }, requests: [request] });
  assert.match(forMei, /data-action="withdraw" data-id="r1"/);
  assert.doesNotMatch(forMei, /data-action="review"/);
});

test("the approval editor lists likely duplicates as re-hire choices and shows editor errors", () => {
  const html = renderPeople({
    ...base, view: "requests",
    editor: {
      kind: "approve", id: "r1", error: "Duplicate work email.", saving: false,
      draft: { as: "new", legalGivenNames: "Nina", familyName: "Novak", employmentType: "employee", start: "2027-01-10" },
      duplicates: [{ ...full, profile: { ...full.profile, status: "departed" } }],
    },
  });

  assert.match(html, /Likely the same person/);
  assert.match(html, /value="rehire:ann"/);
  assert.match(html, /value="new"/);
  assert.match(html, /role="alert"[^>]*>Duplicate work email\./);
  assert.match(html, /id="editor-form"/);
});

const waiting = { subject: "account-1", username: "<ann>", email: "ann@work.example", firstSeen: "2026-12-10T08:00:00Z", suggestion: { id: "ann", displayName: "Ann Lee", employeeNumber: "E000001", revision: 3 } };

test("HR sees logins waiting to be linked, with a suggestion to confirm or another person to choose", () => {
  const html = renderPeople({ ...base, view: "requests", logins: [waiting, { ...waiting, subject: "account-2", suggestion: null }] });

  assert.match(html, /&lt;ann&gt;/);
  assert.match(html, /ann@work\.example/);
  assert.match(html, /data-action="link-suggested" data-id="account-1"[^>]*>Link to Ann Lee/);
  assert.doesNotMatch(html, /data-action="link-suggested" data-id="account-2"/);
  assert.match(html, /data-action="choose-person" data-id="account-2"/);
});

test("without HR rights there is no list of logins", () => {
  assert.doesNotMatch(renderPeople({ ...base, view: "requests", me: { subject: "x", hrRights: false, person: null } }), /Logins/);
});

test("someone unlinked is told what happens next, by their account's name; the linked and the local owner are not", () => {
  const unlinked = renderPeople({ ...base, me: { subject: "account-1", username: "ann.lee", hrRights: false, person: null } });

  assert.match(unlinked, /Your login isn&#39;t linked to a person|Your login isn't linked to a person/);
  assert.match(unlinked, /Signed in as ann\.lee/);
  assert.doesNotMatch(renderPeople(base), /isn't linked/);
  assert.doesNotMatch(renderPeople({ ...base, me: { subject: "administrator", hrRights: true, localOwner: true, person: null } }), /isn't linked/);
});

test("choosing a person lists the matches HR can link", () => {
  const html = renderPeople({ ...base, view: "requests", editor: { kind: "choose-person", id: "account-1", name: "ann.lee", matches: [full], draft: { personText: "ann", person: "ann" }, error: null, saving: false } });

  assert.match(html, /data-field="personText"/);
  assert.match(html, /<option value="ann" selected>/);
});

test("requests and profiles show names, not account ids", () => {
  const request = { id: "r1", state: "pending", requester: "account-1", submitted: { details: { legalGivenNames: "Omar", familyName: "Odu" }, type: "employee", start: "2027-01-10" } };

  assert.match(renderPeople({ ...base, view: "requests", requests: [request], requesters: { "account-1": "ann.lee" } }), /requested by ann\.lee/);
  assert.match(renderPeople({ ...base, view: "profile", person: { ...full, login: "account-1", loginName: "ann.lee" } }), /ann\.lee \(account-1\)/);
});
