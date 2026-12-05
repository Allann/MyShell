import { test, expect } from '@playwright/test';

test('widget controls wait for their script before accepting an action', async ({ page }) => {
  let url = process.env.POC_WIDGET_URL;
  if (!url) {
    const shell = process.env.POC_SHELL_ORIGIN!;
    await page.goto(`${shell}/#token=${encodeURIComponent(process.env.POC_SESSION_TOKEN!)}`);
    const start = page.getByRole('button', { name: 'Start Calendar', exact: true });
    if (await start.isEnabled()) await start.click();
    await expect(page.frameLocator('iframe[title="Calendar"]').getByRole('heading', { name: 'Calendar', exact: true })).toBeVisible();
    url = shell.replace('shell.', 'calendar.');
  }
  await page.route('**/widget.js', async route => {
    await new Promise(resolve => setTimeout(resolve, 800));
    await route.continue();
  });
  await page.goto(url, { waitUntil: 'commit' });
  const save = page.getByRole('button', { name: 'Save marker' });
  await expect(save).toBeDisabled();
  await expect(save).toBeEnabled();
  await save.click();
  await expect(page.locator('#value')).toHaveText('saved inside widget');
});
