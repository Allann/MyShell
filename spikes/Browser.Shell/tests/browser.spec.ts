import { test, expect } from '@playwright/test';
import { join } from 'node:path';

test('separate HTTPS widget origins survive independent lifecycle changes', async ({ page }) => {
  const origin = process.env.POC_SHELL_ORIGIN!;
  const token = process.env.POC_SESSION_TOKEN!;
  await page.goto(`${origin}/#token=${encodeURIComponent(token)}`);
  await expect(page.getByRole('heading', { name: 'Widget ecosystem' })).toBeVisible();
  await page.getByRole('button', { name: 'Start Calendar', exact: true }).click();
  await page.getByRole('button', { name: 'Start Organisation', exact: true }).click();
  const calendar = page.frameLocator('iframe[title="Calendar"]');
  const organisation = page.frameLocator('iframe[title="Organisation"]');
  await expect(calendar.getByRole('heading', { name: 'Calendar', exact: true })).toBeVisible();
  await expect(organisation.getByRole('heading', { name: 'Organisation', exact: true })).toBeVisible();
  await expect(page).not.toHaveURL(/token=/);

  const calendarFrame = page.frames().find(frame => new URL(frame.url()).hostname === 'calendar.dev.localhost')!;
  expect(await calendarFrame.evaluate(() => {
    try { return parent.document.title; } catch { return 'blocked'; }
  })).toBe('blocked');
  expect(await calendarFrame.evaluate(() => {
    try { return parent.frames[1].document.title; } catch { return 'blocked'; }
  })).toBe('blocked');
  expect(await calendarFrame.evaluate(() => sessionStorage.getItem('poc-token'))).toBeNull();

  await calendar.getByRole('button', { name: 'Save marker' }).click();
  await expect(calendar.locator('#value')).toHaveText('saved inside widget');
  await page.getByRole('button', { name: 'Stop Calendar', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Run Calendar command', exact: true })).toBeDisabled();
  await expect(page.locator('iframe[title="Calendar"]')).toHaveCount(0);
  await organisation.getByRole('button', { name: 'Save marker' }).click();
  await expect(organisation.locator('#value')).toHaveText('saved inside widget');

  const rejected = await page.evaluate(async token => {
    const response = await fetch('/api/widgets/calendar/command', {
      method: 'POST', headers: { Authorization: `Bearer ${token}` }, body: 'must not run later',
    });
    return response.status;
  }, token);
  expect(rejected).toBe(409);
  const organisationFrame = page.frames().find(frame => new URL(frame.url()).hostname === 'org.dev.localhost')!;
  const crossOriginControl = await organisationFrame.evaluate(async ({ origin, token }) => {
    try {
      await fetch(`${origin}/api/widgets/org/stop`, {
        method: 'POST', headers: { Authorization: `Bearer ${token}` },
      });
      return 'allowed';
    } catch { return 'blocked'; }
  }, { origin, token });
  expect(crossOriginControl).toBe('blocked');
  // Observe fresh server state after the shell's polling interval; an old enabled button is insufficient.
  await page.waitForTimeout(1200);
  const peerAvailable = await page.evaluate(async token => {
    const response = await fetch('/api/widgets', { headers: { Authorization: `Bearer ${token}` } });
    const widgets: { id: string; available: boolean }[] = await response.json();
    return widgets.find(widget => widget.id === 'org')?.available;
  }, token);
  expect(peerAvailable).toBe(true);
  await expect(organisation.getByRole('button', { name: 'Save marker' })).toBeEnabled();
  await page.getByRole('button', { name: 'Start Calendar', exact: true }).click();
  await expect(calendar.locator('#value')).toHaveText('saved inside widget');
  await expect(page.getByRole('button', { name: 'Run Calendar command', exact: true })).toBeEnabled();
  await page.screenshot({ path: join(process.env.POC_EVIDENCE_DIR ?? 'test-results', 'local', 'browser-shell.png'), fullPage: true });
});
