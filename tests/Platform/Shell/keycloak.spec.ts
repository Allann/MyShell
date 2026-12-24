import { test, expect, type CDPSession, type Page } from '../../../src/Platform/Shell/node_modules/@playwright/test';
import { spawn, execFileSync, type ChildProcess } from 'node:child_process';
import { createHash, randomUUID } from 'node:crypto';
import { mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';

/*
 * A shared installation as people meet it: a real runtime over HTTPS with the Calculator installed, the realm in deploy/keycloak
 * on a real Keycloak, a mail server that keeps what it is sent, and Chrome's virtual passkey device.
 */
const root = resolve('../../..');
const id = `myshell-e2e-${randomUUID().replaceAll('-', '').slice(0, 12)}`;
const directory = join(root, 'artifacts', id);
const [shellPort, keycloakPort, mailPort] = [17444, 17480, 17481];
const origin = `https://shell.dev.localhost:${shellPort}`;
const keycloak = `http://localhost:${keycloakPort}`;
const [clientSecret, adminPassword, certificatePassword] = [randomUUID(), randomUUID(), randomUUID()];
const cli = (...args: string[]) => execFileSync(join(process.env.LOCALAPPDATA!, 'Programs', 'Podman', 'podman.exe'), ['--connection', 'myshell-spike', ...args], { encoding: 'utf8', timeout: 120_000, windowsHide: true });
let runtime: ChildProcess | undefined;
let output = '';

test.skip(!process.env.SHELL_KEYCLOAK, 'Needs Podman; see Verification in docs/features/authentication.md');
test.describe.configure({ mode: 'serial' });
test.use({ actionTimeout: 15_000 });

/** Keycloak's administration API, as its console uses it. */
async function administer(method: string, path: string, body?: unknown) {
  const signedIn = await fetch(`${keycloak}/realms/master/protocol/openid-connect/token`, { method: 'POST', body: new URLSearchParams({ grant_type: 'password', client_id: 'admin-cli', username: 'admin', password: adminPassword }) });
  const { access_token } = await signedIn.json();
  const response = await fetch(`${keycloak}/admin/realms/myshell${path}`, { method, body: body === undefined ? undefined : JSON.stringify(body), headers: { Authorization: `Bearer ${access_token}`, 'Content-Type': 'application/json' } });
  if (!response.ok) throw new Error(`${method} ${path}: ${response.status} ${await response.text()}`);
  return response;
}

async function addPerson(username: string): Promise<string> {
  const created = await administer('POST', '/users', { username, email: `${username}@example.test`, emailVerified: true, firstName: username, lastName: 'Test', enabled: true });
  return created.headers.get('location')!.split('/').pop()!;
}

/** Sends an invitation and returns the link the person receives. */
async function invite(account: string, username: string, lifespan = 3600): Promise<string> {
  await fetch(`http://localhost:${mailPort}/api/v1/messages`, { method: 'DELETE' });
  await administer('PUT', `/users/${account}/execute-actions-email?client_id=myshell&redirect_uri=${encodeURIComponent(origin + '/')}&lifespan=${lifespan}`, ['webauthn-register-passwordless']);
  let link: string | undefined;
  await expect.poll(async () => {
    const { messages } = await (await fetch(`http://localhost:${mailPort}/api/v1/search?query=${encodeURIComponent(`to:${username}@example.test`)}`)).json();
    if (messages.length) link = (await (await fetch(`http://localhost:${mailPort}/api/v1/message/${messages[0].ID}`)).json()).Text.match(/http:\S+/)?.[0];
    return link;
  }).toBeTruthy();
  return link!;
}

/** A device that holds passkeys and says yes to every prompt. */
async function passkeyDevice(page: Page): Promise<{ cdp: CDPSession; authenticatorId: string }> {
  const cdp = await page.context().newCDPSession(page);
  await cdp.send('WebAuthn.enable');
  const { authenticatorId } = await cdp.send('WebAuthn.addVirtualAuthenticator', { options: { protocol: 'ctap2', transport: 'internal', hasResidentKey: true, hasUserVerification: true, isUserVerified: true, automaticPresenceSimulation: true } });
  return { cdp, authenticatorId };
}

async function register(page: Page, link: string) {
  page.once('dialog', dialog => dialog.accept('Test passkey'));
  await page.goto(link);
  await page.getByRole('link', { name: /proceed/i }).click();
  await page.getByRole('button', { name: 'Register' }).click();
  await expect(page.getByText('Your account has been updated.')).toBeVisible();
}

/** Opens an address in its own tab, with the browser's cookies, and says how it was answered. */
async function statusOf(page: Page, address: string): Promise<number> {
  const tab = await page.context().newPage();
  try {
    const answer = tab.waitForResponse(response => response.url() === address);
    // Chrome reports a refusal without a body as a page that failed to load.
    await tab.goto(address).catch(() => {});
    return (await answer).status();
  } finally { await tab.close(); }
}

const passkeyButton = (page: Page) => page.getByRole('button', { name: /sign in with passkey|sign in with security key/i });

async function signIn(page: Page, username: string) {
  await page.goto(origin);
  await passkeyButton(page).click();
  await expect(page.getByText(`Signed in as ${username}`)).toBeVisible();
}

test.beforeAll(async () => {
  test.setTimeout(400_000);
  const release = join(directory, 'approved', 'calculator');
  await mkdir(release, { recursive: true });
  const shell = join(directory, 'shell');
  const certificate = join(directory, 'certificate.pfx');
  const run = (file: string, args: string[], cwd = root) => execFileSync(file, args, { cwd, timeout: 180_000, windowsHide: true, env: { ...process.env, MSBUILDDISABLENODEREUSE: '1' } });
  run(process.execPath, [resolve('node_modules/vite/bin/vite.js'), 'build', '--outDir', shell, '--emptyOutDir'], resolve('.'));
  run('dotnet', ['dev-certs', 'https', '--export-path', certificate, '--password', certificatePassword]);

  cli('network', 'create', id);
  cli('run', '--detach', '--name', `${id}-mail`, '--network', id, '--network-alias', 'mail', '--publish', `127.0.0.1:${mailPort}:8025`, 'docker.io/axllent/mailpit:v1.35.1');
  const settings = { KC_BOOTSTRAP_ADMIN_USERNAME: 'admin', KC_BOOTSTRAP_ADMIN_PASSWORD: adminPassword, MYSHELL_ORIGIN: origin, MYSHELL_CLIENT_SECRET: clientSecret,
    MYSHELL_SMTP_HOST: 'mail', MYSHELL_SMTP_PORT: '1025', MYSHELL_SMTP_FROM: 'myshell@example.test', MYSHELL_SMTP_STARTTLS: 'false', MYSHELL_SMTP_AUTH: 'false', MYSHELL_SMTP_USER: '', MYSHELL_SMTP_PASSWORD: '' };
  cli('create', '--name', `${id}-keycloak`, '--network', id, '--publish', `127.0.0.1:${keycloakPort}:8080`, '--volume', `${id}-realm:/opt/keycloak/data/import`,
    ...Object.entries(settings).flatMap(([name, value]) => ['--env', `${name}=${value}`]), 'quay.io/keycloak/keycloak:26.8.4', 'start-dev', '--import-realm');
  cli('cp', join(root, 'deploy/keycloak/myshell-realm.json'), `${id}-keycloak:/opt/keycloak/data/import/myshell-realm.json`);
  cli('start', `${id}-keycloak`);

  // While Keycloak starts, make the Calculator release.
  const published = join(directory, 'calculator');
  run('dotnet', ['publish', join(root, 'src/Calculator/Calculator.Ui/Calculator.csproj'), '-c', 'Release', '-o', join(root, 'artifacts/calculator'), '--disable-build-servers', '-nodeReuse:false']);
  run('dotnet', [join(root, 'artifacts/calculator/Calculator.dll'), '--export-declaration', published + '.json']);
  const image = `localhost/${id}:test`;
  cli('build', '--tag', image, '--file', join(root, 'src/Calculator/Calculator.Ui/Containerfile'), root);
  cli('save', '--output', join(release, 'image.tar'), image);
  const sha256 = createHash('sha256').update(await readFile(join(release, 'image.tar'))).digest('hex');
  await writeFile(join(release, 'release.json'), JSON.stringify({ ...JSON.parse(await readFile(published + '.json', 'utf8')), image, sha256 }));

  await expect.poll(() => fetch(`${keycloak}/realms/myshell/.well-known/openid-configuration`).then(response => response.status, () => 0), { timeout: 120_000 }).toBe(200);
  const installer = await addPerson('installer');
  runtime = spawn('dotnet', [process.env.SHELL_RUNTIME ?? join(root, 'src/Runtime/Runtime/bin/Debug/net10.0/Runtime.dll')], {
    cwd: root, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'], env: { ...process.env,
      Shell__Mode: 'Shared', Shell__Origin: origin, Shell__Port: String(shellPort), Shell__ListenAddress: '127.0.0.1', Shell__Certificate: certificate, Shell__CertificatePassword: certificatePassword,
      Shell__Administrator: installer, Shell__Keycloak__Authority: `${keycloak}/realms/myshell`, Shell__Keycloak__ClientId: 'myshell', Shell__Keycloak__ClientSecret: clientSecret,
      Shell__Sessions__CheckInterval: '00:01:00', Shell__ApprovedFolder: join(directory, 'approved'), Shell__CacheFolder: join(directory, 'cache'),
      Shell__StaticFiles: shell, Shell__ResourcePrefix: id, Shell__Connection: 'myshell-spike' } });
  for (const stream of [runtime.stdout, runtime.stderr]) stream?.on('data', chunk => { output += chunk; });
  await expect.poll(() => output, { timeout: 60_000 }).toContain('Application started');
});

