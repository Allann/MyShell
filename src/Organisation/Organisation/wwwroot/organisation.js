// DOM bindings only: the view model owns view state and the API owns the organisation's rules.
import { OrganisationViewModel } from "./organisation-view-model.js";
import { httpOrganisationService } from "./organisation-service.js";
import { renderOrganisation } from "./organisation-renderer.js";
import { PresentationCommandReceiver } from "./sdk/index.js";

const app = document.querySelector("#app");
const views = ["structure", "unit", "locations", "reporting-line"];
const requestedView = () => location.pathname.split("/")[2];
const service = httpOrganisationService();
const vm = new OrganisationViewModel(service, { view: views.includes(requestedView()) ? requestedView() : "structure" });

vm.subscribe((state) => {
  const focus = document.activeElement?.dataset.focus;
  app.innerHTML = renderOrganisation(state);
  if (focus) [...app.querySelectorAll("[data-focus]")].find((element) => element.dataset.focus === focus)?.focus({ preventScroll: true });
});

function go(view) {
  if (location.pathname !== `/views/${view}`) history.pushState(null, "", `/views/${view}`);
}

app.addEventListener("submit", (event) => {
  event.preventDefault();
  if (event.target.id === "editor-form") void vm.saveEditor();
});

app.addEventListener("click", (event) => {
  const target = event.target.closest("[data-action], [data-view]");
  if (!target) return;
  event.preventDefault();
  if (target.dataset.view) {
    go(target.dataset.view);
    vm.navigate(target.dataset.view);
    return;
  }
  const { resource, id } = target.dataset;
  const actions = {
    refresh: () => vm.refresh(),
    new: () => vm.newRecord(resource),
    edit: () => vm.editRecord(resource, id),
    correct: () => vm.editRecord(resource, id, { mode: "correct" }),
    close: () => vm.closeRecord(resource, id),
    unlink: () => vm.closeRecord("unit-locations", null, { unit: target.dataset.unit, location: target.dataset.location }),
    "new-placement": () => vm.newRecord("placements", { position: id }),
    cancel: () => vm.closeEditor(),
    "select-unit": () => (go("unit"), vm.selectUnit(id)),
    "select-person": () => (go("reporting-line"), vm.selectPerson(id)),
  };
  void actions[target.dataset.action]?.();
});

function updateField(target) {
  const key = target.dataset.field;
  if (!key) return;
  const value = target.type === "checkbox" ? target.checked : target.type === "number" ? Number(target.value) : target.value;
  void vm.updateField(key, value);
}
app.addEventListener("input", (event) => {
  if (event.target.matches('input[type="text"], input[type="number"]')) updateField(event.target);
});
app.addEventListener("change", (event) => {
  if (event.target.matches('select, input[type="checkbox"], input[type="date"]')) updateField(event.target);
});
window.addEventListener("popstate", () => {
  if (views.includes(requestedView())) vm.navigate(requestedView());
});

async function connectShell() {
  try {
    const { shellOrigin } = await service.bootstrap();
    const receiver = new PresentationCommandReceiver({
      parent: window.parent,
      shellOrigin: shellOrigin ?? null,
      commands: Object.fromEntries(
        [
          "refresh-structure",
          "new-unit",
          "load-sample-organisation",
          "refresh-unit",
          "new-position",
          "new-placement",
          "refresh-locations",
          "new-location",
          "refresh-reporting-line",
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
