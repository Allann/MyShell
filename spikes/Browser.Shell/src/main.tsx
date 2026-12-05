import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import './style.css';

const token = new URLSearchParams(window.location.hash.slice(1)).get('token');
if (token) {
  sessionStorage.setItem('poc-token', token);
  history.replaceState(null, '', window.location.pathname + window.location.search);
}

createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>);
