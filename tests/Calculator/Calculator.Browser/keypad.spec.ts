import { test, expect } from '../../../src/Platform/Shell/node_modules/@playwright/test';

// A real loopback stub shell (stub-shell.mjs) on a distinct origin frames the widget served from localhost.
const shellOrigin = 'http://127.0.0.1:5181';
const widget = 'http://localhost:5180';

test('keypad state lives in the page and evaluation uses the stateless service', async ({ page }) => {
  const evaluations: unknown[] = [];
  page.on('request', request => { if (request.url().endsWith('/api/evaluate')) evaluations.push(request.postDataJSON()); });
  await page.goto('/');
  for (const key of ['2', '+', '3', '=']) await page.getByRole('button', { name: key, exact: true }).click();
  await expect(page.getByRole('status')).toHaveText('5');
  expect(evaluations).toEqual([{ left: '2', operator: '+', right: '3' }]);
  for (const key of ['8', '÷', '0', '=']) await page.getByRole('button', { name: key, exact: true }).click();
  await expect(page.getByRole('alert')).toHaveText('Cannot divide by zero');
  await page.getByRole('button', { name: 'C', exact: true }).click();
  await expect(page.getByRole('alert')).toHaveText('');
  await expect(page.getByRole('status')).toHaveText('0');
});

test('two open views keep independent state', async ({ browser }) => {
  const first = await browser.newPage();
  const second = await browser.newPage();
  await first.goto(widget);
  await second.goto(widget);
  await first.getByRole('button', { name: '9', exact: true }).click();
  await expect(first.getByRole('status')).toHaveText('9');
  await expect(second.getByRole('status')).toHaveText('0');
});

async function shellHostingCalculator(page: import('@playwright/test').Page) {
  await page.goto(`${shellOrigin}/`);
  const frame = page.frameLocator('iframe[title="Calculator"]');
  await expect(frame.getByRole('button', { name: '7', exact: true })).toBeEnabled();
  await frame.getByRole('button', { name: '7', exact: true }).click();
  await expect(frame.getByRole('status')).toHaveText('7');
  return frame;
}

function sendFromShell(page: import('@playwright/test').Page, commandId: string, target = widget) {
  return page.evaluate(([id, origin]) => new Promise(resolve => {
    const requestId = crypto.randomUUID();
    const frame = document.querySelector('iframe')!.contentWindow!;
    const timer = setTimeout(() => resolve('no acknowledgement'), 1500);
    window.addEventListener('message', event => {
      if (event.source === frame && event.data?.requestId === requestId) { clearTimeout(timer); resolve(event.data.status); }
    });
    frame.postMessage({ type: 'command', protocolVersion: 1, commandId: id, requestId }, origin);
  }), [commandId, target]);
}

test('the shell Clear command reaches the open view through the bridge and is acknowledged', async ({ page }) => {
  const frame = await shellHostingCalculator(page);
  expect(await sendFromShell(page, 'clear')).toBe('completed');
  await expect(frame.getByRole('status')).toHaveText('0');
});

test('an undeclared bridge command is rejected and changes nothing', async ({ page }) => {
  const frame = await shellHostingCalculator(page);
  expect(await sendFromShell(page, 'delete')).toBe('rejected');
  await expect(frame.getByRole('status')).toHaveText('7');
});
