/** Replaces the page and puts the focus, and the cursor inside a text box, back where the viewer had it. */
export function renderKeepingFocus(app, html) {
  const active = app.ownerDocument.activeElement;
  const field = active?.dataset?.focus;
  const cursor = active?.selectionStart ?? null;
  const cursorEnd = active?.selectionEnd ?? null;
  app.innerHTML = html;
  const replacement = field && [...app.querySelectorAll("[data-focus]")].find((element) => element.dataset.focus === field);
  if (!replacement) return;
  replacement.focus({ preventScroll: true });
  if (cursor !== null) replacement.setSelectionRange(cursor, cursorEnd);
}
