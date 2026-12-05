import { test, expect } from '@playwright/test';
import { readFile, readdir } from 'node:fs/promises';
import { join } from 'node:path';

test('public HTTPS shell honours local-network permission allowed denied and revoked', async ({ page, context }) => {
  const runtime = process.env.POC_RUNTIME_ORIGIN!;
  const token = process.env.POC_SESSION_TOKEN!;
  // Load a real public response first. Do not replace its network classification.
  const response = await page.goto('https://example.com');
  expect(response?.ok()).toBeTruthy();
  expect((await response!.securityDetails())?.protocol).toMatch(/TLS|QUIC/);
  const address = await response!.serverAddr();
  expect(address).not.toBeNull();
  expect(address!.ipAddress).not.toMatch(/^(127\.|10\.|192\.168\.|::1$)/);
  console.log(`Public document peer: ${address!.ipAddress}`);
  // No fixture credential may be sent to the public document server.
  await page.route('https://example.com/api/**', route => route.abort());
  const cdp = await context.newCDPSession(page);
  const { targetInfo } = await cdp.send('Target.getTargetInfo');
  const browserContextId = targetInfo.browserContextId;
  await cdp.send('Browser.grantPermissions', { origin: 'https://example.com', permissions: [], browserContextId });
  const assets = await readdir('dist/assets');
  const script = await readFile(join('dist/assets', assets.find(name => name.endsWith('.js'))!), 'utf8');
  const css = await readFile(join('dist/assets', assets.find(name => name.endsWith('.css'))!), 'utf8');
  await page.evaluate(({ token, runtime, css }) => {
    document.head.innerHTML = '';
    document.body.innerHTML = '<div id="root"></div>';
    const style = document.createElement('style'); style.textContent = css; document.head.append(style);
    sessionStorage.setItem('poc-token', token);
    sessionStorage.setItem('poc-runtime-origin', runtime);
  }, { token, runtime, css });
  await page.evaluate(script);
  await expect(page.getByRole('heading', { name: 'Widget ecosystem' })).toBeVisible();
  await expect(page.getByRole('alert')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Start Calendar', exact: true })).toHaveCount(0);

  await context.grantPermissions(['local-network-access'], { origin: 'https://example.com' });
  await page.getByRole('button', { name: 'Start Calendar', exact: true }).click();
  await page.getByRole('button', { name: 'Start Organisation', exact: true }).click();
  const calendar = page.frameLocator('iframe[title="Calendar"]');
  const org = page.frameLocator('iframe[title="Organisation"]');
  await expect(calendar.getByRole('heading', { name: 'Calendar', exact: true })).toBeVisible();
  await expect(org.getByRole('heading', { name: 'Organisation', exact: true })).toBeVisible();
  await expect(page.getByRole('alert')).toHaveCount(0);
  await calendar.getByRole('button', { name: 'Save marker' }).click();
  await expect(calendar.locator('#value')).toHaveText('saved inside widget');
  const blocked = await page.frames().find(frame => new URL(frame.url()).hostname === 'calendar.dev.localhost')!.evaluate(() => {
    try { return parent.document.title; } catch { return 'blocked'; }
  });
  expect(blocked).toBe('blocked');

  await cdp.send('Browser.grantPermissions', { origin: 'https://example.com', permissions: [], browserContextId });
  const status = await page.evaluate(async runtime => {
    try { await fetch(runtime + '/api/widgets', { headers: { Authorization: 'Bearer test-wrong-token' } }); return 'connected'; }
    catch { return 'blocked'; }
  }, runtime);
  expect(status).toBe('blocked');
  await expect(page.getByRole('alert')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Widget ecosystem' })).toBeVisible();
  await page.screenshot({ path: join(process.env.POC_EVIDENCE_DIR ?? 'test-results', 'remote', 'browser-shell.png'), fullPage: true });
});
