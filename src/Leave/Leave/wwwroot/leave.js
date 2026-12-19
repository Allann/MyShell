// DOM bindings only: the view model owns view state and the API owns Leave's rules.
import { LeaveViewModel, views } from "./leave-view-model.js";
import { httpLeaveService } from "./leave-service.js";
import { renderLeave } from "./leave-renderer.js";
import { PresentationCommandReceiver } from "./sdk/index.js";

const app = document.querySelector("#app");
const requestedView = () => location.pathname.split("/")[2];
const service = httpLeaveService();
const vm = new LeaveViewModel(service, { view: views.includes(requestedView()) ? requestedView() : "my-leave" });

vm.subscribe((state) => {
  const focus = document.activeElement?.dataset.focus;
  app.innerHTML = renderLeave(state);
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
  const { id, kind, code } = target.dataset;
  const actions = {
    refresh: () => vm.refresh(),
    "new-request": () => vm.newRequest(),
    approve: () => vm.approve(id),
    decline: () => vm.openDecline(id),
    cancel: () => vm.cancel(id),
    "open-editor": () => vm.openEditor(kind, code),
    "close-editor": () => vm.closeEditor(),
  };
  void actions[target.dataset.action]?.();
});

const updateField = (target) => target.dataset.field && void vm.updateField(target.dataset.field, target.value);
app.addEventListener("input", (event) => {
  if (event.target.matches("input:not([type=date]), textarea")) updateField(event.target);
});
app.addEventListener("change", (event) => {
  if (event.target.matches("select, input[type=date]")) updateField(event.target);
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
        ["refresh-my-leave", "new-leave-request", "load-sample-leave", "refresh-approvals", "refresh-whos-away", "refresh-administration"].map((command) => [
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
