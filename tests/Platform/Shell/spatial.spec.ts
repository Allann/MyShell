import { test, expect, type Locator, type Page } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { calculator, calendars, presentationPage, localOwner } from './fixtures';

type Monitor = { left: number; top?: number; width: number; height: number; label: string; devicePixelRatio?: number };
type ScreenSetup = {
  viewport: { width: number; height: number };
  screen: { width: number; height: number };
  extended?: boolean;
  /** Exact monitors, reported once window-management permission is granted. */
  monitors?: Monitor[];
  permission?: 'granted' | 'prompt' | 'denied';
  /** The answer to Chrome's prompt when the shell requests exact monitors while undecided. */
  answer?: 'grant' | 'deny';
  /** Desktop position of the page area (the faked browser frame has no borders). */
  screenX?: number;
  screenY?: number;
};

const sixteenNine: ScreenSetup = { viewport: { width: 1920, height: 960 }, screen: { width: 1920, height: 1080 } };
const ultrawideF11: ScreenSetup = { viewport: { width: 3440, height: 1440 }, screen: { width: 3440, height: 1440 } };
const tripleStretched: ScreenSetup = { viewport: { width: 5744, height: 1000 }, screen: { width: 1920, height: 1080 }, extended: true };

/**
 * Fakes the screen information the shell reads, the runtime API and the widget pages, then opens the shell. The page's
 * window.__screen holds the faked window position, monitors and the count of permission requests, for tests to change.
 */
async function openShell(page: Page, setup: ScreenSetup, widgets: object[] = [calendars, calculator]) {
  await page.setViewportSize(setup.viewport);
  await page.addInitScript(fake => {
    const define = (target: object, name: string, get: () => unknown) => Object.defineProperty(target, name, { configurable: true, get });
    const state = { screenX: fake.screenX ?? 0, screenY: fake.screenY ?? 0, requests: 0, monitors: fake.monitors ?? [] };
    (window as unknown as { __screen: typeof state }).__screen = state;
    define(Screen.prototype, 'width', () => fake.screen.width);
    define(Screen.prototype, 'height', () => fake.screen.height);
    define(Screen.prototype, 'availWidth', () => fake.screen.width);
    define(Screen.prototype, 'availHeight', () => fake.screen.height);
    define(Screen.prototype, 'isExtended', () => fake.extended ?? false);
    define(window, 'screenX', () => state.screenX);
    define(window, 'screenY', () => state.screenY);
    define(window, 'outerWidth', () => window.innerWidth);
    define(window, 'outerHeight', () => window.innerHeight);
    const permission = Object.assign(new EventTarget(), { name: 'window-management', state: fake.permission ?? 'prompt', onchange: null });
    const query = navigator.permissions.query.bind(navigator.permissions);
    navigator.permissions.query = (descriptor: PermissionDescriptor) =>
      (descriptor.name as string) === 'window-management' ? Promise.resolve(permission as unknown as PermissionStatus) : query(descriptor);
    const details = new EventTarget();
    define(details, 'screens', () => state.monitors.map(m => ({ ...m, top: m.top ?? 0, isPrimary: false, availLeft: m.left, availTop: m.top ?? 0, availWidth: m.width, availHeight: m.height, devicePixelRatio: m.devicePixelRatio ?? 1 })));
    (window as unknown as { __details: EventTarget }).__details = details;
    (window as unknown as { getScreenDetails: () => Promise<unknown> }).getScreenDetails = async () => {
      if (permission.state === 'prompt') {
        state.requests++;
        permission.state = fake.answer === 'deny' ? 'denied' : 'granted';
        permission.dispatchEvent(new Event('change'));
      }
      if (permission.state === 'denied') throw new DOMException('Permission denied', 'NotAllowedError');
      return details;
    };
  }, setup);
  let current = widgets;
  await page.route('**/api/changes', route => route.abort());
  await page.route('**/api/session', route => route.fulfill({ json: localOwner }));
  await page.route('**/api/snapshot', route => route.fulfill({ json: { widgets: current, logs: [], revision: Date.now(), broker: 'none', events: [] } }));
  await page.route('https://calendars.dev.localhost:7443/**', route => route.fulfill({ contentType: 'text/html', body: presentationPage('acknowledge') }));
  await page.route('https://calculator.dev.localhost:7443/**', route => route.fulfill({ contentType: 'text/html', body: presentationPage('acknowledge') }));
  await page.goto('/');
  return { setWidgets: (next: object[]) => { current = next; } };
}

const spatial = (page: Page) => page.getByRole('main', { name: 'Spatial workspace' });
const classicNavigation = (page: Page) => page.getByRole('navigation', { name: 'Widgets' });
const requests = (page: Page) => page.evaluate(() => (window as unknown as { __screen: { requests: number } }).__screen.requests);

