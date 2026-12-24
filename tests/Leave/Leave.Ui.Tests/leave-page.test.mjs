import test from "node:test";
import assert from "node:assert/strict";
import { drawLeave } from "../../../src/Leave/Leave/wwwroot/leave-page.js";

const state = {
  view: "my-leave", today: "2026-12-19", busy: false, error: null, notice: null, me: null, myLeave: null,
  editor: { kind: "request", draft: { type: "ANNUAL", from: "2027-01-04", to: "2027-01-08", partDayHours: "" } },
  preview: { deduction: 38, projectedBalance: 82, remaining: 44 }, previewError: null,
};

/** The page as drawn, with or without the request form's preview in it. */
function page(preview) {
  return { ownerDocument: { activeElement: null }, innerHTML: "as drawn", querySelectorAll: () => [], querySelector: (selector) => (selector === "#preview" ? preview : null) };
}

test("a new preview is drawn without replacing the form being typed in", () => {
  const preview = { innerHTML: "" };
  const app = page(preview);

  drawLeave(app, state, { preview: state.preview, previewError: null });

  assert.match(preview.innerHTML, /38\.00/);
  assert.equal(app.innerHTML, "as drawn");
});

test("a preview that arrives after the form has closed is ignored", () => {
  const app = page(null);

  drawLeave(app, { ...state, editor: null }, { preview: state.preview, previewError: null });

  assert.equal(app.innerHTML, "as drawn");
});

test("the first drawing, and any other change, draws the whole page", () => {
  for (const changes of [undefined, { busy: false }, { editor: state.editor, preview: null }]) {
    const app = page({ innerHTML: "" });
    drawLeave(app, state, changes);
    assert.match(app.innerHTML, /id="preview"[\s\S]*38\.00/);
  }
});
