import { test, expect } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { spawn, execFileSync, type ChildProcess } from 'node:child_process';
import { join, resolve } from 'node:path';
import { mkdir, writeFile, readFile, rm } from 'node:fs/promises';
import { createHash, randomUUID } from 'node:crypto';

test.use({ actionTimeout: 15_000 });

test('real HTTPS shell installs calculates and uninstalls a container widget', async ({ page }) => {
  test.skip(!process.env.SHELL_INTEGRATED, 'Run separately after publishing/building production assets');
  test.setTimeout(180_000);
  const root = resolve('../../..');
  const id = `myshell-e2e-${randomUUID().replaceAll('-', '')}`;
  const directory = join(root, 'artifacts', id);
  const approved = join(directory, 'approved');
  const release = join(approved, 'calculator');
  const image = `localhost/${id}:test`;
  const podman = join(process.env.LOCALAPPDATA!, 'Programs', 'Podman', 'podman.exe');
  const cli = (...args: string[]) => execFileSync(podman, ['--connection', 'myshell-spike', ...args], { encoding: 'utf8', timeout: 90_000, windowsHide: true });
  let runtime: ChildProcess | undefined;
  let output = '';
  await mkdir(approved, { recursive: true });
  try {
    execFileSync('dotnet', ['publish', join(root, 'src/Calculator/Calculator.Ui/Calculator.csproj'), '-c', 'Release', '-o', join(root, 'artifacts/calculator'), '--disable-build-servers', '-nodeReuse:false'],
      { timeout: 180_000, windowsHide: true, env: { ...process.env, MSBUILDDISABLENODEREUSE: '1' } });
    const declarationPath = join(directory, 'calculator-declaration.json');
    execFileSync('dotnet', [join(root, 'artifacts/calculator/Calculator.dll'), '--export-declaration', declarationPath], { timeout: 60_000, windowsHide: true });
    const declaration = JSON.parse(await readFile(declarationPath, 'utf8'));
    cli('build', '--tag', image, '--file', join(root, 'src/Calculator/Calculator.Ui/Containerfile'), root);
    const port = 17443;
    const origin = `https://shell.dev.localhost:${port}`;
    const token = randomUUID();
    runtime = spawn('dotnet', [join(root, 'src/Runtime/Runtime/bin/Debug/net10.0/Runtime.dll'),
      '--Shell:Origin', origin, '--Shell:Port', String(port), '--Shell:Token', token,
      '--Shell:ApprovedFolder', approved, '--Shell:CacheFolder', join(directory, 'cache'),
      '--Shell:StaticFiles', join(root, 'src/Platform/Shell/dist'), '--Shell:ResourcePrefix', id, '--Shell:Connection', 'myshell-spike'], { cwd: root, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
    runtime.stdout?.on('data', chunk => { output += chunk; });
    runtime.stderr?.on('data', chunk => { output += chunk; });
    let loaded = false;
    for (let attempt = 0; attempt < 80 && !loaded; attempt++) {
      try { await page.goto(`${origin}/#token=${token}`, { timeout: 2000 }); loaded = true; }
      catch { await page.waitForTimeout(250); }
    }
    expect(loaded, output).toBe(true);
    await expect(page.getByText('No widgets installed')).toBeVisible();
    expect(new URL(page.url()).hash).toBe('');
    await mkdir(release);
    cli('save', '--output', join(release, 'image.tar'), image);
    const sha256 = createHash('sha256').update(await readFile(join(release, 'image.tar'))).digest('hex');
    await writeFile(join(release, 'release.json'), JSON.stringify({ ...declaration, image, sha256 }));
    const entry = page.getByRole('navigation').getByRole('button', { name: 'Calculator', exact: true });
    await expect(entry).toBeEnabled({ timeout: 60_000 });
    await entry.click();
    const frame = page.frameLocator('iframe[title="Calculator"]');
    await frame.getByRole('button', { name: '2', exact: true }).click();
    await frame.getByRole('button', { name: '+', exact: true }).click();
    await frame.getByRole('button', { name: '3', exact: true }).click();
    await frame.getByRole('button', { name: '=', exact: true }).click();
    await expect(frame.getByRole('status')).toHaveText('5');
    await expect(frame.getByRole('status')).toBeInViewport({ ratio: 1 });
    await page.getByRole('button', { name: 'Clear calculator', exact: true }).click();
    await expect(frame.getByRole('status')).toHaveText('0');
    await page.getByRole('button', { name: 'Developer tools', exact: true }).click();
    const popupPromise = page.waitForEvent('popup');
    await page.getByRole('button', { name: 'Pop out' }).click();
    const popup = await popupPromise;
    // Runtime resources are named {prefix}-{opaque installation id}; the widget id never appears in them.
    await expect(popup.getByText(new RegExp(`^${id}-i[0-9a-f]{16}$`))).toBeVisible();
    await page.screenshot({ path: join(directory, 'shell.png'), fullPage: true });
    await popup.screenshot({ path: join(directory, 'developer-tools.png'), fullPage: true });
    await popup.getByRole('button', { name: 'Dock' }).click();
    await rm(release, { recursive: true });
    await expect(page.getByText('No widgets installed')).toBeVisible({ timeout: 7000 });
    await expect(entry).toHaveCount(0);
    await expect(page.getByRole('complementary', { name: 'Developer tools' })).toContainText('cleanup complete', { timeout: 15_000 });
    expect(cli('ps', '--all', '--filter', `name=^${id}-i`, '--format', '{{.Names}}').trim()).toBe('');
    expect(cli('images', '--filter', `reference=localhost/${id}-i*:installed`, '--format', '{{.Repository}}:{{.Tag}}').trim()).toBe('');
  } finally {
    runtime?.kill();
    if (runtime && runtime.exitCode === null) await new Promise<void>(resolve => { runtime!.once('exit', () => resolve()); setTimeout(resolve, 5000); });
    // Only this run's resources: its unique prefix scopes the owned containers and image tags.
    const list = (...args: string[]) => { try { return cli(...args).split('\n').map(line => line.trim()).filter(Boolean); } catch { return []; } };
    const leftovers = [
      ...list('ps', '--all', '--filter', `name=^${id}-i`, '--format', '{{.Names}}').map(name => ['rm', '--force', '--ignore', name]),
      ...list('images', '--filter', `reference=localhost/${id}-i*:installed`, '--format', '{{.Repository}}:{{.Tag}}').map(tag => ['rmi', '--ignore', tag]),
      ['rmi', '--ignore', image]];
    for (const args of leftovers) {
      try { cli(...args); } catch { /* Missing owned resources are expected after uninstall. */ }
    }
    await writeFile(join(directory, 'runtime.log'), output);
  }
});
