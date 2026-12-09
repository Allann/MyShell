import { test, expect } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { calculator } from './fixtures';

test('authenticated SSE pushes contributions without waiting for fallback', async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('shell-token', 'browser-test'));
  await page.route('**/api/snapshot', route => route.fulfill({ json: { widgets: [], logs: [], revision: 0, broker: 'none', events: [] } }));
  let auth = '';
  await page.route('**/api/changes', route => {
    auth = route.request().headers().authorization;
    return route.fulfill({ contentType: 'text/event-stream', body: `data: ${JSON.stringify({ widgets: [calculator], logs: [], revision: 1, broker: 'none', events: [] })}\n\n` });
  });
  await page.goto('/');
  await expect(page.getByRole('navigation').getByRole('button', { name: 'Calculator', exact: true })).toBeVisible({ timeout: 2500 });
  expect(auth).toBe('Bearer browser-test');
});
