import test from "node:test";
import assert from "node:assert/strict";
import { renderKeepingFocus } from "../../../src/People/People/wwwroot/people-focus.js";

/** A page whose fields are recreated by every render, as innerHTML does. */
function page(fields, active) {
  const field = (focus) => ({
    dataset: { focus }, selectionStart: 0, selectionEnd: 0,
    focus() { app.ownerDocument.activeElement = this; },
    setSelectionRange(start, end) { [this.selectionStart, this.selectionEnd] = [start, end]; },
  });
  const app = {
    ownerDocument: { activeElement: active },
    fields: [],
    set innerHTML(html) { this.html = html; this.fields = fields.map(field); this.ownerDocument.activeElement = null; },
    querySelectorAll() { return this.fields; },
  };
  return app;
}

test("the cursor stays where the viewer was typing when the page is redrawn", () => {
  const app = page(["status", "text"], { dataset: { focus: "text" }, selectionStart: 2, selectionEnd: 2 });

  renderKeepingFocus(app, "<p>new</p>");

  const active = app.ownerDocument.activeElement;
  assert.equal(app.html, "<p>new</p>");
  assert.deepEqual([active.dataset.focus, active.selectionStart, active.selectionEnd], ["text", 2, 2]);
});

test("a field without a cursor, such as a list, only gets the focus back", () => {
  const app = page(["status"], { dataset: { focus: "status" } });

  renderKeepingFocus(app, "");

  assert.equal(app.ownerDocument.activeElement.dataset.focus, "status");
});

test("nothing is focused when nothing was, or when the field is gone", () => {
  for (const active of [null, { dataset: {} }, { dataset: { focus: "gone" } }]) {
    const app = page(["text"], active);
    renderKeepingFocus(app, "");
    assert.equal(app.ownerDocument.activeElement, null);
  }
});