test('AC-1 a maximised window on a 16:9 screen shows the current (Classic) layout', async ({ page }) => {
  await openShell(page, sixteenNine);
  await expect(classicNavigation(page)).toBeVisible();
  await expect(spatial(page)).toHaveCount(0);
});

test('AC-1 an ultrawide in F11 shows the spatial layout, and leaving F11 returns to Classic', async ({ page }) => {
  await openShell(page, ultrawideF11);
  await expect(spatial(page)).toBeVisible();
  await expect(classicNavigation(page)).toHaveCount(0);
  await page.setViewportSize({ width: 3440, height: 1301 });
  await expect(classicNavigation(page)).toBeVisible();
  await expect(spatial(page)).toHaveCount(0);
});

test('AC-1 a window stretched across three monitors shows the spatial layout', async ({ page }) => {
  await openShell(page, tripleStretched);
  await expect(spatial(page)).toBeVisible();
});

/** Two 1920×1080 monitors side by side; the page area starts 400 px into the left one, so it is mostly on the right. */
const dual = (permission: ScreenSetup['permission'], answer?: ScreenSetup['answer']): ScreenSetup => ({
  viewport: { width: 3840, height: 1000 }, screen: { width: 1920, height: 1080 }, extended: true, permission, answer, screenX: 400,
  monitors: [{ left: 0, width: 1920, height: 1080, label: 'Left' }, { left: 1920, width: 1920, height: 1080, label: 'Right' }],
});
/** In page coordinates, the right monitor starts at 1520; the estimate puts the work area on the left half. */
const rightMonitor = 1520;

// Ultrawide F11 zones: work area 860–2580, side bands from the icon strips (~155 px) to the work area, menu bar 44, dock 1336.
const work = { left: 860, right: 2580, top: 44, bottom: 1336 };
const band = { left: 3440 * 0.045, right: 860 };

const windowOf = (page: Page, title: string) => page.getByRole('region', { name: `${title} window`, exact: true, includeHidden: true });
const menuBar = (page: Page) => page.getByRole('toolbar', { name: 'Menu bar' });
const dock = (page: Page) => page.getByRole('navigation', { name: 'Dock' });
const layoutSetting = (page: Page) => page.getByRole('combobox', { name: 'Layout' });

/** On-screen bounds once any scale animation has finished. */
async function box(locator: Locator) {
  let previous = '';
  for (let attempt = 0; attempt < 20; attempt++) {
    const bounds = await locator.boundingBox();
    if (!bounds) throw new Error('not visible');
    const current = JSON.stringify(bounds);
    if (current === previous) return bounds;
    previous = current;
    await locator.page().waitForTimeout(60);
  }
  throw new Error('bounds never settled');
}

/** Presses on a window's title and moves the pointer to a point, in steps. */
async function dragTitle(page: Page, title: string, to: { x: number; y: number }, steps = 15) {
  const heading = await box(windowOf(page, title).getByRole('heading', { name: title, exact: true }));
  await page.mouse.move(heading.x + 10, heading.y + heading.height / 2);
  await page.mouse.down();
  await page.mouse.move(to.x, to.y, { steps });
  await page.mouse.up();
}

async function dragFrom(page: Page, locator: Locator, by: { x: number; y: number }) {
  const start = await box(locator);
  const x = start.x + start.width / 2, y = start.y + start.height / 2;
  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.mouse.move(x + by.x, y + by.y, { steps: 10 });
  await page.mouse.up();
}

/**
 * The ultrawide in F11 with views opened as a user opens them: Calendars from the dock into the centre, Jurisdictions
 * from the dock's view list into the left band, and Calculator (when installed) from the dock into the right band.
 */
async function openUltrawide(page: Page, widgets: object[] = [calendars, calculator]) {
  const shell = await openShell(page, ultrawideF11, widgets);
  await dock(page).getByRole('button', { name: 'Calendars' }).click();
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'centre');
  await dock(page).getByRole('button', { name: 'Calendars' }).click({ button: 'right' });
  await page.getByRole('menu', { name: 'Calendars views' }).getByRole('menuitem', { name: /Jurisdictions/ }).click();
  await dragTitle(page, 'Jurisdictions', { x: (band.left + band.right) / 2, y: 300 });
  await expect(windowOf(page, 'Jurisdictions')).toHaveAttribute('data-state', 'left side');
  if (widgets.includes(calculator)) {
    await dock(page).getByRole('button', { name: 'Calculator' }).click();
    await dragTitle(page, 'Calculator', { x: (work.right + 3440 - band.left) / 2, y: 300 });
    await expect(windowOf(page, 'Calculator')).toHaveAttribute('data-state', 'right side');
  }
  await windowOf(page, 'Calendars').getByRole('heading').click();
  await expect(page.frameLocator('iframe[title="Calendars"]').locator('#count')).toHaveText('0');
  return shell;
}

