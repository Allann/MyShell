import { useState } from 'react';
import { useRuntime } from './useRuntime';
import { useDevTools } from './useDevTools';
import { DevTools } from './DevTools';
import { Navigation } from './Navigation';
import { ViewHost } from './ViewHost';
import { navigation, openView, visibleWidgets, type Selection } from './workspace';
import './style.css';

export function App() {
  const { snapshot, connectionError: error } = useRuntime();
  const tools = useDevTools();
  const [commandError, setCommandError] = useState('');
  const [selected, setSelected] = useState<Selection | null>(null);
  const widgets = visibleWidgets(snapshot);
  const open = openView(widgets, selected);
  return <div className="workspace">
    <aside className="navigation"><a className="brand" href="/">MyShell<span>Widget workspace</span></a>
      <Navigation entries={navigation(widgets)} inspecting={tools.open} onSelect={setSelected} />
      <p className="footnote">Independent widgets.<br />One workspace.</p></aside>
    <main><header><div><p className="eyebrow">MY WORKSPACE</p><h1>Your workspace</h1></div><button aria-pressed={tools.open} onClick={tools.toggle}>Developer tools</button></header>
      {error && <p role="alert" className="alert">{error}</p>}
      {commandError && <p role="alert" className="alert">{commandError}</p>}
      {open ? <ViewHost open={open} inspecting={tools.open} onCommandError={setCommandError} />
        : <section className="home"><span className="empty-icon">◇</span><h2>{widgets.length ? 'Choose a widget' : 'No widgets installed'}</h2><p>Add an approved widget release to your install folder.<br />It will appear here when the runtime discovers it.</p></section>}
    </main>
    {tools.open && <DevTools snapshot={snapshot} container={tools.container} popOut={tools.popOut} dock={tools.dock} />}
  </div>;
}
