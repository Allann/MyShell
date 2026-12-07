// PROTOTYPE — throwaway dock: one icon per widget, macOS style. Click focuses the widget's most recent window
// (or opens its first view); right-click or press-and-hold lists its views. Icons shrink to fit; never scrolls.
import { useEffect, useRef, useState } from 'react';
import type { Item } from './items';

export function Dock({ items, isOpen, recency, describe, onOpen }: {
  items: Item[];
  isOpen: (key: string) => boolean;
  /** Higher is more recently focused. */
  recency: (key: string) => number;
  describe: (key: string) => string;
  onOpen: (key: string) => void;
}) {
  const [menu, setMenu] = useState<string | null>(null);
  const hold = useRef<ReturnType<typeof setTimeout>>(undefined);
  const held = useRef(false);
  const dock = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!menu) return;
    const close = (event: Event) => { if (!(event.target instanceof Node && dock.current?.contains(event.target))) setMenu(null); };
    const escape = (event: KeyboardEvent) => { if (event.key === 'Escape') setMenu(null); };
    window.addEventListener('pointerdown', close);
    window.addEventListener('keydown', escape);
    window.addEventListener('blur', () => setMenu(null), { once: true });
    return () => { window.removeEventListener('pointerdown', close); window.removeEventListener('keydown', escape); };
  }, [menu]);

  const widgets = [...new Map(items.map(item => [item.widget.key, item.widget])).values()];

  return <div ref={dock} className="sp-dock">
    {widgets.map(widget => {
      const views = items.filter(item => item.widget.key === widget.key);
      const open = views.filter(view => isOpen(view.key));
      const activate = () => {
        if (held.current) { held.current = false; return; }
        setMenu(null);
        const latest = [...open].sort((a, b) => recency(b.key) - recency(a.key))[0];
        onOpen((latest ?? views[0]).key);
      };
      return <div key={widget.key} className="sp-dock-slot">
        <button className={open.length ? 'open' : ''} title={views.length > 1 ? `${widget.title} — right-click or hold for its ${views.length} views` : widget.title}
          onClick={activate}
          onContextMenu={event => { event.preventDefault(); setMenu(menu === widget.key ? null : widget.key); }}
          onPointerDown={() => { held.current = false; hold.current = setTimeout(() => { held.current = true; setMenu(widget.key); }, 450); }}
          onPointerUp={() => clearTimeout(hold.current)} onPointerLeave={() => clearTimeout(hold.current)}>
          <span className="sp-dock-glyph">{widget.glyph}</span><small>{widget.title}</small>
          {views.length > 1 && <i className="sp-dock-count">{views.length}</i>}
        </button>
        {menu === widget.key && <div className="sp-dock-menu" role="menu">
          <p>{widget.title}</p>
          {views.map(view => <button key={view.key} role="menuitem" onClick={() => { setMenu(null); onOpen(view.key); }}>
            <span className={isOpen(view.key) ? 'dot' : 'dot closed'} />{view.title}<small>{describe(view.key)}</small>
          </button>)}
        </div>}
      </div>;
    })}
  </div>;
}