test('AC-2 the layout setting overrides the screen rules and is remembered', async ({ page }) => {
  await openShell(page, ultrawideF11);
  await expect(spatial(page)).toBeVisible();
  await layoutSetting(page).selectOption('Classic');
  await expect(classicNavigation(page)).toBeVisible();
  await page.reload();
  await expect(classicNavigation(page)).toBeVisible();
  await expect(layoutSetting(page)).toHaveValue('classic');
  await layoutSetting(page).selectOption('Auto');
  await expect(spatial(page)).toBeVisible();
});

test('AC-2 Spatial applies on an ordinary screen', async ({ page }) => {
  await openShell(page, sixteenNine);
  await layoutSetting(page).selectOption('Spatial');
  await expect(spatial(page)).toBeVisible();
});

test('AC-3 switching to Classic opens the focused view there, and the arrangement is kept', async ({ page }) => {
  await openUltrawide(page);
  await windowOf(page, 'Jurisdictions').getByRole('heading').dblclick();
  await expect(windowOf(page, 'Jurisdictions')).toHaveAttribute('data-state', 'centre');
  await layoutSetting(page).selectOption('Classic');
  await expect(page.locator('iframe[title="Jurisdictions"]')).toBeVisible();
  await layoutSetting(page).selectOption('Spatial');
  await expect(windowOf(page, 'Jurisdictions')).toHaveAttribute('data-state', 'centre');
});

test('AC-6 spanning three monitors makes the middle one the work area, with bezels drawn', async ({ page }) => {
  await openShell(page, tripleStretched);
  for (const label of ['Monitor 1', 'Monitor 2', 'Monitor 3']) await expect(spatial(page).getByText(label, { exact: true })).toBeVisible();
  await expect(spatial(page).locator('.sw-bezel')).toHaveCount(2);
  const bar = await box(menuBar(page));
  expect(bar.x).toBeGreaterThan(5744 / 3 - 1);
  expect(bar.x + bar.width).toBeLessThan(5744 * 2 / 3 + 1);
});

test('AC-6 a side with no monitor gets no band', async ({ page }) => {
  await openShell(page, dual('granted'));
  await expect.poll(async () => (await box(menuBar(page))).x).toBeGreaterThanOrEqual(rightMonitor);
  await expect(spatial(page).locator('.sw-band-right')).toHaveCount(0);
  await expect(spatial(page).locator('.sw-band-left')).toHaveCount(1);
  // The page area runs 400 px past the right monitor: no icon strip is drawn there, and the left one starts on screen.
  await expect(spatial(page).locator('.sw-icons-right')).toHaveCount(0);
  expect((await box(spatial(page).locator('.sw-icons-left'))).x).toBeGreaterThanOrEqual(0);
});

test('AC-8 dragging into a side band shrinks logarithmically, and the side window stays live', async ({ page }) => {
  await openUltrawide(page);
  const middle = band.left + (band.right - band.left) / 2;
  await dragTitle(page, 'Calendars', { x: middle, y: 400 });
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'left side');
  const width = (await box(windowOf(page, 'Calendars'))).width;
  expect(width).toBeGreaterThan(297 - 8);
  expect(width).toBeLessThan(297 + 8);
  await windowOf(page, 'Calendars').getByRole('heading').click();
  await menuBar(page).getByRole('button', { name: 'Refresh calendars' }).click();
  await expect(page.frameLocator('iframe[title="Calendars"]').locator('#count')).toHaveText('1');
});

test('AC-8 a drop is nudged back inside the work area rather than straddling its edge', async ({ page }) => {
  await openUltrawide(page);
  await dragTitle(page, 'Calendars', { x: work.right - 20, y: 300 });
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'centre');
  const dropped = await box(windowOf(page, 'Calendars'));
  expect(dropped.x).toBeGreaterThanOrEqual(work.left);
  expect(dropped.x + dropped.width).toBeLessThanOrEqual(work.right);
});

