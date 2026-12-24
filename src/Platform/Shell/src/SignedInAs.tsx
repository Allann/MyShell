import type { Session } from './runtime';

/** Who is signed in, and the way out where there is one. */
export function SignedInAs({ session, className, onSignOut }: { session: Session | null; className: string; onSignOut: () => void }) {
  if (!session) return null;
  return <><span className={className}>Signed in as {session.username}</span>{session.canSignOut && <button onClick={onSignOut}>Sign out</button>}</>;
}
