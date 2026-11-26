import { useState } from 'react'
import { Download, Printer } from 'lucide-react'
import { base, companyPath, money, today, useApi, type Account, type Branch, type Contact, type Report } from './api'
import { Empty, ErrorLine, Field, Heading, Table } from './ui'
import type { PageProps } from './setup'

export const reportTitles: Record<string, string> = {
  'general-ledger': 'General ledger', 'trial-balance': 'Trial balance', 'income-statement': 'Income statement',
  'balance-sheet': 'Balance sheet', 'cash-book': 'Cash and bank book', 'equity': 'Changes in equity',
  'journal': 'Journal register', 'ratios': 'Financial ratios', 'receivables': 'Receivables aging',
  'payables': 'Payables aging', 'sales': 'Sales register', 'purchases': 'Purchase register',
  'expenses': 'Expense register', 'tax': 'Tax transaction register', 'inventory': 'Inventory valuation',
  'stock-movements': 'Stock movements', 'cash-flow': 'Cash flow statement', 'bank-reconciliations': 'Bank reconciliations',
  'fixed-assets': 'Fixed asset register', 'budget': 'Budget versus actual',
  'comparative-income': 'Year-over-year income', 'contact-statement': 'Contact statements', 'tax-balances': 'Tax account balances',
}

export function Reports({ company, year, revision, kind }: PageProps & { kind: string }) {
  const [dates, setDates] = useState(() => {
    const now = new Date()
    const end = new Date(now.getFullYear(), now.getMonth() + 1, 0)
    const monthEnd = end.getFullYear() + '-' + String(end.getMonth() + 1).padStart(2, '0') + '-' + end.getDate()
    return { from: year?.start ?? today().slice(0, 4) + '-01-01', to: year?.end ?? (kind === 'budget' ? monthEnd : today()) }
  })
  const [branch, setBranch] = useState('')
  const [account, setAccount] = useState('')
  const [contact, setContact] = useState('')
  const onlyEnd = ['balance-sheet', 'inventory', 'receivables', 'payables', 'fixed-assets'].includes(kind)
  const valid = Boolean(dates.to && (onlyEnd || dates.from && dates.from <= dates.to))
  const needsContact = kind === 'contact-statement' && !contact
  const args = new URLSearchParams({ from: onlyEnd ? dates.to : dates.from, to: dates.to })
  if (branch) args.set('branch', branch)
  if (account) args.set('account', account)
  if (contact) args.set('contact', contact)
  const path = companyPath(company.id, '/reports/' + kind)
  const request = useApi<Report>(valid && !needsContact ? path + '?' + args : null, revision)
  const branches = useApi<Branch[]>(companyPath(company.id, '/branches'), revision)
  const accounts = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const hasContact = ['receivables', 'payables', 'contact-statement'].includes(kind)
  const contacts = useApi<Contact[]>(hasContact ? companyPath(company.id, '/contacts') : null, revision)
  return <><Heading title={reportTitles[kind] ?? 'Report'} description={company.name + ' · ' + company.currency}>
    {request.data && <><button className="button secondary" onClick={() => window.print()}><Printer size={16} /> Print</button>
      {['pdf', 'xlsx', 'csv'].map(format => <a key={format} className="button secondary" href={`${base}${path}/export/${format}?${args}`}><Download size={15} />{format.toUpperCase()}</a>)}</>}
  </Heading>
    <section className="panel report-filters">{!onlyEnd && <Field label="From"><input type="date" aria-label="From" value={dates.from} onChange={e => setDates({ ...dates, from: e.target.value })} /></Field>}
      <Field label={onlyEnd ? 'As of' : 'To'}><input type="date" aria-label={onlyEnd ? 'As of' : 'To'} value={dates.to} onChange={e => setDates({ ...dates, to: e.target.value })} /></Field>
      {!['budget', 'bank-reconciliations'].includes(kind) && <Field label="Branch"><select value={branch} onChange={e => setBranch(e.target.value)}><option value="">All branches</option>{branches.data?.map(row => <option value={row.id} key={row.id}>{row.name}</option>)}</select></Field>}
      {['general-ledger', 'trial-balance', 'cash-book', 'sales', 'purchases', 'expenses', 'tax', 'tax-balances', 'budget', 'bank-reconciliations'].includes(kind) && <Field label="Account"><select value={account} onChange={e => setAccount(e.target.value)}>
        <option value="">All accounts</option>{accounts.data?.map(row => <option value={row.id} key={row.id}>{row.code} · {row.name}</option>)}</select></Field>}
      {hasContact && <Field label="Contact"><select value={contact} onChange={e => setContact(e.target.value)}>
        <option value="">{kind === 'contact-statement' ? 'Choose contact' : 'All contacts'}</option>
        {contacts.data?.filter(row => kind === 'contact-statement' || row.type === (kind === 'receivables' ? 'Customer' : 'Supplier')).map(row =>
          <option key={row.id} value={row.id}>{row.name} · {row.type}</option>)}</select></Field>}
    </section>
    <ErrorLine error={valid ? request.error || branches.error || accounts.error || contacts.error : 'Select a valid date range.'} />
    <section className="panel section-gap">{needsContact ? <Empty title="Choose a customer or supplier" /> : <Table loading={request.loading} empty={!request.data?.rows.length}
      headers={request.data?.columns.map(column => column.label) ?? []}>
      {request.data?.rows.map((row, index) => <tr key={index}>{row.map((cell, column) => <td key={column} className={request.data?.columns[column]?.kind === 'money' ? 'amount' : ''}>
        {typeof cell === 'number' && request.data?.columns[column]?.kind === 'money' ? money(cell, company.currency, false) : cell ?? '—'}</td>)}</tr>)}
    </Table>}</section></>
}
