import { createRoot } from 'react-dom/client';
import { App } from './App';
import { SpatialPrototype } from './prototype-spatial/SpatialPrototype';

const token = new URLSearchParams(location.hash.slice(1)).get('token');
if (token) {
  sessionStorage.setItem('shell-token', token);
  history.replaceState(null, '', location.pathname + location.search);
}
// PROTOTYPE — throwaway spatial workspace, opt-in by URL only; see docs/Concept/prototype-1.
const spatialPrototype = new URLSearchParams(location.search).get('prototype') === 'spatial';
createRoot(document.getElementById('root')!).render(spatialPrototype ? <SpatialPrototype /> : <App />);