test.afterAll(async () => {
  test.setTimeout(120_000);
  runtime?.kill();
  if (runtime && runtime.exitCode === null) await new Promise<void>(done => { runtime!.once('exit', () => done()); setTimeout(done, 5000); });
  await rm(join(directory, 'certificate.pfx'), { force: true });
  await writeFile(join(directory, 'runtime.log'), output);
  try { await writeFile(join(directory, 'keycloak.log'), cli('logs', `${id}-keycloak`)); } catch { /* Keycloak never started. */ }
  // Only this run's resources, by its unique prefix.
  const list = (...args: string[]) => { try { return cli(...args).split('\n').map(line => line.trim()).filter(Boolean); } catch { return []; } };
  for (const name of list('ps', '--all', '--filter', `name=^${id}`, '--format', '{{.Names}}')) try { cli('rm', '--force', '--volumes', name); } catch { /* already gone */ }
  for (const tag of list('images', '--filter', `reference=localhost/${id}*`, '--format', '{{.Repository}}:{{.Tag}}')) try { cli('rmi', '--ignore', tag); } catch { /* already gone */ }
  for (const volume of list('volume', 'ls', '--filter', `name=^${id}`, '--format', '{{.Name}}')) try { cli('volume', 'rm', volume); } catch { /* already gone */ }
  for (const network of list('network', 'ls', '--filter', `name=^${id}`, '--format', '{{.Name}}')) try { cli('network', 'rm', '--force', network); } catch { /* already gone */ }
});