test('AC-9 an edge icon keeps its page, restores on click, and grows from thumbnail size when dragged out', async ({ page }) => {
  await openUltrawide(page);
  const before = await box(windowOf(page, 'Calendars'));
  await dragTitle(page, 'Calendars', { x: 50, y: 400 });
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'left edge icon');
  const icon = spatial(page).getByRole('button', { name: 'Calendars edge icon' });
  await expect(icon).toBeVisible();
  await expect(page.locator('iframe[title="Calendars"]')).toHaveCount(1);
  await icon.click();
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'centre');
  const after = await box(windowOf(page, 'Calendars'));
  expect(Math.round(after.x)).toBe(Math.round(before.x));

  await dragTitle(page, 'Calendars', { x: 50, y: 400 });
  await expect(icon).toBeVisible();
  // Record the window's widest on-screen size during the drag out; it must never flash full size.
  await page.evaluate(() => {
    const record = window as unknown as { widest: number; stop: boolean };
    record.widest = 0; record.stop = false;
    const tick = () => {
      const element = document.querySelector('[aria-label="Calendars window"]') as HTMLElement;
      if (getComputedStyle(element).visibility !== 'hidden') record.widest = Math.max(record.widest, element.getBoundingClientRect().width);
      if (!record.stop) requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
  });
  const start = await box(icon);
  await page.mouse.move(start.x + start.width / 2, start.y + start.height / 2);
  await page.mouse.down();
  await page.mouse.move(300, 400, { steps: 10 });
  await page.waitForTimeout(300);
  const widest = await page.evaluate(() => { const record = window as unknown as { widest: number; stop: boolean }; record.stop = true; return record.widest; });
  await page.mouse.up();
  expect(widest).toBeGreaterThan(0);
  expect(widest).toBeLessThan(260);
});

test('AC-10 shaking sends the other work-area windows to the sides, leaving minimised ones', async ({ page }) => {
  await openUltrawide(page);
  await windowOf(page, 'Calculator').getByRole('heading').dblclick();
  await expect(windowOf(page, 'Calculator')).toHaveAttribute('data-state', 'centre');
  await dragTitle(page, 'Calculator', { x: 1900, y: 700 });
  await windowOf(page, 'Jurisdictions').getByRole('heading').dblclick();
  await windowOf(page, 'Jurisdictions').getByRole('button', { name: 'Minimise Jurisdictions' }).click();
  await expect(windowOf(page, 'Jurisdictions')).toHaveAttribute('data-state', 'minimised');
  await windowOf(page, 'Calendars').getByRole('heading').click();
  const heading = await box(windowOf(page, 'Calendars').getByRole('heading'));
  const x = heading.x + 10, y = heading.y + heading.height / 2;
  await page.mouse.move(x, y);
  await page.mouse.down();
  for (let i = 0; i < 4; i++) { await page.mouse.move(x + 90, y, { steps: 2 }); await page.mouse.move(x - 90, y, { steps: 2 }); }
  await page.mouse.up();
  await expect(windowOf(page, 'Calculator')).toHaveAttribute('data-state', /side$/);
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'centre');
  await expect(windowOf(page, 'Jurisdictions')).toHaveAttribute('data-state', 'minimised');
});

test('AC-11 work-area windows resize from edges and corners within limits, and sizes are remembered', async ({ page }) => {
  await openUltrawide(page);
  const calendarsWindow = windowOf(page, 'Calendars');
  const corner = calendarsWindow.locator('[data-handle="se"]');
  await expect(corner).toHaveCSS('cursor', 'nwse-resize');
  await dragFrom(page, corner, { x: 100, y: 50 });
  let size = await box(calendarsWindow);
  expect(Math.round(size.width)).toBe(1020);
  expect(Math.round(size.height)).toBe(690);
  await dragFrom(page, calendarsWindow.locator('[data-handle="w"]'), { x: -1500, y: 0 });
  expect(Math.round((await box(calendarsWindow)).x)).toBe(work.left);
  await dragFrom(page, corner, { x: -3000, y: -3000 });
  size = await box(calendarsWindow);
  expect(Math.round(size.width)).toBe(360);
  expect(Math.round(size.height)).toBe(240);
  await page.reload();
  await expect(calendarsWindow).toHaveAttribute('data-state', 'centre');
  size = await box(calendarsWindow);
  expect(Math.round(size.width)).toBe(360);
});

