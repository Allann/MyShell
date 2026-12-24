import { test, expect, type Page } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { calculator, manifest, presentationPage, localOwner } from './fixtures';

async function openCalculator(page: Page, mode: 'acknowledge' | 'reject' | 'silent') {
  const runtimeCommands: string[] = [];
  page.on('request', request => { if (request.url().includes('/api/widgets/')) runtimeCommands.push(request.url()); });
  await page.route('**/api/changes', route => route.abort());
  await page.route('**/api/session', route => route.fulfill({ json: localOwner }));
  await page.route('**/api/snapshot', route => route.fulfill({ json: { widgets: [calculator], logs: [], revision: 1, broker: 'none', events: [] } }));
  await page.route('https://calculator.dev.localhost:7443/', route => route.fulfill({ contentType: 'text/html', body: presentationPage(mode) }));
  await page.goto('/');
  await page.getByRole('navigation').getByRole('button', { name: 'Calculator', exact: true }).click();
  const frame = page.frameLocator('iframe[title="Calculator"]');
  await expect(frame.getByRole('heading', { name: 'Calculator page' })).toBeVisible();
  const clear = page.getByRole('button', { name: 'Clear calculator', exact: true });
  await expect(clear).toBeEnabled();
  return { frame, clear, runtimeCommands };
}

test('a view command reaches the open presentation once through the bridge, not the runtime', async ({ page }) => {
  const { frame, clear, runtimeCommands } = await openCalculator(page, 'acknowledge');
  await clear.click();
  await expect(frame.locator('#count')).toHaveText('1');
  await expect(page.getByRole('alert')).toHaveCount(0);
  expect(runtimeCommands).toEqual([]);
});

test('a missing acknowledgement reports outcome unknown and is never retried', async ({ page }) => {
  const { frame, clear } = await openCalculator(page, 'silent');
  await clear.click();
  await expect(page.getByRole('alert')).toContainText('outcome unknown', { timeout: 6000 });
  await page.waitForTimeout(1000);
  await expect(frame.locator('#count')).toHaveText('1');
});

test('a command the presentation rejects is reported', async ({ page }) => {
  const { clear } = await openCalculator(page, 'reject');
  await clear.click();
  await expect(page.getByRole('alert')).toContainText('rejected');
});

test('a developer-only command is offered and dispatched only while developer tools are open', async ({ page }) => {
  const seed = { id: 'seed', title: 'Load sample data', developerOnly: true };
  const widget = { ...calculator, manifest: { ...manifest, views: [{ ...manifest.views[0], commands: [...manifest.views[0].commands, seed] }] } };
  await page.route('**/api/changes', route => route.abort());
  await page.route('**/api/session', route => route.fulfill({ json: localOwner }));
  await page.route('**/api/snapshot', route => route.fulfill({ json: { widgets: [widget], logs: [], revision: 1, broker: 'none', events: [] } }));
  await page.route('https://calculator.dev.localhost:7443/', route => route.fulfill({ contentType: 'text/html', body: presentationPage('acknowledge') }));
  await page.goto('/');
  await page.getByRole('navigation').getByRole('button', { name: 'Calculator', exact: true }).click();
  const frame = page.frameLocator('iframe[title="Calculator"]');
  await expect(frame.getByRole('heading', { name: 'Calculator page' })).toBeVisible();
  const load = page.getByRole('button', { name: 'Load sample data', exact: true });
  await expect(page.getByRole('button', { name: 'Clear calculator', exact: true })).toBeEnabled();
  await expect(load).toHaveCount(0);
  await page.getByRole('button', { name: 'Developer tools' }).click();
  await expect(load).toBeEnabled();
  await load.click();
  await expect(frame.locator('#count')).toHaveText('1');
  await page.getByRole('button', { name: 'Developer tools' }).click();
  await expect(load).toHaveCount(0);
});