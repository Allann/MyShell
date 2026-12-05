import { createRoot } from 'react-dom/client';
import { App } from './App';

const token = new URLSearchParams(location.hash.slice(1)).get('token');
if (token) {
  sessionStorage.setItem('shell-token', token);
  history.replaceState(null, '', location.pathname + location.search);
}
createRoot(document.getElementById('root')!).render(<App />);
