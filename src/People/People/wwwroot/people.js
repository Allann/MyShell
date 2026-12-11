// DOM bindings only: the view model owns view state and the API owns People's rules.
import { PeopleViewModel } from "./people-view-model.js";
import { httpPeopleService } from "./people-service.js";
import { renderPeople } from "./people-renderer.js";
import { PresentationCommandReceiver } from "./sdk/index.js";

const app = document.querySelector("#app");
const views = ["directory", "profile", "requests"];
const requestedView = () => location.pathname.split("/")[2];
const service = httpPeopleService();
const vm = new PeopleViewModel(service, { view: views.includes(requestedView()) ? requestedView() : "directory" });

vm.subscribe((state) => {
  const focus = document.activeElement?.dataset.focus;
  app.innerHTML = renderPeople(state);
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
    void vm.navigate(target.dataset.view);
    return;
  }
  const { id, kind, page } = target.dataset;
  const actions = {
    refresh: () => vm.refresh(),
    "select-person": () => (go("profile"), vm.selectPerson(id)),
    page: () => vm.goToPage(Number(page)),
    "new-person": () => vm.newPerson(),
    "new-request": () => vm.newRequest(),
    "open-editor": () => vm.openEditor(kind),
    review: () => vm.review(id),
    decline: () => vm.openDecline(id),
    withdraw: () => vm.withdraw(id),
    cancel: () => vm.closeEditor(),
  };
  void actions[target.dataset.action]?.();
});

const updateField = (target) => target.dataset.field && void vm.updateField(target.dataset.field, target.value);
app.addEventListener("input", (event) => {
  if (event.target.matches("input, textarea")) updateField(event.target);
});
app.addEventListener("change", (event) => {
  if (event.target.matches("select")) updateField(event.target);
});
window.addEventListener("popstate", () => {
  if (views.includes(requestedView())) void vm.navigate(requestedView());
});

async function connectShell() {
  try {
    const { shellOrigin } = await service.bootstrap();
    const receiver = new PresentationCommandReceiver({
      parent: window.parent,
      shellOrigin: shellOrigin ?? null,
      commands: Object.fromEntries(
        ["refresh-directory", "new-person", "load-sample-people", "refresh-profile", "refresh-requests", "new-request"].map((command) => [
          command,
          () => vm.execute(command),
        ]),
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