test('AC-12 maximise fills the work area and restores; title double-clicks maximise or bring to centre', async ({ page }) => {
  await openUltrawide(page);
  const calendarsWindow = windowOf(page, 'Calendars');
  const before = await box(calendarsWindow);
  await calendarsWindow.getByRole('button', { name: 'Maximise Calendars' }).click();
  let bounds = await box(calendarsWindow);
  expect([bounds.x, bounds.y, bounds.width, bounds.height].map(Math.round)).toEqual([work.left, work.top, work.right - work.left, work.bottom - work.top]);
  await calendarsWindow.getByRole('button', { name: 'Restore Calendars' }).click();
  bounds = await box(calendarsWindow);
  expect([bounds.x, bounds.width].map(Math.round)).toEqual([before.x, before.width].map(Math.round));
  await calendarsWindow.getByRole('heading').dblclick();
  expect(Math.round((await box(calendarsWindow)).width)).toBe(work.right - work.left);
  await page.reload();
  await expect(calendarsWindow.getByRole('button', { name: 'Restore Calendars' })).toBeVisible();
  await dragTitle(page, 'Calendars', { x: 1700, y: 500 });
  expect(Math.round((await box(calendarsWindow)).width)).toBe(920);
  await windowOf(page, 'Jurisdictions').getByRole('heading').dblclick();
  await expect(windowOf(page, 'Jurisdictions')).toHaveAttribute('data-state', 'centre');
});

test('AC-13 minimise hides into the dock with the page loaded; a dock click restores it in place', async ({ page }) => {
  await openUltrawide(page);
  const calculatorWindow = windowOf(page, 'Calculator');
  await calculatorWindow.getByRole('heading').dblclick();
  await expect(calculatorWindow).toHaveAttribute('data-state', 'centre');
  const buttons = calculatorWindow.getByRole('button');
  expect(await buttons.evaluateAll(all => all.map(button => button.getAttribute('aria-label')))).toEqual(['Minimise Calculator', 'Maximise Calculator', 'Close Calculator']);
  const before = await box(calculatorWindow);
  await calculatorWindow.getByRole('button', { name: 'Minimise Calculator' }).click();
  await expect(calculatorWindow).toHaveAttribute('data-state', 'minimised');
  await expect(calculatorWindow).toBeHidden();
  await expect(page.locator('iframe[title="Calculator"]')).toHaveCount(1);
  await dock(page).getByRole('button', { name: 'Calculator' }).click();
  await expect(calculatorWindow).toHaveAttribute('data-state', 'centre');
  const after = await box(calculatorWindow);
  expect([after.x, after.y, after.width].map(Math.round)).toEqual([before.x, before.y, before.width].map(Math.round));
});

test('AC-14 the menu bar spans the work area and runs the focused window\'s commands', async ({ page }) => {
  await openUltrawide(page);
  const bar = await box(menuBar(page));
  expect(Math.round(bar.x)).toBeGreaterThanOrEqual(work.left);
  expect(Math.round(bar.x + bar.width)).toBeLessThanOrEqual(work.right);
  await windowOf(page, 'Calendars').getByRole('heading').click();
  await expect(menuBar(page).getByText('Calendars', { exact: true })).toBeVisible();
  const load = menuBar(page).getByRole('button', { name: 'Load sample data' });
  await expect(load).toHaveCount(0);
  await menuBar(page).getByRole('button', { name: 'Refresh calendars' }).click();
  await expect(page.frameLocator('iframe[title="Calendars"]').locator('#count')).toHaveText('1');
  await expect(page.getByRole('alert')).toHaveCount(0);
  await menuBar(page).getByRole('button', { name: 'Developer tools' }).click();
  await load.click();
  await expect(page.frameLocator('iframe[title="Calendars"]').locator('#count')).toHaveText('2');
  await windowOf(page, 'Jurisdictions').getByRole('heading').click();
  await expect(menuBar(page).getByRole('button', { name: 'Refresh jurisdictions' })).toBeVisible();
  await expect(menuBar(page).getByRole('button', { name: 'Refresh calendars' })).toHaveCount(0);
});

test('AC-15 the dock has one icon per widget, opens closed views, and lists views with their state', async ({ page }) => {
  await openUltrawide(page);
  const calendarsIcon = dock(page).getByRole('button', { name: 'Calendars' });
  await expect(dock(page).getByRole('button')).toHaveCount(2);
  await expect(calendarsIcon).toContainText('2');
  await windowOf(page, 'Calculator').getByRole('button', { name: 'Close Calculator' }).click();
  await expect(windowOf(page, 'Calculator')).toHaveCount(0);
  await expect(dock(page).getByRole('button', { name: 'Calculator' })).toHaveAttribute('data-running', 'false');
  await dock(page).getByRole('button', { name: 'Calculator' }).click();
  await expect(windowOf(page, 'Calculator')).toHaveAttribute('data-state', 'right side');
  await calendarsIcon.click({ button: 'right' });
  const list = page.getByRole('menu', { name: 'Calendars views' });
  await expect(list.getByRole('menuitem', { name: /Calendars.*centre/ })).toBeVisible();
  await list.getByRole('menuitem', { name: /Jurisdictions.*side/ }).click();
  await expect(windowOf(page, 'Jurisdictions')).toHaveAttribute('data-state', 'centre');
  await expect(list).toHaveCount(0);
});

