import { useState } from 'react';
import { useRuntime } from './useRuntime';
import { useDevTools } from './useDevTools';
import { DevTools } from './DevTools';
import { Navigation } from './Navigation';
import { ViewHost } from './ViewHost';
import { navigation, openView, visibleWidgets, type Selection } from './workspace';
import { chooseLayout } from './spatial/screens.ts';
import { useLayoutSetting, useScreenInfo } from './spatial/browserScreens.ts';
import { SpatialWorkspace } from './spatial/SpatialWorkspace.tsx';
import { SignedInAs } from './SignedInAs';
import { LayoutSelect } from './spatial/LayoutSelect.tsx';
import './style.css';

export function App() {
  const { snapshot, connectionError: error, session, farewell, signOut } = useRuntime();
  const tools = useDevTools(session?.platformAdministrator ?? false);
  const screens = useScreenInfo();
  const layout = useLayoutSetting();
  const [commandError, setCommandError] = useState('');
  const [selected, setSelected] = useState<Selection | null>(null);
  const widgets = visibleWidgets(snapshot);

  if (farewell) return <main className="farewell"><h1>MyShell</h1><p role="status">{farewell.message}</p><a href={farewell.signIn}>Sign in</a></main>;

  if (chooseLayout(layout.setting, screens.info) === 'spatial')
    return <SpatialWorkspace snapshot={snapshot} widgets={widgets} connectionError={error} session={session} onSignOut={signOut} tools={tools} info={screens.info}
      setting={layout.setting} onSetting={layout.setSetting} selected={selected} onSelect={setSelected} />;

  const open = openView(widgets, selected);
  return <div className="workspace">
    <aside className="navigation"><a className="brand" href="/">MyShell<span>Widget workspace</span></a>
      <Navigation entries={navigation(widgets)} inspecting={tools.open} onSelect={setSelected} />
      <p className="footnote">Independent widgets.<br />One workspace.</p></aside>
    <main><header><div><p className="eyebrow">MY WORKSPACE</p><h1>Your workspace</h1></div><div className="header-actions"><SignedInAs session={session} className="signed-in" onSignOut={signOut} /><LayoutSelect setting={layout.setting} onChange={layout.setSetting} />{tools.allowed && <button aria-pressed={tools.open} onClick={tools.toggle}>Developer tools</button>}</div></header>
      {error && <p role="alert" className="alert">{error}</p>}
      {commandError && <p role="alert" className="alert">{commandError}</p>}
      {open ? <ViewHost open={open} inspecting={tools.open} onCommandError={setCommandError} />
        : <section className="home"><span className="empty-icon">◇</span><h2>{widgets.length ? 'Choose a widget' : 'No widgets installed'}</h2><p>Add an approved widget release to your install folder.<br />It will appear here when the runtime discovers it.</p></section>}
    </main>
    {tools.open && <DevTools snapshot={snapshot} container={tools.container} popOut={tools.popOut} dock={tools.dock} />}
  </div>;
}
