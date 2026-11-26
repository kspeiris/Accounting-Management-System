import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { mkdir, mkdtemp, readFile, writeFile } from 'node:fs/promises'
import { createServer } from 'node:net'
import { join, resolve } from 'node:path'
import { setTimeout } from 'node:timers/promises'
import { fileURLToPath } from 'node:url'
import { chromium } from 'playwright'

const root = fileURLToPath(new URL('../../../', import.meta.url))
const executable = process.argv[2] ? resolve(process.argv[2]) : join(root, 'dist', 'Ledgerdesk-Desktop', 'Ledgerdesk.exe')
const local = join(root, '.local')
await mkdir(local, { recursive: true })
const fixture = await mkdtemp(join(local, 'desktop-e2e-'))
let app, browser

async function waitUntil(check, label) {
  const deadline = Date.now() + 25_000
  while (Date.now() < deadline) {
    const value = await check().catch(() => undefined)
    if (value) return value
    if (app?.exitCode !== null) throw new Error('Ledgerdesk exited while waiting for ' + label)
    await setTimeout(200)
  }
  throw new Error('Timed out waiting for ' + label)
}

function launch(data, args = [], debuggerPort) {
  return spawn(executable, args, {
    cwd: data, stdio: 'ignore',
    env: { ...process.env, LEDGERDESK_DATA: data, LEDGERDESK_AUTOMATION: 'false',
      WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: debuggerPort ? '--remote-debugging-port=' + debuggerPort : '' },
  })
}

async function openWindow(data = fixture) {
  const socket = createServer()
  socket.listen(0, '127.0.0.1')
  await once(socket, 'listening')
  const port = socket.address().port
  await new Promise(resolve => socket.close(resolve))
  app = launch(data, [], port)
  const endpoint = 'http://127.0.0.1:' + port
  await waitUntil(async () => (await fetch(endpoint + '/json/version', { signal: AbortSignal.timeout(1000) })).ok, 'test WebView2')
  browser = await chromium.connectOverCDP(endpoint)
  const page = await waitUntil(async () => browser.contexts().flatMap(context => context.pages())
    .find(candidate => /^http:\/\/127\.0\.0\.1:/.test(candidate.url())), 'accounting window')
  await page.getByRole('heading', { name: 'Financial overview' }).waitFor({ timeout: 12000 })
  return page
}

async function stopWindow() {
  if (app && app.exitCode === null && app.signalCode === null) {
    if (app.kill()) await Promise.race([once(app, 'exit'), setTimeout(5000, undefined, { ref: false })])
  }
  if (browser) await browser.close().catch(() => {})
  browser = undefined
  app = undefined
}

async function createCompany(page, name) {
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Company name').fill(name)
  await dialog.getByRole('button', { name: 'Create company' }).click()
  await page.getByRole('option', { name, exact: true }).waitFor({ state: 'attached' })
}

try {
  let page = await openWindow()
  const origin = new URL(page.url()).origin
  assert.equal((await fetch(origin + '/api/v1/companies')).status, 403)
  assert.equal(await page.evaluate(async () => (await (await fetch('/api/v1/health')).json()).database), 'sqlite')
  await page.getByRole('button', { name: 'Create company', exact: true }).click()
  await createCompany(page, 'Desktop first company')
  await page.getByLabel('Current company').selectOption('new')
  await createCompany(page, 'Desktop second company')
  const secondCompany = await page.getByRole('option', { name: 'Desktop second company', exact: true }).getAttribute('value')
  await waitUntil(async () => (await readFile(join(fixture, 'selected-company'), 'utf8')) === secondCompany, 'stored company preference')
  await page.locator('a[href="#backups"]').first().click()
  await page.getByText('File → Restore backup…', { exact: true }).waitFor()
  const backupBytes = await page.evaluate(async () => {
    const response = await fetch('/api/v1/backup')
    if (!response.ok) throw new Error('Backup request failed')
    return Array.from(new Uint8Array(await response.arrayBuffer()))
  })
  const backup = Buffer.from(backupBytes)
  assert.equal(backup.subarray(0, 15).toString(), 'SQLite format 3')
  const backupFile = join(fixture, 'desktop-backup.sqlite')
  await writeFile(backupFile, backup)

  await stopWindow()
  await waitForServerExit(origin)
  page = await openWindow()
  const picker = page.getByLabel('Current company')
  await picker.waitFor()
  assert.equal(await picker.inputValue(), secondCompany)
  assert.equal(await page.getByRole('option', { name: 'Desktop first company', exact: true }).count(), 1)
  await stopWindow()

  const restored = join(fixture, 'restored')
  await mkdir(restored)
  app = launch(restored, ['--restore', backupFile])
  const exit = await Promise.race([once(app, 'exit'), setTimeout(15000, [null], { ref: false })])
  assert.equal(exit[0], 0, 'The desktop backup restore did not finish successfully')
  page = await openWindow(restored)
  await page.getByLabel('Current company').waitFor()
  assert.equal(await page.getByRole('option', { name: 'Desktop second company', exact: true }).count(), 1)
  console.log('Desktop passed WebView2 startup, session isolation, SQLite persistence, company preference after restart, and backup restore.')
} finally {
  await stopWindow()
}

async function waitForServerExit(origin) {
  for (let attempt = 0; attempt < 20; attempt++) {
    if (!(await fetch(origin, { signal: AbortSignal.timeout(1000) }).then(() => true, () => false))) return
    await setTimeout(100)
  }
  throw new Error('The desktop accounting service remained available after the app exited.')
}
