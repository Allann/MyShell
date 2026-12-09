// The dock: one icon per widget. Click activates the widget; right-click or press-and-hold lists its views.
import { useEffect, useRef, useState } from 'react';
import type { DockGroup, ViewState } from './arrangement.ts';

type Props = {
  groups: DockGroup[];
  titleOf: (key: string) => string;
  stateOf: (key: string) => ViewState;
  onActivate: (group: DockGroup) => void;
  onPick: (key: string) => void;
};

export function Dock({ groups, titleOf, stateOf, onActivate, onPick }: Props) {
  const [menu, setMenu] = useState<string | null>(null);
  const hold = useRef<ReturnType<typeof setTimeout>>(undefined);
  const held = useRef(false);
  const dock = useRef<HTMLElement>(null);

  useEffect(() => {
    if (!menu) return;
    const close = (event: Event) => { if (!(event.target instanceof Node && dock.current?.contains(event.target))) setMenu(null); };
    const escape = (event: KeyboardEvent) => { if (event.key === 'Escape') setMenu(null); };
    window.addEventListener('pointerdown', close);
    window.addEventListener('keydown', escape);
    return () => { window.removeEventListener('pointerdown', close); window.removeEventListener('keydown', escape); };
  }, [menu]);

  return <nav ref={dock} aria-label="Dock" className="sw-dock">
    {groups.map(group => <div key={group.widget} className="sw-dock-slot">
      <button aria-label={group.title} data-running={String(group.running)} className={group.running ? 'running' : ''}
        title={group.keys.length > 1 ? `${group.title}: right-click or hold for its ${group.keys.length} views` : group.title}
        onClick={() => { if (held.current) { held.current = false; return; } setMenu(null); onActivate(group); }}
        onContextMenu={event => { event.preventDefault(); setMenu(menu === group.widget ? null : group.widget); }}
        onPointerDown={() => { held.current = false; hold.current = setTimeout(() => { held.current = true; setMenu(group.widget); }, 450); }}
        onPointerUp={() => clearTimeout(hold.current)} onPointerLeave={() => clearTimeout(hold.current)}>
        <span className="sw-dock-glyph" aria-hidden="true">{group.title.slice(0, 1)}</span>
        <small aria-hidden="true">{group.title}</small>
        {group.keys.length > 1 && <i className="sw-dock-count" aria-hidden="true">{group.keys.length}</i>}
      </button>
      {menu === group.widget && <div className="sw-dock-menu" role="menu" aria-label={`${group.title} views`}>
        <p>{group.title}</p>
        {group.keys.map(key => <button key={key} role="menuitem" onClick={() => { setMenu(null); onPick(key); }}>
          <span className={stateOf(key) === 'closed' ? 'dot closed' : 'dot'} />{titleOf(key)}<small>{stateOf(key)}</small>
        </button>)}
      </div>}
    </div>)}
  </nav>;
}
