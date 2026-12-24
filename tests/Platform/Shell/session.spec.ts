import { test, expect } from '../../../src/Platform/Shell/node_modules/@playwright/test';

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
    return request.method() === 'POST' ? route.fulfill({ json: { username: 'administrator' } })
      : route.fulfill({ json: { widgets: [], logs: [], revision: 0, broker: 'none', events: [] } });
  });
  await page.goto('/#token=bootstrap-secret');
  await expect(page.getByText('No widgets installed')).toBeVisible();
  expect(calls[0]).toBe('POST /api/session Bearer bootstrap-secret');
});

test('the shell signs in again when it reconnects, because a restarted runtime has no sessions', async ({ page }) => {
  let sessions = 0;
  await page.route('**/api/**', route => {
    if (route.request().method() === 'POST') { sessions++; return route.fulfill({ json: { username: 'administrator' } }); }
    return route.fulfill({ json: { widgets: [], logs: [], revision: 0, broker: 'none', events: [] } });
  });
  await page.goto('/#token=bootstrap-secret');
  await expect.poll(() => sessions, { timeout: 15_000 }).toBeGreaterThan(1);
});

for (const layout of ['classic', 'spatial']) {
  test(`the ${layout} layout shows who is signed in`, async ({ page }) => {
    await page.addInitScript(value => localStorage.setItem('shell-layout', value), layout);
    await page.route('**/api/**', route => route.request().method() === 'POST' ? route.fulfill({ json: { username: 'sam.lee' } })
      : route.fulfill({ json: { widgets: [], logs: [], revision: 0, broker: 'none', events: [] } }));
    await page.goto('/#token=bootstrap-secret');
    await expect(page.getByText('Signed in as sam.lee')).toBeVisible();
  });
}
