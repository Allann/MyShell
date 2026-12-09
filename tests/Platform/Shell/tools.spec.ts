import { test, expect } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { calculator } from './fixtures';

test.beforeEach(async ({ context }) => {
  await context.route('**/api/changes', route => route.abort());
  await context.route('**/api/snapshot', route => route.fulfill({ json: { widgets: [calculator], logs: [{ at: '2026-12-05T01:02:03Z', id: 'calculator', message: 'Widget ready' }], revision: 1 } }));
});

test('developer tools expose widget details and remember open state on refresh', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('button', { name: 'Developer tools', exact: true }).click();
  const tools = page.getByRole('complementary', { name: 'Developer tools' });
  await expect(tools).toBeVisible();
  await expect(tools.getByText('owned-calculator', { exact: true })).toBeVisible();
  await expect(tools.getByText('approved/calculator', { exact: true })).toBeVisible();
  await expect(tools.getByText('Widget ready', { exact: false })).toBeVisible();
  await expect(tools.getByText('Raw manifest')).toBeVisible();
  await page.reload();
  await expect(tools).toBeVisible();
  await page.getByRole('button', { name: 'Developer tools', exact: true }).click();
  await page.reload();
  await expect(tools).toHaveCount(0);
});

test('pop-out replaces the sidebar, docks back, and closing hides tools', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('button', { name: 'Developer tools', exact: true }).click();
  const popupEvent = page.waitForEvent('popup');
  await page.getByRole('button', { name: 'Pop out', exact: true }).click();
  const popup = await popupEvent;
  await expect(page.getByRole('complementary', { name: 'Developer tools' })).toHaveCount(0);
  await expect(popup.getByText('owned-calculator', { exact: true })).toBeVisible();
  await popup.getByRole('button', { name: 'Dock', exact: true }).click();
  await expect(page.getByRole('complementary', { name: 'Developer tools' })).toBeVisible();
  const anotherPopupEvent = page.waitForEvent('popup');
  await page.getByRole('button', { name: 'Pop out', exact: true }).click();
  await (await anotherPopupEvent).close();
  await expect(page.getByRole('button', { name: 'Developer tools', exact: true })).toHaveAttribute('aria-pressed', 'false');
  await page.getByRole('button', { name: 'Developer tools', exact: true }).click();
  await expect(page.getByRole('complementary', { name: 'Developer tools' })).toBeVisible();
});