test('AC-15 dock icons shrink to fit instead of scrolling', async ({ page }) => {
  const many = Array.from({ length: 40 }, (_, index) => ({ ...calculator, id: `calc-${index}`, title: `Calculator ${index}`,
    manifest: { ...calculator.manifest, id: `calc-${index}`, title: `Calculator ${index}` } }));
  await openShell(page, ultrawideF11, [calendars, ...many]);
  await expect(dock(page).getByRole('button')).toHaveCount(41);
  const overflow = await dock(page).evaluate(element => element.scrollWidth - element.clientWidth);
  expect(overflow).toBeLessThanOrEqual(0);
});

test('AC-16 the arrangement survives a reload and is refitted when the zones change', async ({ page }) => {
  await openUltrawide(page);
  await dragTitle(page, 'Calendars', { x: 1600, y: 500 });
  const moved = await box(windowOf(page, 'Calendars'));
  await windowOf(page, 'Calculator').getByRole('button', { name: 'Close Calculator' }).click();
  await page.reload();
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'centre');
  const reloaded = await box(windowOf(page, 'Calendars'));
  expect([reloaded.x, reloaded.y].map(Math.round)).toEqual([moved.x, moved.y].map(Math.round));
  await expect(windowOf(page, 'Calculator')).toHaveCount(0);
  await layoutSetting(page).selectOption('Spatial');
  await page.setViewportSize({ width: 2400, height: 1000 });
  await expect.poll(async () => { const b = await box(windowOf(page, 'Calendars')); return b.x >= 600 && b.x + b.width <= 1800; }).toBe(true);
  await expect(windowOf(page, 'Jurisdictions')).toHaveAttribute('data-state', /side$/);
});

test('AC-17 an unavailable widget shows Unavailable in place and recovers; a removed one disappears', async ({ page }) => {
  const shell = await openUltrawide(page);
  shell.setWidgets([{ ...calendars, state: 'unavailable' }, calculator]);
  await expect(windowOf(page, 'Calendars').getByRole('heading', { name: 'Unavailable' })).toBeVisible({ timeout: 8000 });
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'centre');
  shell.setWidgets([calendars, calculator]);
  await expect(page.locator('iframe[title="Calendars"]')).toBeVisible({ timeout: 8000 });
  shell.setWidgets([calculator]);
  await expect(windowOf(page, 'Calendars')).toHaveCount(0, { timeout: 8000 });
  await expect(dock(page).getByRole('button', { name: 'Calendars' })).toHaveCount(0);
});

test('AC-18 developer tools and inspection markers work in the spatial layout', async ({ page }) => {
  await openUltrawide(page);
  await windowOf(page, 'Calendars').getByRole('heading').click();
  await menuBar(page).getByRole('button', { name: 'Developer tools' }).click();
  await expect(page.getByRole('complementary', { name: 'Developer tools' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Inspect calendars/calendars view' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Inspect calendars/refresh command' })).toBeVisible();
  const popupEvent = page.waitForEvent('popup');
  await page.getByRole('button', { name: 'Pop out' }).click();
  const popup = await popupEvent;
  await expect(popup.getByRole('complementary', { name: 'Developer tools' })).toBeVisible();
  await popup.close();
  await expect(page.getByRole('button', { name: 'Inspect calendars/calendars view' })).toHaveCount(0);
});

// Display setups (docs/features/display-setups.md).

