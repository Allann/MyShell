// DOM bindings only: the view model owns view state and backend services own domain behaviour.
import { CalendarViewModel } from "./calendar-view-model.js";
import { httpCalendarService } from "./calendar-service.js";
import { renderCalendar } from "./calendar-renderer.js";
import { PresentationCommandReceiver } from "./sdk/index.js";

const app = document.querySelector("#app");
const sections = [
  "calendars",
  "jurisdictions",
  "holiday-definitions",
  "calendar-holidays",
];
const requestedSection = location.pathname.split("/")[2];
const service = httpCalendarService();
const vm = new CalendarViewModel(service, {
  section: sections.includes(requestedSection) ? requestedSection : "calendars",
});
vm.subscribe((state) => {
  const active = document.activeElement;
  const focus = active?.dataset.focus;
  const selection =
    active instanceof HTMLTextAreaElement ||
    (active instanceof HTMLInputElement &&
      ["text", "search"].includes(active.type))
      ? [active.selectionStart, active.selectionEnd]
      : null;
  app.innerHTML = renderCalendar(state);
  if (focus) {
    const replacement = [...app.querySelectorAll("[data-focus]")].find(
      (element) => element.dataset.focus === focus,
    );
    replacement?.focus({ preventScroll: true });
    if (selection && replacement?.setSelectionRange)
      replacement.setSelectionRange(...selection);
  }
});
app.addEventListener("submit", (event) => {
  event.preventDefault();
  if (event.target.id === "editor-form") void vm.saveEditor();
});
app.addEventListener("keydown", (event) => {
  if (
    event.key === "Enter" &&
    event.target.closest("#editor-form") &&
    event.target.matches("input")
  ) {
    event.preventDefault();
    void vm.saveEditor();
  }
});
app.addEventListener("click", (event) => {
  const target = event.target.closest("[data-action], [data-section]");
  if (!target) return;
  if (target.dataset.section) {
    event.preventDefault();
    history.pushState(null, "", target.href);
    void vm.navigate(target.dataset.section);
    return;
  }
  const record = vm.state.items.find((item) => item.id === target.dataset.id);
  const actions = {
    refresh: () => vm.refresh(),
    new: () => vm.newRecord(),
    edit: () => vm.editRecord(record),
    cancel: () => vm.closeEditor(),
    save: () => vm.saveEditor(),
    previous: () => vm.turnPage(-1),
    next: () => vm.turnPage(1),
    "ask-delete": () => vm.askDelete(record),
    delete: () => vm.confirmDelete(),
    "cancel-delete": () => vm.cancelDelete(),
    "add-observation": () => vm.addObservationRule(),
    "remove-observation": () =>
      vm.removeObservationRule(Number(target.dataset.index)),
    view: () => vm.selectCalendar(record.id),
    "open-preview": () => vm.openPreview(record),
    "close-preview": () => vm.closePreview(),
    preview: () => vm.calculatePreview(),
    "open-generation": () => vm.openGeneration(),
    "close-generation": () => vm.closeGeneration(),
    generate: () => vm.calculateGeneration(),
    "period-month": () => vm.changeView("month"),
    "period-year": () => vm.changeView("year"),
    "period-range": () => vm.changeView("range"),
  };
  void actions[target.dataset.action]?.();
});
function updateField(target) {
  const key = target.dataset.field;
  if (!key) return;
  const value =
    target.type === "checkbox"
      ? target.checked
      : target.type === "number"
        ? Number(target.value)
        : target.value;
  void vm.updateField(key, value);
}
app.addEventListener("input", (event) => {
  if (event.target.matches('input:not([type="checkbox"]), textarea'))
    updateField(event.target);
});
app.addEventListener("change", (event) => {
  if (event.target.matches('select, input[type="checkbox"]'))
    updateField(event.target);
});
window.addEventListener("popstate", () => {
  const section = location.pathname.split("/")[2];
  if (sections.includes(section)) void vm.navigate(section);
});
async function connectShell() {
  try {
    const { shellOrigin } = await service.bootstrap();
    const receiver = new PresentationCommandReceiver({
      parent: window.parent,
      shellOrigin: shellOrigin ?? null,
      commands: Object.fromEntries(
        [
          "refresh-calendars",
          "new-calendar",
          "refresh-jurisdictions",
          "new-jurisdiction",
          "refresh-definitions",
          "new-definition",
          "generate-holidays",
          "refresh-holidays",
          "new-holiday",
          "load-australian-holidays",
        ].map((command) => [command, () => vm.execute(command)]),
      ),
    });
    window.addEventListener("message", (event) => receiver.receive(event));
  } catch {
    /* The standalone UI remains available when shell configuration is unavailable. */
  } finally {
    document.documentElement.dataset.widgetReady = "true";
  }
}
void vm.initialize();
void connectShell();
