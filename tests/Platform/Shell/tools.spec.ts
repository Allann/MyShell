import { test, expect } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { calculator, localOwner } from './fixtures';

const calendars = {
  ...calculator, id: 'calendars', title: 'Calendars', container: 'owned-calendars', releasePath: 'approved/calendars',
  manifest: { ...calculator.manifest, contractVersion: 2, id: 'calendars', title: 'Calendars',
    events: { publishes: ['calendar.created', 'calendar.changed'], consumes: [], snapshot: '/api/snapshot' } },
};
const observed = { time: '2026-12-05T01:02:04Z', source: 'calendars', type: 'calendar.created', sequence: 7, id: '0193a000-0000-7000-8000-000000000007' };

test.beforeEach(async ({ context }) => {
  await context.route('**/api/changes', route => route.abort());
  await context.route('**/api/session', route => route.fulfill({ json: localOwner }));
  await context.route('**/api/snapshot', route => route.fulfill({ json: {
    widgets: [calculator, calendars], logs: [{ at: '2026-12-05T01:02:03Z', id: 'calculator', message: 'Widget ready' }], revision: 1,
    broker: 'provisioned', events: [observed],
  } }));
});

test('developer tools show declared events, broker provisioning and recent events without payloads', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('button', { name: 'Developer tools', exact: true }).click();
  const tools = page.getByRole('complementary', { name: 'Developer tools' });
  const calendarsDetails = tools.getByRole('article').filter({ hasText: 'owned-calendars' });
  await expect(calendarsDetails.getByText('calendar.created, calendar.changed', { exact: true })).toBeVisible();
  await expect(calendarsDetails.getByText('Provisioned', { exact: true })).toBeVisible();
  await expect(tools.getByRole('article').filter({ hasText: 'owned-calculator' }).getByText('Publishes')).toHaveCount(0);
  const events = tools.getByRole('list', { name: 'Recent events' });
  await expect(events.getByRole('listitem')).toHaveCount(1);
  await expect(events.getByText('calendars · calendar.created · #7 · 0193a000-0000-7000-8000-000000000007')).toBeVisible();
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
