import { test, expect, type Page } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { calculator, localOwner } from './fixtures';

/** A stand-in widget page that saves like People, Leave and Organisation do: its script handles the form's submit event. */
const formPage = `<!doctype html><form><label>Name <input /></label><button type="submit">Save</button></form><p id="saved"></p><script>
  document.querySelector('form').addEventListener('submit', event => {
    event.preventDefault();
    document.getElementById('saved').textContent = 'Saved ' + document.querySelector('input').value;
  });
</script>`;

async function openForm(page: Page, launcher: 'Widgets' | 'Dock') {
  await page.route('**/api/changes', route => route.abort());
  await page.route('**/api/session', route => route.fulfill({ json: localOwner }));
  await page.route('**/api/snapshot', route => route.fulfill({ json: { widgets: [calculator], logs: [], revision: 1, broker: 'none', events: [] } }));
  await page.route('https://calculator.dev.localhost:7443/', route => route.fulfill({ contentType: 'text/html', body: formPage }));
  await page.goto('/');
  await page.getByRole('navigation', { name: launcher }).getByRole('button', { name: 'Calculator', exact: true }).click();
  return page.frameLocator('iframe[title="Calculator"]');
}

test('Save on a widget form works in the Classic layout', async ({ page }) => {
  const frame = await openForm(page, 'Widgets');
  await frame.getByLabel('Name').fill('Robin');
  await frame.getByRole('button', { name: 'Save' }).click();
  await expect(frame.locator('#saved')).toHaveText('Saved Robin');
});

test('Save on a widget form works in a spatial window', async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(Screen.prototype, 'width', { get: () => 3440 });
    Object.defineProperty(Screen.prototype, 'height', { get: () => 1440 });
  });
  await page.setViewportSize({ width: 3440, height: 1440 });
  const frame = await openForm(page, 'Dock');
  await frame.getByLabel('Name').fill('Robin');
  await frame.getByRole('button', { name: 'Save' }).click();
  await expect(frame.locator('#saved')).toHaveText('Saved Robin');
});