test('Setups AC-2 there is no Detect monitors exactly command, and Classic shows no stretch hint', async ({ page }) => {
  await openShell(page, { ...sixteenNine, extended: true });
  await expect(classicNavigation(page)).toBeVisible();
  await expect(page.getByRole('status')).toHaveCount(0);
  await layoutSetting(page).selectOption('Spatial');
  await expect(menuBar(page)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Detect monitors exactly' })).toHaveCount(0);
});

test('Setups AC-3 the next press inside the shell requests exact monitors once the window covers several', async ({ page }) => {
  await openShell(page, dual('prompt'));
  await expect(menuBar(page)).toBeVisible();
  expect((await box(menuBar(page))).x).toBeLessThan(100);
  expect(await requests(page)).toBe(0);
  await dock(page).getByRole('button', { name: 'Calendars' }).click();
  await expect.poll(() => requests(page)).toBe(1);
  await expect.poll(async () => (await box(menuBar(page))).x).toBeGreaterThanOrEqual(rightMonitor);
});

test('Setups AC-3 a blocked request keeps the estimate and is not repeated', async ({ page }) => {
  await openShell(page, dual('prompt', 'deny'));
  await dock(page).getByRole('button', { name: 'Calendars' }).click();
  await expect.poll(() => requests(page)).toBe(1);
  await dock(page).getByRole('button', { name: 'Calculator' }).click();
  await page.waitForTimeout(700);
  expect(await requests(page)).toBe(1);
  expect((await box(menuBar(page))).x).toBeLessThan(100);
});

test('Setups AC-3 with the window on one monitor, no press requests exact monitors', async ({ page }) => {
  await openShell(page, { ...sixteenNine, extended: true, monitors: dual('prompt').monitors });
  await page.getByRole('heading', { name: 'Your workspace' }).click();
  await layoutSetting(page).selectOption('Spatial');
  await dock(page).getByRole('button', { name: 'Calendars' }).click();
  await page.waitForTimeout(700);
  expect(await requests(page)).toBe(0);
});

test('Setups AC-3 and AC-5 an already granted permission is used without a press; the work area is the monitor the window is mostly on', async ({ page }) => {
  await openShell(page, dual('granted'));
  await expect.poll(async () => (await box(menuBar(page))).x).toBeGreaterThanOrEqual(rightMonitor);
  expect(await requests(page)).toBe(0);
});

// The owner's home setup (2026-12-10): two 2880×1620 externals side by side above a 2560×1600 laptop.
const home = [
  { left: 0, top: 0, width: 2560, height: 1600, label: 'Laptop' },
  { left: -335, top: -1620, width: 2880, height: 1620, label: 'External' },
  { left: 2546, top: -1620, width: 2880, height: 1620, label: 'External' },
];
const homeWindow = (screenX: number, screenY: number, width: number, height: number): ScreenSetup =>
  ({ viewport: { width, height }, screen: { width: 2880, height: 1620 }, extended: true, permission: 'granted', monitors: home, screenX, screenY });

test('Setups AC-4 home: a window across both externals is Spatial on the two externals, with the laptop ignored', async ({ page }) => {
  await openShell(page, homeWindow(-335, -1540, 5761, 1500));
  await expect(spatial(page).locator('.sw-bezel')).toHaveCount(1);
  await expect(spatial(page).getByText('External', { exact: true })).toHaveCount(2);
  await expect(spatial(page).getByText('Laptop', { exact: true })).toHaveCount(0);
  const bar = await box(menuBar(page));
  expect(bar.x + bar.width).toBeLessThanOrEqual(2880);
});

test('Setups AC-4 home: a window mostly over the laptop and one external shows Classic', async ({ page }) => {
  await openShell(page, homeWindow(0, -600, 2560, 2200));
  await expect(classicNavigation(page)).toBeVisible();
});

test('Setups AC-7 moving the window without an event changes nothing; the next event applies after it settles', async ({ page }) => {
  await openShell(page, dual('granted'));
  await expect.poll(async () => (await box(menuBar(page))).x).toBeGreaterThanOrEqual(rightMonitor);
  // Now mostly on the left monitor.
  await page.evaluate(() => { (window as unknown as { __screen: { screenX: number } }).__screen.screenX = -400; });
  await page.waitForTimeout(1500);
  expect((await box(menuBar(page))).x).toBeGreaterThanOrEqual(rightMonitor);
  await page.evaluate(() => window.dispatchEvent(new Event('resize')));
  await page.waitForTimeout(150);
  expect((await box(menuBar(page))).x).toBeGreaterThanOrEqual(rightMonitor);
  await expect.poll(async () => (await box(menuBar(page))).x).toBeLessThan(1000);
});

test('Setups AC-9 views without a saved place start closed with no page loaded; the dock opens one in the centre', async ({ page }) => {
  await openShell(page, ultrawideF11);
  await expect(dock(page).getByRole('button')).toHaveCount(2);
  await expect(page.locator('iframe')).toHaveCount(0);
  await expect(page.getByRole('region', { name: / window$/ })).toHaveCount(0);
  await dock(page).getByRole('button', { name: 'Calculator' }).click();
  await expect(windowOf(page, 'Calculator')).toHaveAttribute('data-state', 'centre');
  await expect(page.locator('iframe')).toHaveCount(1);
});

test('Setups AC-9 a newly installed widget opens no windows', async ({ page }) => {
  const shell = await openUltrawide(page, [calendars]);
  shell.setWidgets([calendars, calculator]);
  await expect(dock(page).getByRole('button', { name: 'Calculator' })).toHaveCount(1, { timeout: 8000 });
  await expect(windowOf(page, 'Calculator')).toHaveCount(0);
  await expect(page.locator('iframe[title="Calculator"]')).toHaveCount(0);
});

test('Setups AC-10 a widget that returns brings its windows back at the same place, size and scale', async ({ page }) => {
  const shell = await openUltrawide(page);
  await dragTitle(page, 'Jurisdictions', { x: band.left + 30, y: 500 });
  const before = await box(windowOf(page, 'Jurisdictions'));
  expect(before.width).toBeLessThan(920 / 3);
  shell.setWidgets([calculator]);
  await expect(windowOf(page, 'Jurisdictions')).toHaveCount(0, { timeout: 8000 });
  shell.setWidgets([calendars, calculator]);
  await expect(windowOf(page, 'Jurisdictions')).toHaveAttribute('data-state', 'left side', { timeout: 8000 });
  const after = await box(windowOf(page, 'Jurisdictions'));
  expect([after.x, after.y, after.width].map(Math.round)).toEqual([before.x, before.y, before.width].map(Math.round));
});

test('Setups AC-11 a closed view stays closed when its widget returns; the dock reopens it at its saved place', async ({ page }) => {
  const shell = await openUltrawide(page);
  const before = await box(windowOf(page, 'Calculator'));
  await windowOf(page, 'Calculator').getByRole('button', { name: 'Close Calculator' }).click();
  shell.setWidgets([calendars]);
  await expect(dock(page).getByRole('button', { name: 'Calculator' })).toHaveCount(0, { timeout: 8000 });
  shell.setWidgets([calendars, calculator]);
  await expect(dock(page).getByRole('button', { name: 'Calculator' })).toHaveCount(1, { timeout: 8000 });
  await expect(windowOf(page, 'Calculator')).toHaveCount(0);
  await expect(page.locator('iframe[title="Calculator"]')).toHaveCount(0);
  await dock(page).getByRole('button', { name: 'Calculator' }).click();
  await expect(windowOf(page, 'Calculator')).toHaveAttribute('data-state', 'right side');
  const after = await box(windowOf(page, 'Calculator'));
  expect([after.x, after.y, after.width].map(Math.round)).toEqual([before.x, before.y, before.width].map(Math.round));
});

test('Setups AC-1 each display setup keeps its own windows, and returning to a setup restores them', async ({ page }) => {
  await openShell(page, dual('granted'));
  await dock(page).getByRole('button', { name: 'Calendars' }).click();
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'centre');
  const relabel = (from: string, to: string) => page.evaluate(([a, b]) => {
    const fake = window as unknown as { __screen: { monitors: { label: string }[] }; __details: EventTarget };
    fake.__screen.monitors = fake.__screen.monitors.map(m => ({ ...m, label: m.label.replace(a, b) }));
    fake.__details.dispatchEvent(new Event('screenschange'));
  }, [from, to]);
  await relabel('Left', 'Work');
  await expect(windowOf(page, 'Calendars')).toHaveCount(0);
  await relabel('Work', 'Left');
  await expect(windowOf(page, 'Calendars')).toHaveAttribute('data-state', 'centre');
});

