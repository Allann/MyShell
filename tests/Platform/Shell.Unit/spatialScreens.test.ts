import test from 'node:test';
import assert from 'node:assert/strict';
import { chooseLayout, coveredMonitors, monitorHint, type ScreenInfo } from '../../../src/Platform/Shell/src/spatial/screens.ts';

// A browser window: its page area (viewport), the screen it is mostly on, and where the page area starts on the desktop.
function info(overrides: Partial<ScreenInfo> = {}): ScreenInfo {
  return { viewport: { width: 1920, height: 960 }, screen: { width: 1920, height: 1080 }, viewportLeft: 0, extended: false, monitors: null, ...overrides };
}
const hd = (left: number, primary = false) => ({ left, width: 1920, height: 1080, primary, label: `Monitor at ${left}` });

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
  assert.ok(monitors.every(m => !m.primary));
  assert.equal(chooseLayout('auto', stretched), 'spatial');
});

test('a window only partly wider than its screen still counts as one monitor', () => {
  const partly = info({ viewport: { width: 2600, height: 1000 }, extended: true });
  assert.equal(coveredMonitors(partly).length, 1);
  assert.equal(chooseLayout('auto', partly), 'classic');
});

test('with exact monitors, the covered ones are those overlapping the page area by more than 200 px, left to right', () => {
  const monitors = [hd(1920), hd(0, true), hd(-1920)];
  const covered = coveredMonitors(info({ viewport: { width: 4000, height: 1000 }, viewportLeft: -1920, extended: true, monitors }));
  assert.deepEqual(covered.map(m => [m.left, m.right, m.primary]), [[0, 1920, false], [1920, 3840, true]]);
  // 160 px over the third monitor is not enough to count.
  assert.equal(chooseLayout('auto', info({ viewport: { width: 4000, height: 1000 }, viewportLeft: -1920, extended: true, monitors })), 'spatial');
});

test('exact monitors of different sizes are used as they are', () => {
  const monitors = [{ left: 0, width: 3440, height: 1440, primary: true, label: 'Ultrawide' }, { left: 3440, width: 1920, height: 1080, primary: false, label: 'Side' }];
  const covered = coveredMonitors(info({ viewport: { width: 5360, height: 1300 }, viewportLeft: 0, extended: true, monitors }));
  assert.deepEqual(covered.map(m => [m.left, m.right, m.label]), [[0, 3440, 'Ultrawide'], [3440, 5360, 'Side']]);
});

test('the override wins over the screen', () => {
  assert.equal(chooseLayout('spatial', info()), 'spatial');
  assert.equal(chooseLayout('classic', info({ screen: { width: 3440, height: 1440 }, viewport: { width: 3440, height: 1440 } })), 'classic');
});

test('the hint appears when several monitors exist but the window covers one', () => {
  assert.deepEqual(monitorHint(info({ extended: true })), { count: null });
  assert.deepEqual(monitorHint(info({ extended: true, monitors: [hd(0, true), hd(1920), hd(3840)] })), { count: 3 });
  assert.equal(monitorHint(info()), null);
  assert.equal(monitorHint(info({ viewport: { width: 5744, height: 1000 }, extended: true })), null);
});