test('an invited person registers a passkey, signs in with it, uses a widget and signs out', async ({ page }) => {
  test.setTimeout(120_000);
  const account = await addPerson('sam');
  const link = await invite(account, 'sam');
  await passkeyDevice(page);
  await register(page, link);
  await signIn(page, 'sam');
  expect(page.url()).toBe(`${origin}/`);
  const entry = page.getByRole('navigation').getByRole('button', { name: 'Calculator', exact: true });
  await expect(entry).toBeEnabled({ timeout: 60_000 });
  await entry.click();
  const frame = page.frameLocator('iframe[title="Calculator"]');
  await frame.getByRole('button', { name: '7', exact: true }).click();
  await expect(frame.getByRole('status')).toHaveText('7');
  // Nothing a page script can read holds the session or a Keycloak token.
  expect(await page.evaluate(() => JSON.stringify([document.cookie, { ...localStorage }, { ...sessionStorage }]))).not.toMatch(/myshell-session|eyJ/);

  const widget = new URL((await page.locator('iframe[title="Calculator"]').getAttribute('src'))!, origin).href;
  const refusable = [`${origin}/api/snapshot`, widget];
  for (const address of refusable) expect(await statusOf(page, address), address).toBe(200);
  const session = (await page.context().cookies()).find(cookie => cookie.name === 'myshell-session')!;
  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByText('You have signed out.')).toBeVisible();
  await page.context().addCookies([session]);
  for (const address of refusable) expect(await statusOf(page, address), address).toBe(401);
  await page.getByRole('link', { name: 'Sign in' }).click();
  await expect(passkeyButton(page)).toBeVisible();
  await passkeyButton(page).click();
  await expect(page.getByText('Signed in as sam')).toBeVisible();
});

