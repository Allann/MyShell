import { test, expect } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { calculator, localOwner } from './fixtures';

test('inspection markers expose contribution metadata without blocking controls', async ({ page }) => {
  await page.route('**/api/changes', route => route.abort());
  await page.route('**/api/session', route => route.fulfill({ json: localOwner }));
  await page.route('**/api/snapshot', route => route.fulfill({ json: { widgets: [calculator], logs: [], revision: 1, broker: 'none', events: [] } }));
  await page.route('https://calculator.dev.localhost:7443/', route => route.fulfill({ body: '<h1>Calculator</h1>', contentType: 'text/html' }));
  await page.goto('/');
  await page.getByRole('button', { name: 'Developer tools', exact: true }).click();
  const marker = page.getByRole('button', { name: 'Inspect calculator/main sidebar', exact: true });
  await marker.focus();
  await expect(page.getByRole('tooltip')).toContainText('calculator');
  await expect(page.getByRole('tooltip')).toContainText('main');
  await expect(page.getByRole('tooltip')).toContainText('1.0.0');
  await expect(page.getByRole('tooltip')).toContainText('https://calculator.dev.localhost:7443');
  await page.getByRole('navigation').getByRole('button', { name: 'Calculator', exact: true }).click();
  await expect(page.locator('iframe')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Inspect calculator/clear command' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Inspect calculator/main view' })).toBeVisible();
  const popupEvent = page.waitForEvent('popup');
  await page.getByRole('button', { name: 'Pop out' }).click();
  const popup = await popupEvent;
  await expect(marker).toBeVisible();
  await popup.close();
  await expect(marker).toHaveCount(0);
});
