import { useEffect, useRef, useState } from 'react';

/** The developer tools' state. They stay closed for anyone not allowed to use them, whatever this browser remembers. */
export function useDevTools(allowed: boolean) {
  const [wanted, setOpen] = useState(() => sessionStorage.getItem('shell-tools') === 'open');
  const popupRef = useRef<Window | null>(null);
  const [container, setContainer] = useState<HTMLElement | null>(null);
  const open = allowed && wanted;
  useEffect(() => { sessionStorage.setItem('shell-tools', wanted ? 'open' : 'closed'); }, [wanted]);
  useEffect(() => { if (!allowed) setContainer(null); }, [allowed]);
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
  return { allowed, open, container, toggle, popOut, dock: () => setContainer(null) };
}
