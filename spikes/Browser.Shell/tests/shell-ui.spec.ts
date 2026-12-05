import { test, expect } from '@playwright/test';

test('a timed-out dispatched command warns that its outcome is unknown', async ({ page }) => {
  await page.route('**/api/widgets', route => route.fulfill({ json: [
    { id: 'calendar', title: 'Calendar', origin: 'http://127.0.0.1:6174/fixture', available: true },
  ] }));
  await page.route('**/fixture', route => route.fulfill({ body: '<h1>Calendar</h1>', contentType: 'text/html' }));
  await page.route('**/api/widgets/calendar/command', route => route.fulfill({ status: 504 }));
  await page.goto('/#token=test-ui-session');
  await page.getByRole('button', { name: 'Run Calendar command', exact: true }).click();
  await expect(page.getByRole('alert')).toHaveText('Command outcome unknown. Check widget state before retrying.');
});

test('connection feedback clears on recovery and returns after access is lost', async ({ page }) => {
  let reachable = false;
  await page.route('**/api/widgets', route => reachable ? route.fulfill({ json: [] }) : route.abort());
  await page.goto('/#token=test-ui-session');
  await expect(page.getByRole('alert')).toBeVisible();
  await expect(page.getByRole('alert')).toContainText('browser local-network permission');
  reachable = true;
  await expect(page.getByRole('alert')).toHaveCount(0);
  reachable = false;
  await expect(page.getByRole('alert')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Widget ecosystem' })).toBeVisible();
});

test('shell shows declared widgets with unavailable commands disabled', async ({ page }) => {
  await page.route('**/api/widgets', route => route.fulfill({ json: [
    { id: 'calendar', title: 'Calendar', origin: 'https://calendar.localhost:7443', available: false },
    { id: 'org', title: 'Organisation', origin: 'https://org.localhost:7443', available: false },
  ] }));
  await page.goto('/#token=test-ui-session');
  await expect(page.getByRole('heading', { name: 'Widget ecosystem' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Start Calendar', exact: true })).toBeEnabled();
  await expect(page.getByRole('button', { name: 'Run Calendar command', exact: true })).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Start Organisation', exact: true })).toBeEnabled();
  await expect(page).not.toHaveURL(/token=/);
});

test('stopping one contribution leaves its peer enabled and reports rejected commands', async ({ page }) => {
  let calendarAvailable = true;
  await page.route('https://calendar.localhost:7443/**', route => route.fulfill({ body: '<h1>Calendar</h1>', contentType: 'text/html' }));
  await page.route('https://org.localhost:7443/**', route => route.fulfill({ body: '<h1>Organisation</h1>', contentType: 'text/html' }));
  await page.route('**/api/widgets', route => route.fulfill({ json: [
    { id: 'calendar', title: 'Calendar', origin: 'https://calendar.localhost:7443', available: calendarAvailable },
    { id: 'org', title: 'Organisation', origin: 'https://org.localhost:7443', available: true },
  ] }));
  await page.route('**/api/widgets/calendar/stop', async route => {
    calendarAvailable = false;
    await route.fulfill({ status: 204 });
  });
  await page.route('**/api/widgets/org/command', route => route.fulfill({ status: 409 }));
  await page.goto('/#token=test-ui-session');
  await page.getByRole('button', { name: 'Stop Calendar', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Run Calendar command', exact: true })).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Run Organisation command', exact: true })).toBeEnabled();
  await expect(page.locator('iframe[title="Calendar"]')).toHaveCount(0);
  await expect(page.locator('iframe[title="Organisation"]')).toHaveCount(1);
  await page.getByRole('button', { name: 'Run Organisation command', exact: true }).click();
  await expect(page.getByRole('alert')).toHaveText('Widget unavailable. The command was not queued.');
});

test('runtime authentication failure is visible in the shell', async ({ page }) => {
  await page.route('**/api/widgets', route => route.fulfill({ status: 401 }));
  await page.goto('/#token=wrong-ui-session');
  await expect(page.getByRole('alert')).toHaveText('Runtime request failed (401).');
});
