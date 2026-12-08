import { useState } from 'react';
import { useRuntime } from './useRuntime';
import { useDevTools } from './useDevTools';
import { DevTools } from './DevTools';
import { Navigation } from './Navigation';
import { ViewHost } from './ViewHost';
import { navigation, openView, visibleWidgets, type Selection } from './workspace';
import { chooseLayout, monitorHint } from './spatial/screens.ts';
import { useLayoutSetting, useScreenInfo } from './spatial/browserScreens.ts';
import { SpatialWorkspace } from './spatial/SpatialWorkspace.tsx';
import { LayoutSelect } from './spatial/LayoutSelect.tsx';
import './style.css';

export function App() {
  const { snapshot, connectionError: error } = useRuntime();
  const tools = useDevTools();
  const screens = useScreenInfo();
  const layout = useLayoutSetting();
  const [commandError, setCommandError] = useState('');
  const [selected, setSelected] = useState<Selection | null>(null);
  const widgets = visibleWidgets(snapshot);

  if (chooseLayout(layout.setting, screens.info) === 'spatial')
    return <SpatialWorkspace snapshot={snapshot} widgets={widgets} connectionError={error} tools={tools} info={screens.info} detectExactly={screens.detectExactly}
      setting={layout.setting} onSetting={layout.setSetting} selected={selected} onSelect={setSelected} />;

  const hint = monitorHint(screens.info);

  const open = openView(widgets, selected);
  return <div className="workspace">
    <aside className="navigation"><a className="brand" href="/">MyShell<span>Widget workspace</span></a>
      <Navigation entries={navigation(widgets)} inspecting={tools.open} onSelect={setSelected} />
      <p className="footnote">Independent widgets.<br />One workspace.</p></aside>
    <main><header><div><p className="eyebrow">MY WORKSPACE</p><h1>Your workspace</h1></div><div className="header-actions"><LayoutSelect setting={layout.setting} onChange={layout.setSetting} /><button aria-pressed={tools.open} onClick={tools.toggle}>Developer tools</button></div></header>
      {hint && <p role="status" className="hint">Stretch this window across your {hint.count ? `${hint.count} ` : ''}monitors to use the spatial workspace.</p>}
      {error && <p role="alert" className="alert">{error}</p>}
      {commandError && <p role="alert" className="alert">{commandError}</p>}
      {open ? <ViewHost open={open} inspecting={tools.open} onCommandError={setCommandError} />
        : <section className="home"><span className="empty-icon">◇</span><h2>{widgets.length ? 'Choose a widget' : 'No widgets installed'}</h2><p>Add an approved widget release to your install folder.<br />It will appear here when the runtime discovers it.</p></section>}
    </main>
    {tools.open && <DevTools snapshot={snapshot} container={tools.container} popOut={tools.popOut} dock={tools.dock} />}
  </div>;
}
