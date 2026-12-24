import { test, expect, type Page } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { calculator, localOwner, presentationPage } from './fixtures';

test('session bootstrap removes token fragment and authenticates runtime requests', async ({ page }) => {
  let authorization = '';
  await page.route('**/api/**', route => {
    authorization = route.request().headers().authorization;
    return route.fulfill({ json: { widgets: [], logs: [], revision: 0, broker: 'none', events: [] } });
  });
  await page.goto('/#token=bootstrap-secret');
  await expect(page.getByText('No widgets installed')).toBeVisible();
  expect(new URL(page.url()).hash).toBe('');
  await expect.poll(() => authorization).toBe('Bearer bootstrap-secret');
  await page.reload();
  await expect.poll(() => authorization).toBe('Bearer bootstrap-secret');
});

test('the shell starts a session before it loads widgets, so their embedded pages are signed in', async ({ page }) => {
  const calls: string[] = [];
  await page.route('**/api/**', route => {
    const request = route.request();
    calls.push(`${request.method()} ${new URL(request.url()).pathname} ${request.headers().authorization}`);
    return request.method() === 'POST' ? route.fulfill({ json: localOwner })
      : route.fulfill({ json: { widgets: [], logs: [], revision: 0, broker: 'none', events: [] } });
  });
  await page.goto('/#token=bootstrap-secret');
  await expect(page.getByText('No widgets installed')).toBeVisible();
  expect(calls[0]).toBe('POST /api/session Bearer bootstrap-secret');
});

test('the shell signs in again when it reconnects, because a restarted runtime has no sessions', async ({ page }) => {
  let sessions = 0;
  await page.route('**/api/**', route => {
    if (route.request().method() === 'POST') { sessions++; return route.fulfill({ json: localOwner }); }
    return route.fulfill({ json: { widgets: [], logs: [], revision: 0, broker: 'none', events: [] } });
  });
  await page.goto('/#token=bootstrap-secret');
  await expect.poll(() => sessions, { timeout: 15_000 }).toBeGreaterThan(1);
});

for (const layout of ['classic', 'spatial']) {
  test(`the ${layout} layout shows who is signed in`, async ({ page }) => {
    await page.addInitScript(value => localStorage.setItem('shell-layout', value), layout);
    await page.route('**/api/**', route => route.request().method() === 'POST' ? route.fulfill({ json: { ...localOwner, username: 'sam.lee' } })
      : route.fulfill({ json: { widgets: [], logs: [], revision: 0, broker: 'none', events: [] } }));
    await page.goto('/#token=bootstrap-secret');
    await expect(page.getByText('Signed in as sam.lee')).toBeVisible();
  });
}

const sam = { username: 'sam.lee', platformAdministrator: false, canSignOut: true };

/** A shared installation; the test decides who, if anyone, is signed in. */
async function sharedInstallation(page: Page, signedIn: object | null) {
  const runtime = { signedIn, signOuts: 0 };
  const nobody = { status: 401, contentType: 'application/problem+json', body: JSON.stringify({ title: 'Nobody is signed in.', signIn: '/sign-in' }) };
  await page.route('**/api/**', route => {
    if (route.request().method() === 'DELETE') { runtime.signOuts++; runtime.signedIn = null; return route.fulfill({ status: 204 }); }
    if (!runtime.signedIn) return route.fulfill(nobody);
    if (route.request().url().endsWith('/api/session')) return route.fulfill({ json: runtime.signedIn });
    if (route.request().url().endsWith('/api/changes')) return route.abort();
    return route.fulfill({ json: { widgets: [calculator], logs: [], revision: 0, broker: 'none', events: [] } });
  });
  await page.route('**/sign-in', route => route.fulfill({ contentType: 'text/html', body: '<h1>Keycloak</h1>' }));
  await page.route('https://calculator.dev.localhost:7443/**', route => route.fulfill({ contentType: 'text/html', body: presentationPage('acknowledge') }));
  return runtime;
}

test('on a shared installation, opening the shell without a session goes to sign in', async ({ page }) => {
  await sharedInstallation(page, null);
  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'Keycloak' })).toBeVisible();
  expect(new URL(page.url()).pathname).toBe('/sign-in');
});

test('when a session ends the shell covers every widget and waits to be asked before signing in again', async ({ page }) => {
  const runtime = await sharedInstallation(page, sam);
  await page.goto('/');
  await page.getByRole('navigation').getByRole('button', { name: 'Calculator', exact: true }).click();
  await expect(page.locator('iframe')).toHaveCount(1);
  runtime.signedIn = null;
  await expect(page.getByText('Your session has ended.')).toBeVisible({ timeout: 15_000 });
  await expect(page.locator('iframe')).toHaveCount(0);
  await page.getByRole('link', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'Keycloak' })).toBeVisible();
});

for (const layout of ['classic', 'spatial']) {
  test(`signing out from the ${layout} layout ends the session and leaves nothing on screen`, async ({ page }) => {
    await page.addInitScript(value => localStorage.setItem('shell-layout', value), layout);
    const runtime = await sharedInstallation(page, sam);
    await page.goto('/');
    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.getByText('You have signed out.')).toBeVisible();
    await expect(page.getByText('Calculator')).toHaveCount(0);
    expect(runtime.signOuts).toBe(1);
  });

  test(`the ${layout} layout offers developer tools only to a platform administrator`, async ({ page }) => {
    // Left open by an administrator who used this browser before.
    await page.addInitScript(value => { localStorage.setItem('shell-layout', value); sessionStorage.setItem('shell-tools', 'open'); }, layout);
    const runtime = await sharedInstallation(page, sam);
    await page.goto('/');
    await expect(page.getByText('Signed in as sam.lee')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Developer tools' })).toHaveCount(0);
    await expect(page.getByRole('complementary', { name: 'Developer tools' })).toHaveCount(0);
    runtime.signedIn = { ...sam, platformAdministrator: true };
    await page.reload();
    await expect(page.getByRole('button', { name: 'Developer tools' })).toBeVisible();
  });
}

test('a personal PC has no sign-out, because its launch token would sign in again', async ({ page }) => {
  await sharedInstallation(page, localOwner);
  await page.goto('/');
  await expect(page.getByText('Signed in as administrator')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Sign out' })).toHaveCount(0);
});

test('a sign-out that fails says so and leaves the person signed in', async ({ page }) => {
  await sharedInstallation(page, sam);
  await page.route('**/api/session', route => route.request().method() === 'DELETE' ? route.fulfill({ status: 500 }) : route.fallback());
  await page.goto('/');
  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByRole('alert')).toHaveText('You may still be signed in. Try signing out again.');
  await expect(page.getByText('Signed in as sam.lee')).toBeVisible();
});