test('Setups AC-13 the spatial layout uses Classic\'s theme', async ({ page }) => {
  await openShell(page, sixteenNine);
  const look = (root: string, button: string) => page.evaluate(([rootSelector, buttonSelector]) => {
    const style = (selector: string) => getComputedStyle(document.querySelector(selector)!);
    const r = style(rootSelector), b = style(buttonSelector);
    return { background: r.backgroundColor, text: r.color, button: [b.backgroundColor, b.color, b.borderColor] };
  }, [root, button]);
  const classic = await look('main', 'header button[aria-pressed]');
  const classicPage = await page.evaluate(() => getComputedStyle(document.documentElement).backgroundColor);
  await layoutSetting(page).selectOption('Spatial');
  await expect(menuBar(page)).toBeVisible();
  const spatialLook = await look('main.spatial', '.sw-menubar button[aria-pressed]');
  expect(spatialLook).toEqual({ ...classic, background: classicPage });
});

test('Setups AC-14 an arrangement saved before display setups is used by the first setup', async ({ page }) => {
  await page.addInitScript(() => {
    if (sessionStorage.getItem('seeded')) return;
    sessionStorage.setItem('seeded', 'yes');
    const window = { x: 1000, y: 200, w: 920, h: 640, tier: 'focus', side: 'left', scale: 1, z: 1, restore: { x: 1000, y: 200 }, maximised: null, minimised: null, closed: false };
    localStorage.setItem('shell-spatial-arrangement', JSON.stringify({ counter: 1, windows: { 'calculator/main': window } }));
  });
  await openShell(page, ultrawideF11);
  await expect(windowOf(page, 'Calculator')).toHaveAttribute('data-state', 'centre');
  expect(Math.round((await box(windowOf(page, 'Calculator'))).x)).toBe(1000);
});
