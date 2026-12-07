// PROTOTYPE — throwaway. What the spatial workspace can open: real runtime views plus fake filler windows.
import type { Snapshot } from '../contracts';
import { navigation, openView, visibleWidgets } from '../workspace';

export type Command = { id: string; title: string; developerOnly?: boolean };
export type Frame = { kind: 'url'; src: string; origin: string } | { kind: 'doc'; html: string; origin: string };
export type Item = {
  key: string; title: string; owner: string; glyph: string; size: { w: number; h: number };
  /** The dock groups windows by widget: one icon per widget. */
  widget: { key: string; title: string; glyph: string };
  frame: Frame | null; commands: Command[]; state: string; fake: boolean;
  /** A window pushed all the way to the edge becomes an icon; this command stays usable on the icon. */
  compact?: { commandId: string; label: string };
};

const glyphs: Record<string, string> = { Calendars: '📅', Calculator: '🧮' };
const sizes: Record<string, { w: number; h: number }> = { Calendars: { w: 920, h: 640 }, Calculator: { w: 380, h: 560 } };

export function runtimeItems(snapshot: Snapshot): Item[] {
  const widgets = visibleWidgets(snapshot);
  return navigation(widgets).map(entry => {
    const open = openView(widgets, entry.selection);
    const origin = entry.widget.origin;
    return {
      key: entry.key, title: entry.view.title, owner: entry.widget.title,
      glyph: glyphs[entry.widget.title] ?? entry.widget.title.slice(0, 1),
      widget: { key: entry.widget.id, title: entry.widget.title, glyph: glyphs[entry.widget.title] ?? entry.widget.title.slice(0, 1) },
      size: sizes[entry.widget.title] ?? { w: 760, h: 560 },
      frame: open?.frame && origin ? { kind: 'url', src: open.frame.source, origin } : null,
      commands: entry.view.commands, state: entry.widget.state, fake: false,
    };
  });
}

// Fake windows are same-origin srcdoc frames: the shell's CSP forbids framing its own URLs (frame-ancestors 'none').
const page = (body: string, script = '') => `<!doctype html><html><head><link rel="stylesheet" href="/prototype-spatial/fake.css"></head><body>${body}${script ? `<script src="${script}"></script>` : ''}</body></html>`;

export function fakeItems(): Item[] {
  const origin = location.origin;
  const fake = (key: string, title: string, glyph: string, w: number, h: number, html: string, commands: Command[] = []): Item =>
    ({ key: `fake/${key}`, title, owner: 'Fake widget', glyph, widget: { key: `fake/${key}`, title, glyph }, size: { w, h }, frame: { kind: 'doc', html, origin }, commands, state: 'ready', fake: true });
  return [
    {
      ...fake('player', 'Now playing', '♫', 440, 300, page(`
        <div class="player"><div class="art">♫</div><div><p class="eyebrow">ALBUM · FAKE WIDGET</p><h1>Night Transit</h1><p id="track">Track 1 · Low Orbit</p>
        <div class="bars" id="bars">${'<i></i>'.repeat(18)}</div><p><button id="toggle">▶ Play</button> <span id="clock">0:00</span></p></div></div>`, '/prototype-spatial/player.js'),
        [{ id: 'play-pause', title: 'Play / pause' }, { id: 'next', title: 'Next track' }]),
      compact: { commandId: 'play-pause', label: '⏯' },
    },
    fake('notes', 'Project notes', '✎', 540, 480, page(`<article><p class="eyebrow">NOTES</p><h1>Ultrawide trial</h1>
      <ul><li>Centre half is for work; sides are peripheral vision.</li><li>Drag a window towards the side: it shrinks but stays live.</li>
      <li>Drag it all the way to the edge: it becomes an icon.</li><li>Shake a window to send the others to the sides.</li>
      <li>Compare variants with ← → or the switcher at the bottom.</li></ul>
      <h2>Things to judge</h2><ol><li>Can you read and use a side window?</li><li>Does the frame rate hold while dragging?</li><li>Which command placement feels right?</li></ol></article>`)),
    fake('reading', 'Reading list', '📖', 480, 440, page(`<article><p class="eyebrow">READING LIST</p><h1>Desktop prior art</h1>
      ${['Lifestreams (1996)', 'WinFS relational storage', 'Nepomuk semantic desktop', 'Exposé and Mission Control', 'Tiling window managers', 'Ink &amp; Switch local-first essays']
        .map((title, index) => `<section><h3>${title}</h3><p>Note ${index + 1}: filler text so the window has real density at reduced scale. Is this still legible at 42%?</p></section>`).join('')}</article>`)),
    fake('inbox', 'Inbox', '✉', 560, 420, page(`<article><p class="eyebrow">INBOX · FAKE</p><table>
      ${[['Payroll', 'Leave balance updated'], ['Facilities', 'Level 3 kitchen closed Friday'], ['Team lead', 'Roster for next week'], ['HR', 'Public holiday reminder'], ['IT', 'Monitor arms arriving'], ['Finance', 'Expense report approved']]
        .map(([from, subject], index) => `<tr><td><b>${from}</b></td><td>${subject}</td><td>09:${10 + index * 7}</td></tr>`).join('')}</table></article>`)),
  ];
}