test('a used or expired invitation is refused, and a removed passkey stops working until a new invitation', async ({ page }) => {
  test.setTimeout(120_000);
  const account = await addPerson('ash');
  const { cdp, authenticatorId } = await passkeyDevice(page);
  const expired = await invite(account, 'ash', 1);
  await page.waitForTimeout(2500);
  await page.goto(expired);
  await expect(page.getByText(/expired/i).first()).toBeVisible();

  const used = await invite(account, 'ash');
  await register(page, used);
  await page.context().clearCookies();
  await page.goto(used);
  await expect(page.getByRole('link', { name: /proceed/i })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Register' })).toHaveCount(0);
  await signIn(page, 'ash');
  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByText('You have signed out.')).toBeVisible();

  const credentials: { id: string; type: string }[] = await (await administer('GET', `/users/${account}/credentials`)).json();
  expect(credentials.map(credential => credential.type)).toEqual(['webauthn-passwordless']);
  await administer('DELETE', `/users/${account}/credentials/${credentials[0].id}`);
  await page.goto(origin);
  await passkeyButton(page).click();
  await expect(page.getByText(/unknown user|failed to authenticate|not found|invalid/i).first()).toBeVisible();
  await expect(page.getByText('Signed in as')).toHaveCount(0);

  await cdp.send('WebAuthn.clearCredentials', { authenticatorId });
  await register(page, await invite(account, 'ash'));
  await signIn(page, 'ash');
});

test('role changes and a disabled account reach an open shell at the next check', async ({ page }) => {
  test.setTimeout(240_000);
  const account = await addPerson('kim');
  await passkeyDevice(page);
  await register(page, await invite(account, 'kim'));
  await signIn(page, 'kim');
  await expect(page.getByRole('button', { name: 'Developer tools' })).toHaveCount(0);
  expect(await statusOf(page, `${origin}/api/logs`)).toBe(403);

  const role = await (await administer('GET', '/roles/platform-administrator')).json();
  await administer('POST', `/users/${account}/role-mappings/realm`, [role]);
  await expect(page.getByRole('button', { name: 'Developer tools' })).toBeVisible({ timeout: 80_000 });
  await administer('PUT', `/users/${account}`, { enabled: false });
  await expect(page.getByText('Your session has ended.')).toBeVisible({ timeout: 80_000 });
  await page.getByRole('link', { name: 'Sign in' }).click();
  await passkeyButton(page).click();
  await expect(page.getByText(/disabled|failed|invalid/i).first()).toBeVisible();
});

test('the runtime logs neither its secrets nor any Keycloak token', () => {
  expect(output).not.toContain(clientSecret);
  expect(output).not.toMatch(/eyJ[\w-]{10}/);
  expect(output).not.toMatch(/[?&]code=/);
});
