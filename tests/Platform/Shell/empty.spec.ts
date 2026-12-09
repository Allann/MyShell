import { test, expect } from '../../../src/Platform/Shell/node_modules/@playwright/test';

test('empty shell stays usable and offers developer tools', async ({ page }) => {
  await page.route('**/api/**', route => route.fulfill({ json: { widgets: [], logs: [], revision: 0, broker: 'none', events: [] } }));
  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'Your workspace' })).toBeVisible();
  await expect(page.getByText('No widgets installed')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Developer tools', exact: true })).toBeEnabled();
});
