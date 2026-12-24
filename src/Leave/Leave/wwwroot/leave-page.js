// Puts the rendered page on screen without disturbing a form that is being typed in.
import { renderLeave, renderPreview } from "./leave-renderer.js";

const previewFields = ["preview", "previewError"];

/** Draws the page, or only the request form's preview when nothing else changed. */
export function drawLeave(app, state, changes) {
  if (changes && Object.keys(changes).every((name) => previewFields.includes(name))) {
    const preview = app.querySelector("#preview");
    if (preview) preview.innerHTML = renderPreview(state);
    return;
  }
  const focus = app.ownerDocument.activeElement?.dataset.focus;
  app.innerHTML = renderLeave(state);
  if (focus) [...app.querySelectorAll("[data-focus]")].find((element) => element.dataset.focus === focus)?.focus({ preventScroll: true });
}
