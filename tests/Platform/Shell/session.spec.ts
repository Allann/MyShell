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
