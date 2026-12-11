import test from 'node:test';
import assert from 'node:assert/strict';
import { chooseLayout, coveredMonitors, setupKey, shouldRequestMonitors, type ScreenInfo } from '../../../src/Platform/Shell/src/spatial/screens.ts';

// A browser window: its page area (viewport), the screen it is mostly on, and where the page area starts on the desktop.
function info(overrides: Partial<ScreenInfo> = {}): ScreenInfo {
  return { viewport: { width: 1920, height: 960 }, screen: { width: 1920, height: 1080 }, viewportLeft: 0, viewportTop: 0, scale: 1, extended: false, monitors: null, ...overrides };
}
const hd = (left: number, primary = false) => ({ left, top: 0, width: 1920, height: 1080, primary, label: `Monitor at ${left}`, scale: 1 });

test('a maximised window on a 16:9 screen is Classic', () => {
  assert.equal(chooseLayout('auto', info()), 'classic');
});

test('an ultrawide in F11 is Spatial; the same ultrawide maximised (not full screen) is Classic', () => {
  const screen = { width: 3440, height: 1440 };
  assert.equal(chooseLayout('auto', info({ screen, viewport: { width: 3440, height: 1440 } })), 'spatial');
  assert.equal(chooseLayout('auto', info({ screen, viewport: { width: 3440, height: 1301 } })), 'classic');
});

test('ultrawide means at least 2.3 times as wide as tall', () => {
  const fullScreen = (width: number, height: number) => info({ screen: { width, height }, viewport: { width, height } });
  assert.equal(chooseLayout('auto', fullScreen(2560, 1080)), 'spatial'); // 2.37
  assert.equal(chooseLayout('auto', fullScreen(5120, 1440)), 'spatial'); // 3.56
  assert.equal(chooseLayout('auto', fullScreen(2300, 1000)), 'spatial'); // exactly 2.3
  assert.equal(chooseLayout('auto', fullScreen(1920, 1080)), 'classic'); // 1.78
  assert.equal(chooseLayout('auto', fullScreen(2560, 1600)), 'classic'); // 1.6
});

test('full screen tolerates a few pixels of rounding', () => {
  assert.equal(chooseLayout('auto', info({ screen: { width: 3440, height: 1440 }, viewport: { width: 3438, height: 1437 } })), 'spatial');
  assert.equal(chooseLayout('auto', info({ screen: { width: 3440, height: 1440 }, viewport: { width: 3440, height: 1430 } })), 'classic');
});

test('without permission, a window about three screens wide is estimated to cover three equal monitors', () => {
  const stretched = info({ viewport: { width: 5744, height: 1000 }, extended: true });
  const monitors = coveredMonitors(stretched);
  assert.equal(monitors.length, 3);
  assert.deepEqual(monitors.map(m => [Math.round(m.left), Math.round(m.right)]), [[0, 1915], [1915, 3829], [3829, 5744]]);
  assert.equal(chooseLayout('auto', stretched), 'spatial');
});

test('a window only partly wider than its screen still counts as one monitor', () => {
  const partly = info({ viewport: { width: 2600, height: 1000 }, extended: true });
  assert.equal(coveredMonitors(partly).length, 1);
  assert.equal(chooseLayout('auto', partly), 'classic');
});

test('AC-4 with exact monitors, a monitor is covered only by at least a quarter of its width and of its height', () => {
  const monitors = [hd(1920), hd(0, true), hd(-1920)];
  // 160 px over the third monitor is less than a quarter of its width.
  const covered = coveredMonitors(info({ viewport: { width: 4000, height: 1000 }, viewportLeft: -1920, extended: true, monitors }));
  assert.deepEqual(covered.map(m => [m.left, m.right, m.label]), [[0, 1920, 'Monitor at -1920'], [1920, 3840, 'Monitor at 0']]);
  // 480 px is exactly a quarter: covered.
  assert.equal(coveredMonitors(info({ viewport: { width: 4320, height: 1000 }, viewportLeft: -1920, extended: true, monitors })).length, 3);
  // Full width but less than a quarter of the height (269 of 1080 px) is not covered.
  const below = [hd(0), { ...hd(0), top: 1080, label: 'Below' }];
  const short = coveredMonitors(info({ viewport: { width: 1920, height: 1349 }, viewportLeft: 0, viewportTop: 0, extended: true, monitors: below }));
  assert.deepEqual(short.map(m => m.label), ['Monitor at 0']);
});

// The owner's home setup, measured 2026-12-10 (Windows physical pixels, scale 1): a laptop below two externals.
const laptop = { left: 0, top: 0, width: 2560, height: 1600, primary: true, label: 'Laptop', scale: 1 };
const leftExternal = { left: -335, top: -1620, width: 2880, height: 1620, primary: false, label: 'External', scale: 1 };
const rightExternal = { left: 2546, top: -1620, width: 2880, height: 1620, primary: false, label: 'External', scale: 1 };
const home = [laptop, leftExternal, rightExternal];
const homeWindow = (left: number, top: number, width: number, height: number) =>
  info({ viewport: { width, height }, viewportLeft: left, viewportTop: top, screen: { width: 2880, height: 1620 }, extended: true, monitors: home });

