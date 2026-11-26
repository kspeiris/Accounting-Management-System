import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { mkdir, mkdtemp } from 'node:fs/promises'
import { fileURLToPath } from 'node:url'
import { join } from 'node:path'
import { chromium } from 'playwright'

const root = fileURLToPath(new URL('../../../', import.meta.url))
const work = join(root, '.local')
await mkdir(work, { recursive: true })
const probe = await mkdtemp(join(work, 'e2e-'))
const port = process.env.LEDGERDESK_TEST_PORT ?? '5192'
const url = 'http://127.0.0.1:' + port
const apiRoot = url
let log = ''
let server
let browser

try {
  {
    const appPath = join(root, 'src/AccountingSystem.API')
    server = spawn('dotnet', [join(appPath, 'bin/Debug/net10.0/AccountingSystem.API.dll')], { cwd: appPath, windowsHide: true, env: {
      ...process.env, LEDGERDESK_PORT: port, LEDGERDESK_DATA: probe, LEDGERDESK_AUTOMATION: 'false',
      LEDGERDESK_OPEN_BROWSER: 'false',
    } })
    for (const channel of [server.stdout, server.stderr]) channel.on('data', chunk => { log += chunk })
  }
  const deadline = Date.now() + 25_000
  while (true) {
    const ready = await fetch(apiRoot + '/api/v1/health').then(res => res.ok).catch(() => false)
    if (ready && log.includes('Now listening on: ' + url)) break
    if (Date.now() > deadline || (server?.exitCode ?? null) !== null) throw new Error('The accounting API did not start.')
    await new Promise(resolve => setTimeout(resolve, 300))
  }
  browser = await chromium.launch({ headless: true, executablePath: process.env.LEDGERDESK_TEST_CHROMIUM })
  const page = await browser.newPage({ viewport: { width: 1440, height: 960 } })
  page.setDefaultTimeout(10_000)
  const browserErrors = []
  page.on('pageerror', error => browserErrors.push(error.message))
  await page.goto(apiRoot + '/')
  await page.getByRole('heading', { name: 'Financial overview' }).waitFor()
  await page.screenshot({ path: join(probe, 'first-run.png'), fullPage: true })
  await page.getByRole('button', { name: 'Create company', exact: true }).click()
  const dialog = () => page.getByRole('dialog')
  const companyName = 'Test Company ' + Date.now()
  await dialog().getByLabel('Company name').fill(companyName)
  await dialog().getByLabel('Financial year start').fill('2026-01-01')
  await dialog().getByLabel('Financial year end').fill('2026-12-31')
  await dialog().getByRole('button', { name: 'Create company' }).click()
  await page.getByRole('button', { name: 'New transaction' }).waitFor()

  const companyId = Number(await page.getByLabel('Current company').inputValue())
  const api = '/api/v1/companies/' + companyId
  const accounts = await page.request.get(apiRoot + api + '/accounts').then(response => response.json())
  const code = number => String(accounts.find(row => row.code === number).id)
  await page.goto(apiRoot + '/#customers')
  await page.getByRole('button', { name: 'New customer' }).click()
  await dialog().getByLabel('Customer name').fill('Ceylon Services')
  await dialog().getByLabel('Email').fill('accounts@example.test')
  await dialog().getByRole('button', { name: 'Create contact' }).click()
  await page.getByText('Ceylon Services', { exact: true }).waitFor()
  await page.goto(apiRoot + '/#invoices/new')
  await page.locator('select[name=contactId]').selectOption({ label: 'Ceylon Services' })
  await page.getByLabel('Document date').fill('2026-03-10')
  await page.getByLabel('Account', { exact: true }).selectOption(code('4100'))
  await page.getByLabel('Description', { exact: true }).fill('Consulting services')
  await page.getByLabel('Unit price').fill('125.50')
  await page.getByRole('button', { name: 'Save draft' }).click()
  await page.waitForURL('**/#invoices/*')
  await page.getByRole('button', { name: 'Post invoice' }).click()
  await dialog().getByRole('button', { name: 'Post invoice' }).click()
  await page.getByRole('link', { name: 'View journal' }).waitFor()
  const invoiceUrl = page.url()

  await page.goto(apiRoot + '/#receipts')
  await page.getByRole('button', { name: 'Record payment' }).click()
  await dialog().getByLabel('Contact', { exact: true }).selectOption({ label: 'Ceylon Services' })
  await dialog().getByLabel('Payment date').fill('2026-03-11')
  await dialog().getByLabel('Cash or bank account').selectOption(code('1010'))
  await dialog().getByLabel('Amount to allocate').fill('45.25')
  await dialog().getByRole('button', { name: 'Post payment' }).click()
  await page.getByText('LKR 45.25', { exact: true }).waitFor()

  const range = '?from=2026-01-01&to=2026-12-31'
  const request = path => page.request.get(apiRoot + api + path)
  const report = async kind => {
    const response = await request('/reports/' + kind + range)
    assert.equal(response.status(), 200, await response.text())
    return response.json()
  }
  const income = await report('income-statement')
  assert.equal(income.rows.find(row => row[0] === 'Net profit')[1], 12550)
  const balance = await report('balance-sheet')
  assert.equal(balance.rows.find(row => row[0] === 'Balance check')[1], 0)
  const trial = await report('trial-balance')
  assert.equal(trial.rows.at(-1)[3], trial.rows.at(-1)[4])
  const flows = await report('cash-flow')
  assert.equal(flows.rows.find(row => row[1] === 'Net cash from operating activities')[2], 4525)
  await page.goto(apiRoot + '/#dashboard')
  await page.getByText('LKR 125.50', { exact: true }).first().waitFor()
  assert.ok(await page.getByText('LKR 80.25', { exact: true }).count())
  await page.screenshot({ path: join(probe, 'accounting-dashboard.png'), fullPage: true })

  await page.goto(apiRoot + '/#bank-reconciliation')
  await page.getByLabel('Cash or bank account').selectOption(code('1010'))
  await page.getByRole('button', { name: 'Import statement', exact: true }).click()
  await dialog().getByLabel('UTF-8 CSV file').setInputFiles({ name: 'statement.csv', mimeType: 'text/csv',
    buffer: Buffer.from('date,reference,description,amount\n2026-03-11,TEST-1,Customer payment,45.25\n') })
  await dialog().getByRole('button', { name: 'Import statement' }).click()
  await page.getByText('TEST-1', { exact: true }).waitFor()
  await page.getByRole('button', { name: 'Match', exact: true }).click()
  const matches = dialog().getByLabel('Posted bank movement')
  const matchId = await matches.locator('option').nth(1).getAttribute('value')
  await matches.selectOption(matchId)
  await dialog().getByRole('button', { name: 'Match ledger entry' }).click()
  await page.getByText('Matched', { exact: true }).waitFor()
  await page.getByRole('button', { name: 'Complete reconciliation', exact: true }).click()
  await dialog().getByLabel('Statement closing date').fill('2026-03-31')
  await dialog().getByLabel('Statement closing balance').fill('45.25')
  await dialog().getByRole('button', { name: 'Complete reconciliation' }).click()
  await page.getByText('Completed', { exact: true }).waitFor()

  await page.goto(invoiceUrl)
  await page.getByRole('button', { name: 'New credit note' }).click()
  await dialog().getByLabel('Effective date').fill('2026-03-12')
  await dialog().getByLabel('Reason').fill('Agreed price adjustment')
  await dialog().getByLabel('Net adjustment').fill('10.50')
  await dialog().getByRole('button', { name: 'Post adjustment' }).click()
  await page.getByText('LKR 69.75', { exact: true }).waitFor()
  const notePdf = await page.getByRole('link', { name: 'PDF', exact: true }).getAttribute('href')
  const noteDownload = await page.request.get(apiRoot + notePdf)
  assert.equal((await noteDownload.body()).subarray(0, 5).toString(), '%PDF-')

  const pdf = await request('/reports/trial-balance/export/pdf' + range)
  assert.equal((await pdf.body()).subarray(0, 5).toString(), '%PDF-')
  const backup = await page.request.get(apiRoot + '/api/v1/backup')
  assert.ok(backup.ok())
  assert.equal((await backup.body()).subarray(0, 15).toString(), 'SQLite format 3')
  const mobile = await browser.newPage({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true })
  await mobile.goto(apiRoot + '/')
  await mobile.getByRole('heading', { name: 'Financial overview' }).waitFor()
  assert.ok(await mobile.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth))
  await mobile.getByRole('button', { name: 'Open navigation' }).click()
  await mobile.getByRole('button', { name: 'Accounting', exact: true }).click()
  await mobile.getByRole('link', { name: 'Chart of accounts' }).click()
  await mobile.getByRole('heading', { name: 'Chart of accounts' }).waitFor()
  assert.deepEqual(browserErrors, [])
  console.log('Playwright passed company setup, invoicing, payment allocation, reports, bank reconciliation, credit notes, backup, and mobile navigation.')
  console.log('Test evidence saved in ' + probe)
} catch (error) {
  if (log) console.error(log.slice(-7000))
  throw error
} finally {
  if (browser) await browser.close()
  if (server && server.exitCode === null) server.kill()
}
