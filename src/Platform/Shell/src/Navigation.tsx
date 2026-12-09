import { Inspector } from './Inspector';
import type { NavigationEntry, Selection } from './workspace';

export function Navigation({ entries, inspecting, onSelect }: { entries: NavigationEntry[]; inspecting: boolean; onSelect: (selection: Selection) => void }) {
  return <nav aria-label="Widgets">{entries.map(entry =>
    <div className="contribution" key={entry.key}>
      <button disabled={!entry.enabled} onClick={() => onSelect(entry.selection)}>{entry.view.title}</button>
      {inspecting && <Inspector widget={entry.widget} contribution={entry.view} kind="sidebar" />}
      {entry.stateLabel && <small>{entry.stateLabel}</small>}
    </div>)}</nav>;
}
