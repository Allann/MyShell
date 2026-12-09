import { test, expect } from '../../../src/Platform/Shell/node_modules/@playwright/test';

import { calculator } from './fixtures';

test('runtime fallback adds, disables, recovers and removes a declared widget', async ({ page }) => {
  test.setTimeout(60_000);
  let widgets: object[] = [];
  await page.route('**/api/changes', route => route.abort());
  await page.route('**/api/snapshot', route => route.fulfill({ json: { widgets, logs: [], revision: Date.now(), broker: 'none', events: [] } }));
  await page.route('https://calculator.dev.localhost:7443/', route => route.fulfill({ contentType: 'text/html', body: '<h1>Calculator page</h1>' }));
  await page.goto('/');
  await expect(page.getByText('No widgets installed')).toBeVisible();
  widgets = [calculator];
  const entry = page.getByRole('navigation', { name: 'Widgets' }).getByRole('button', { name: 'Calculator', exact: true });
  await expect(entry).toBeEnabled({ timeout: 7000 });
  await entry.click();
  await expect(page.getByRole('button', { name: 'Clear calculator', exact: true })).toBeEnabled();
  await expect(page.locator('iframe[title="Calculator"]')).toBeVisible();
  widgets = [{ ...calculator, state: 'unavailable' }];
  await expect(entry).toBeDisabled({ timeout: 7000 });
  await expect(page.getByRole('heading', { name: 'Unavailable' })).toBeVisible();
  widgets = [calculator];
  await expect(page.locator('iframe[title="Calculator"]')).toBeVisible({ timeout: 7000 });
  widgets = [{ ...calculator, state: 'removed' }];
  await expect(page.getByText('No widgets installed')).toBeVisible({ timeout: 7000 });
  await expect(entry).toHaveCount(0);
});
