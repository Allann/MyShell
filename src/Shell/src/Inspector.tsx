import { useId } from 'react';
import type { Contribution, Widget } from './contracts';

export function Inspector({ widget, contribution, kind }: { widget: Widget; contribution: Contribution; kind: string }) {
  const id = useId();
  return <span className="inspect" style={{ pointerEvents: 'none' }}><button aria-label={`Inspect ${widget.id}/${contribution.id} ${kind}`} aria-describedby={id}>?</button>
    <span id={id} className="inspect-tip" role="tooltip">{`${widget.id}\n${contribution.id} · ${kind}\n${widget.origin ?? 'No origin'}\n${widget.version} · ${widget.state}`}</span>
  </span>;
}