test('AC-4 home: a window across both externals covers the two externals; the laptop below is ignored', () => {
  const across = homeWindow(-335, -1540, 5761, 1500);
  assert.deepEqual(coveredMonitors(across).map(m => [m.left, m.right]), [[0, 2880], [2881, 5761]]);
  assert.equal(chooseLayout('auto', across), 'spatial');
});

test('AC-4 home: over both externals and part of the laptop, the workspace is the externals row', () => {
  const tall = homeWindow(-335, -1540, 5761, 2400);
  const covered = coveredMonitors(tall);
  assert.deepEqual(covered.map(m => [m.left, m.right]), [[0, 2880], [2881, 5761]]);
  // Each external's visible part, in page coordinates.
  assert.deepEqual(covered.map(m => [m.top, m.bottom]), [[0, 1540], [0, 1540]]);
});

test('AC-4 home: mostly over the laptop and one external, the row is the laptop alone, so Auto shows Classic', () => {
  const mostlyLaptop = homeWindow(0, -600, 2560, 2200);
  assert.deepEqual(coveredMonitors(mostlyLaptop).map(m => m.label), ['Laptop']);
  assert.equal(chooseLayout('auto', mostlyLaptop), 'classic');
});

test('exact monitors of different sizes are used as they are', () => {
  const monitors = [{ left: 0, top: 0, width: 3440, height: 1440, primary: true, label: 'Ultrawide', scale: 1 }, { left: 3440, top: 0, width: 1920, height: 1080, primary: false, label: 'Side', scale: 1 }];
  const covered = coveredMonitors(info({ viewport: { width: 5360, height: 1300 }, viewportLeft: 0, extended: true, monitors }));
  assert.deepEqual(covered.map(m => [m.left, m.right, m.label]), [[0, 3440, 'Ultrawide'], [3440, 5360, 'Side']]);
});

test('the override wins over the screen', () => {
  assert.equal(chooseLayout('spatial', info()), 'spatial');
  assert.equal(chooseLayout('classic', info({ screen: { width: 3440, height: 1440 }, viewport: { width: 3440, height: 1440 } })), 'classic');
});


test('AC-1 a setup is its monitor models, physical sizes and rows: small offsets, listing order and position do not matter', () => {
  const key = setupKey(homeWindow(-335, -1540, 5761, 1500));
  const nudged = [{ ...rightExternal, left: 2560, top: -1600 }, laptop, { ...leftExternal, left: -320 }];
  assert.equal(setupKey(info({ ...homeWindow(0, 0, 100, 100), monitors: nudged })), key);
  // An identical hot desk elsewhere on the desktop.
  const moved = home.map(m => ({ ...m, left: m.left + 5000, top: m.top + 300 }));
  assert.equal(setupKey(info({ ...homeWindow(0, 0, 100, 100), monitors: moved })), key);
});

test('AC-1 display scaling does not change the setup', () => {
  const scaled = home.map(m => m === laptop ? m : { ...m, width: 1920, height: 1080, scale: 1.5 });
  assert.equal(setupKey(info({ ...homeWindow(0, 0, 100, 100), monitors: scaled })), setupKey(homeWindow(0, 0, 100, 100)));
});

test('AC-1 different models, sizes or arrangement are different setups', () => {
  const base = setupKey(homeWindow(0, 0, 100, 100));
  const otherModel = home.map(m => m === rightExternal ? { ...m, label: 'Other' } : m);
  const besideLaptop = [laptop, { ...leftExternal, left: 2560, top: 0 }, { ...rightExternal, left: 5440, top: 0 }];
  const keys = [otherModel, besideLaptop].map(monitors => setupKey(info({ ...homeWindow(0, 0, 100, 100), monitors })));
  assert.equal(new Set([base, ...keys]).size, 3);
});

test('AC-1 without exact monitors, the setup is the current screen\'s physical size and whether the desktop is extended', () => {
  const plain = setupKey(info());
  assert.equal(setupKey(info({ screen: { width: 1280, height: 720 }, scale: 1.5 })), plain);
  assert.notEqual(setupKey(info({ extended: true })), plain);
  assert.notEqual(setupKey(info({ screen: { width: 2560, height: 1440 } })), plain);
});

test('AC-3 exact monitors are requested only while undecided and once the window covers several monitors', () => {
  const stretched = info({ viewport: { width: 3840, height: 1000 }, extended: true });
  assert.equal(shouldRequestMonitors('prompt', stretched), true);
  assert.equal(shouldRequestMonitors('prompt', info({ extended: true })), false);
  assert.equal(shouldRequestMonitors('denied', stretched), false);
  assert.equal(shouldRequestMonitors('granted', stretched), false);
  assert.equal(shouldRequestMonitors('unsupported', stretched), false);
});
