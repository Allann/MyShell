// Pure workspace projection: turns a runtime snapshot into what the shell shows and
// decides what is enabled. Enablement is decided only here; it is the seam for
// when-clauses and activation later.
import type { Snapshot, Widget, WidgetView } from './contracts';

export type Selection = { widget: string; view: string };
export type NavigationEntry = { key: string; widget: Widget; view: WidgetView; selection: Selection; enabled: boolean; stateLabel: string | null };
export type ContributionKind = 'view' | 'command';
export type EnablementContext = { widgetState: Widget['state']; frameLoaded: boolean; busy: boolean };
export type OpenView = { widget: Widget; view: WidgetView; frame: { source: string; key: string } | null };

const hiddenStates: readonly Widget['state'][] = ['removing', 'removed', 'failed'];

export function visibleWidgets(snapshot: Snapshot): Widget[] {
  return snapshot.widgets.filter(widget => !hiddenStates.includes(widget.state));
}

/** A widget whose manifest is not known yet is listed once, under its own title. */
function navigableViews(widget: Widget): WidgetView[] {
  return widget.manifest?.views ?? [{ id: 'pending', title: widget.title, path: '/', commands: [] }];
}

export function navigation(widgets: readonly Widget[]): NavigationEntry[] {
  return widgets.flatMap(widget => navigableViews(widget).map(view => ({
    key: `${widget.id}/${view.id}`,
    widget,
    view,
    selection: { widget: widget.id, view: view.id },
    enabled: enablement('view', { widgetState: widget.state, frameLoaded: false, busy: false }),
    stateLabel: widget.state === 'ready' ? null : widget.state,
  })));
}

export function enablement(kind: ContributionKind, context: EnablementContext): boolean {
  if (context.widgetState !== 'ready') return false;
  return kind === 'view' || (context.frameLoaded && !context.busy);
}

/** The commands of a view the shell shows and may dispatch. Developer-only commands need developer tools open. */
export function visibleCommands(view: WidgetView, developerTools: boolean): WidgetView['commands'] {
  return view.commands.filter(command => developerTools || !command.developerOnly);
}

export function openView(widgets: readonly Widget[], selection: Selection | null): OpenView | null {
  const widget = widgets.find(candidate => candidate.id === selection?.widget);
  const view = widget?.manifest?.views.find(candidate => candidate.id === selection?.view);
  if (!widget || !view) return null;
  const source = widget.state === 'ready' && widget.origin ? new URL(view.path, widget.origin).href : null;
  return { widget, view, frame: source ? { source, key: `${widget.id}/${view.id}/${source}` } : null };
}
