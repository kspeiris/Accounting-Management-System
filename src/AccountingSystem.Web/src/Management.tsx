import { useState } from 'react'
import { Calculator, Package, Plus } from 'lucide-react'
import { api, companyPath, iso, money, shortDate, today, useApi, type Account, type Branch, type Contact, type Tax } from './api'
import { ErrorLine, Field, Form, Heading, Status, Table, numeric, optional, selected, value } from './ui'
import type { PageProps } from './setup'
import { Attachments } from './Banking'

type Asset = { id: number; name: string; category?: string; acquired: string; cost: number; residual: number; usefulMonths: number; method: string; accumulated: number; disposed?: string; acquisitionJournalId: number; disposalJournalId?: number }
type Budget = { id: number; month: string; accountId: number; amount: number }
type Recurring = { id: number; name: string; nextDate: string; intervalMonths: number; active: boolean }
const monthEnd = () => { const now = new Date(); return iso(new Date(now.getFullYear(), now.getMonth() + 1, 0)) }

function Options({ rows, empty }: { rows: Account[]; empty?: string }) {
  return <>{empty && <option value="">{empty}</option>}{rows.map(row => <option value={row.id} key={row.id}>{row.code} · {row.name}</option>)}</>
}

export function FixedAssets(props: PageProps) {
  const { company, revision, changed, open, notify } = props
  const [attachment, setAttachment] = useState<number>()
  const path = companyPath(company.id, '/assets')
  const request = useApi<Asset[]>(path, revision)
  const branches = useApi<Branch[]>(companyPath(company.id, '/branches'), revision)
  const accounts = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const active = accounts.data?.filter(row => row.active) ?? []
  function acquire() {
    open({ title: 'Register fixed asset', detail: 'This posts the acquisition to the ledger.', wide: true, content: close =>
      <Form close={close} label="Post acquisition" save={async data => {
        await api(path, 'POST', { name: value(data, 'name'), category: optional(data, 'category'), acquired: value(data, 'acquired'),
          cost: numeric(data, 'cost'), residual: numeric(data, 'residual'), usefulMonths: numeric(data, 'usefulMonths'),
          method: value(data, 'method'), annualRate: numeric(data, 'annualRate'), branchId: numeric(data, 'branchId'),
          offsetAccountId: numeric(data, 'offsetAccountId') })
        changed(); notify('Asset registered and acquisition posted.')
      }}><div className="form-grid"><Field label="Asset name" wide><input name="name" required /></Field>
        <Field label="Category"><input name="category" /></Field><Field label="Acquisition date"><input type="date" name="acquired" defaultValue={today()} required /></Field>
        <Field label="Purchase cost"><input name="cost" type="number" min=".01" step=".01" required /></Field>
        <Field label="Residual value"><input name="residual" type="number" min="0" step=".01" defaultValue="0" required /></Field>
        <Field label="Useful life (months)"><input name="usefulMonths" type="number" min="1" max="1200" required /></Field>
        <Field label="Depreciation method"><select name="method"><option value="StraightLine">Straight-line</option><option value="ReducingBalance">Reducing balance</option></select></Field>
        <Field label="Annual rate for reducing balance (%)"><input name="annualRate" type="number" min="0" max="100" step="any" defaultValue="0" /></Field>
        <Field label="Branch"><select name="branchId" required>{branches.data?.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></Field>
        <Field label="Acquisition offset account" wide><select name="offsetAccountId" required><Options empty="Select account"
          rows={active.filter(row => ['General', 'Cash'].includes(row.role) && ['Asset', 'Equity', 'Liability'].includes(row.type))} /></select></Field>
      </div></Form> })
  }
  function depreciate(asset: Asset) {
    open({ title: 'Post depreciation', detail: asset.name, content: close => <Form close={close} label="Post depreciation" save={async data => {
      await api(path + '/' + asset.id + '/depreciate', 'POST', { date: value(data, 'date') }); changed(); notify('Depreciation processed.')
    }}><Field label="Through month end"><input type="date" name="date" defaultValue={monthEnd()} required /></Field>
      <p className="muted inline-note">Depreciation begins in the month after acquisition. All months being posted need open accounting periods.</p>
    </Form> })
  }
  function dispose(asset: Asset) {
    open({ title: 'Dispose of fixed asset', detail: asset.name, content: close => <Form close={close} label="Post disposal" destructive save={async data => {
      await api(path + '/' + asset.id + '/dispose', 'POST', { date: value(data, 'date'), proceeds: numeric(data, 'proceeds'),
        cashAccountId: selected(data, 'cashAccountId'), gainAccountId: numeric(data, 'gainAccountId'), lossAccountId: numeric(data, 'lossAccountId') })
      changed(); notify('Asset disposal posted.')
    }}><div className="form-grid"><Field label="Disposal date"><input type="date" name="date" defaultValue={today()} required /></Field>
      <Field label="Proceeds"><input type="number" min="0" step=".01" name="proceeds" defaultValue="0" required /></Field>
      <Field label="Cash or bank account" wide><select name="cashAccountId"><Options rows={active.filter(row => row.role === 'Cash')} empty="No proceeds" /></select></Field>
      <Field label="Gain account"><select name="gainAccountId" required><Options rows={active.filter(row => row.type === 'Revenue')} /></select></Field>
      <Field label="Loss account"><select name="lossAccountId" required><Options rows={active.filter(row => row.type === 'Expense')} /></select></Field>
    </div></Form> })
  }
  return <><Heading title="Fixed assets" description="Register acquisitions, post depreciation, and track disposals.">
    <a className="button secondary" href="#reports/fixed-assets"><Package size={16} /> Asset register</a>
    <button className="button primary" onClick={acquire}><Plus size={17} /> Register asset</button></Heading>
    <ErrorLine error={request.error || accounts.error || branches.error} /><section className="panel"><Table headers={['Asset', 'Acquired', 'Cost', 'Depreciation', 'Carrying amount', 'Status', '']}
      empty={!request.data?.length} loading={request.loading}>
      {request.data?.map(row => <tr key={row.id}><td><strong>{row.name}</strong><small className="row-subtitle">{row.category || (row.method === 'StraightLine' ? 'Straight-line' : 'Reducing balance')}</small></td>
        <td>{shortDate(row.acquired)}</td><td className="amount">{money(row.cost, company.currency)}</td><td className="amount">{money(row.accumulated, company.currency)}</td>
        <td className="amount">{row.disposed ? '—' : money(row.cost - row.accumulated, company.currency)}</td><td><Status value={row.disposed ? 'Disposed' : 'Active'} /></td>
        <td className="actions"><div className="row-actions"><a className="button secondary small" href={'#journals/' + (row.disposalJournalId ?? row.acquisitionJournalId)}>Journal</a>
          <button className="button secondary small" onClick={() => setAttachment(row.id === attachment ? undefined : row.id)}>Files</button>
          {!row.disposed && <><button className="button secondary small" onClick={() => depreciate(row)}>Depreciate</button>
          <button className="button secondary small" onClick={() => dispose(row)}>Dispose</button></>}</div></td></tr>)}
    </Table></section>{attachment && <Attachments {...props} owner="assets" id={attachment} />}</>
}

export function Budgets({ company, revision, changed, open, notify }: PageProps) {
  const path = companyPath(company.id, '/budgets')
  const request = useApi<Budget[]>(path, revision)
  const accounts = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const choices = accounts.data?.filter(row => row.active && ['Revenue', 'Expense'].includes(row.type)) ?? []
  function edit(row?: Budget) {
    open({ title: row ? 'Edit monthly budget' : 'Set monthly budget', content: close => <Form close={close} label="Save budget" save={async data => {
      await api(path, 'PUT', { accountId: row?.accountId ?? numeric(data, 'accountId'), month: (row?.month.slice(0, 7) ?? value(data, 'month')) + '-01', amount: numeric(data, 'amount') })
      changed(); notify('Monthly budget saved.')
    }}><div className="form-grid"><Field label="Account" wide><select name="accountId" defaultValue={row?.accountId ?? ''} required disabled={Boolean(row)}>
      <Options rows={choices} empty="Choose account" /></select></Field>
      <Field label="Month"><input type="month" name="month" defaultValue={row?.month.slice(0, 7) ?? today().slice(0, 7)} disabled={Boolean(row)} required /></Field>
      <Field label="Budget amount"><input type="number" min="0" step=".01" name="amount" defaultValue={row === undefined ? '' : row.amount / 100} required /></Field></div></Form> })
  }
  return <><Heading title="Budgets" description="Set monthly revenue and expense targets for the company.">
    <a className="button secondary" href="#reports/budget"><Calculator size={16} /> Budget versus actual</a>
    <button className="button primary" onClick={() => edit()}><Plus size={16} /> Set budget</button></Heading><ErrorLine error={request.error || accounts.error} />
    <section className="panel"><Table headers={['Month', 'Account', 'Budget', '']} loading={request.loading} empty={!request.data?.length}>
      {request.data?.map(row => <tr key={row.id}><td>{row.month.slice(0, 7)}</td><td>{accounts.data?.find(account => account.id === row.accountId)?.name ?? '—'}</td>
        <td className="amount">{money(row.amount, company.currency)}</td><td className="actions"><button className="button secondary small" onClick={() => edit(row)}>Edit</button></td></tr>)}
    </Table></section></>
}

export function RecurringExpenses({ company, revision, changed, open, notify }: PageProps) {
  const path = companyPath(company.id, '/recurring-expenses')
  const request = useApi<Recurring[]>(path, revision)
  const accounts = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const branches = useApi<Branch[]>(companyPath(company.id, '/branches'), revision)
  const taxes = useApi<Tax[]>(companyPath(company.id, '/tax-codes'), revision)
  const contacts = useApi<Contact[]>(companyPath(company.id, '/contacts'), revision)
  const active = accounts.data?.filter(row => row.active) ?? []
  function add() {
    open({ title: 'New recurring expense', detail: 'Generated expenses are saved as drafts for your review.', content: close =>
      <Form close={close} label="Save schedule" save={async data => {
        await api(path, 'POST', { name: value(data, 'name'), nextDate: value(data, 'nextDate'), intervalMonths: numeric(data, 'intervalMonths'),
          branchId: numeric(data, 'branchId'), cashAccountId: numeric(data, 'cashAccountId'), expenseAccountId: numeric(data, 'expenseAccountId'),
          supplierId: selected(data, 'supplierId'), taxCodeId: selected(data, 'taxCodeId'), amount: numeric(data, 'amount') })
        changed(); notify('Recurring expense scheduled.')
      }}><div className="form-grid"><Field label="Expense name" wide><input name="name" required /></Field>
        <Field label="First date"><input type="date" name="nextDate" defaultValue={today()} required /></Field>
        <Field label="Repeat every (months)"><input type="number" name="intervalMonths" min="1" max="120" defaultValue="1" required /></Field>
        <Field label="Amount before tax"><input name="amount" type="number" min=".01" step=".01" required /></Field>
        <Field label="Branch"><select name="branchId" required>{branches.data?.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></Field>
        <Field label="Expense account"><select name="expenseAccountId" required><Options empty="Choose account" rows={active.filter(row => row.type === 'Expense' && ['General', 'CostOfSales'].includes(row.role))} /></select></Field>
        <Field label="Cash or bank account"><select name="cashAccountId" required><Options empty="Choose account" rows={active.filter(row => row.role === 'Cash')} /></select></Field>
        <Field label="Supplier"><select name="supplierId"><option value="">None</option>{contacts.data?.filter(row => row.active && row.type === 'Supplier').map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></Field>
        <Field label="Tax code"><select name="taxCodeId"><option value="">None</option>{taxes.data?.filter(row => ['Vat', 'Other'].includes(row.kind)).map(row => <option key={row.id} value={row.id}>{row.code} · {row.rate}%</option>)}</select></Field></div></Form> })
  }
  function generate(row: Recurring) {
    open({ title: 'Generate expense drafts', detail: row.name, content: close => <Form close={close} label="Generate drafts" save={async data => {
      const count = await api<number>(path + '/' + row.id + '/generate', 'POST', { through: value(data, 'through') })
      changed(); notify(`${count} expense drafts created.`)
    }}><Field label="Generate through"><input name="through" type="date" defaultValue={today()} required /></Field></Form> })
  }
  return <><Heading title="Recurring expenses" description="Schedule repeat expenses and generate drafts for posting.">
    <button className="button primary" onClick={add}><Plus size={16} /> New schedule</button></Heading>
    <ErrorLine error={request.error || accounts.error || branches.error || taxes.error || contacts.error} />
    <section className="panel"><Table headers={['Name', 'Next date', 'Interval', 'Status', '']} empty={!request.data?.length} loading={request.loading}>
      {request.data?.map(row => <tr key={row.id}><td><strong>{row.name}</strong></td><td>{shortDate(row.nextDate)}</td><td>{row.intervalMonths} month(s)</td>
        <td><Status value={row.active ? 'Active' : 'Paused'} /></td><td className="actions"><div className="row-actions">
          {row.active && <button className="button secondary small" onClick={() => generate(row)}>Generate drafts</button>}
          <button className="button secondary small" onClick={() => open({ title: (row.active ? 'Pause ' : 'Resume ') + 'schedule', detail: row.name,
            content: close => <Form close={close} label={row.active ? 'Pause' : 'Resume'} save={async () => {
              await api(path + '/' + row.id + '?active=' + !row.active, 'PUT'); changed(); notify('Schedule updated.')
            }} /> })}>{row.active ? 'Pause' : 'Resume'}</button></div></td></tr>)}
    </Table></section></>
}
