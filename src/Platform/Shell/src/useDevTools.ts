import { useEffect, useRef, useState } from 'react';

export function useDevTools() {
  const [open, setOpen] = useState(() => sessionStorage.getItem('shell-tools') === 'open');
  const popupRef = useRef<Window | null>(null);
  const [container, setContainer] = useState<HTMLElement | null>(null);
  useEffect(() => { sessionStorage.setItem('shell-tools', open ? 'open' : 'closed'); }, [open]);
  useEffect(() => {
    const popup = popupRef.current;
    if (!popup || !container) return;
    const timer = setInterval(() => { if (popup.closed) { setContainer(null); setOpen(false); } }, 200);
    const close = () => popup.close();
    window.addEventListener('beforeunload', close);
    return () => { clearInterval(timer); window.removeEventListener('beforeunload', close); popup.close(); };
  }, [container]);
  function popOut() {
    const target = window.open('', 'myshell-developer-tools', 'popup,width=550,height=850');
    if (!target) return;
    target.document.title = 'MyShell developer tools';
    for (const style of document.head.querySelectorAll('style,link[rel="stylesheet"]')) target.document.head.appendChild(style.cloneNode(true));
    target.document.body.style.margin = '0';
    popupRef.current = target;
    setContainer(target.document.body);
  }
  function toggle() { if (open) setContainer(null); setOpen(value => !value); }
  return { open, container, toggle, popOut, dock: () => setContainer(null) };
}
