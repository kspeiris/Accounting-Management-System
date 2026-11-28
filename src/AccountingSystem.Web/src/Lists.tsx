import { useState } from 'react'
import { ArrowLeftRight, Clock3, Plus, Search } from 'lucide-react'
import { api, companyPath, money, shortDate, today, useApi, type Account, type Audit, type Branch, type Contact, type Product, type Tax } from './api'
import { ErrorLine, Field, Form, Heading, Status, Table, numeric, optional, selected, value } from './ui'
import type { PageProps } from './setup'

const types = ['Asset', 'Liability', 'Equity', 'Revenue', 'Expense']
const roles: Record<string, string> = { General: 'General', Cash: 'Cash / bank', Receivable: 'Receivable', Payable: 'Payable',
  Inventory: 'Inventory', CostOfSales: 'Cost of sales', Tax: 'Tax control', RetainedEarnings: 'Retained earnings',
  FixedAsset: 'Fixed asset', AccumulatedDepreciation: 'Accumulated depreciation', DepreciationExpense: 'Depreciation expense' }

function SearchInput({ value, change, label }: { value: string; change: (value: string) => void; label: string }) {
  return <div className="table-tools"><label className="search-box"><Search size={16} /><input value={value} onChange={e => change(e.target.value)} aria-label={label} placeholder={label + '…'} /></label></div>
}

export function Accounts({ company, revision, open, changed, notify, cash = false }: PageProps & { cash?: boolean }) {
  const path = companyPath(company.id, '/accounts')
  const request = useApi<Account[]>(path, revision)
  const [term, search] = useState('')
  const list = (request.data ?? []).filter(row => (!cash || row.role === 'Cash') &&
    `${row.name} ${row.code} ${row.type}`.toLowerCase().includes(term.toLowerCase())).sort((a, b) => a.code.localeCompare(b.code))
  const edit = (account?: Account) => open({ title: account ? 'Edit account' : cash ? 'New cash or bank account' : 'New account', content: close =>
    <Form close={close} label={account ? 'Save account' : 'Create account'} save={async data => {
      await api(path + (account ? '/' + account.id : ''), account ? 'PUT' : 'POST', {
        code: value(data, 'code'), name: value(data, 'name'), type: cash ? 'Asset' : account?.type ?? value(data, 'type'),
        role: cash ? 'Cash' : account?.role ?? value(data, 'role'),
        description: optional(data, 'description'), parentId: selected(data, 'parentId'), active: data.get('active') === 'on',
        nonCurrent: !cash && data.get('nonCurrent') === 'on',
      }); changed(); notify('Account saved.')
    }}><div className="form-grid"><Field label="Account code"><input name="code" defaultValue={account?.code} required maxLength={30} /></Field>
      <Field label="Account name"><input name="name" defaultValue={account?.name} required /></Field>
      {!cash && <><Field label="Account type"><select name="type" defaultValue={account?.type ?? types[0]} disabled={Boolean(account)}>{types.map(type => <option key={type}>{type}</option>)}</select></Field>
        <Field label="Account role"><select name="role" defaultValue={account?.role ?? 'General'} disabled={Boolean(account)}>{Object.entries(roles).map(([key, label]) => <option key={key} value={key}>{label}</option>)}</select></Field></>}
      <Field label="Parent account" wide><select name="parentId" defaultValue={account?.parentId ?? ''}><option value="">None</option>{request.data?.filter(item => item.id !== account?.id).map(item =>
        <option key={item.id} value={item.id}>{item.code} · {item.name}</option>)}</select></Field>
      <Field label="Description" wide><textarea name="description" defaultValue={account?.description} rows={2} /></Field>
      <label className="checkbox"><input type="checkbox" name="active" defaultChecked={account?.active ?? true} /> Active account</label>
      {!cash && <label className="checkbox"><input type="checkbox" name="nonCurrent" defaultChecked={account?.nonCurrent ?? false} /> Noncurrent asset or liability</label>}</div></Form> })
  return <><Heading title={cash ? 'Cash and bank accounts' : 'Chart of accounts'} description={cash ? 'Manage the accounts used for receipts, payments, and transfers.' : 'Organize the accounts used to classify and report financial transactions.'}>
    <button className="button primary" onClick={() => edit()}><Plus size={17} /> New account</button></Heading>
    <ErrorLine error={request.error} /><section className="panel"><SearchInput value={term} change={search} label="Search accounts" />
      <Table headers={['Code', 'Account name', 'Type', 'Role', 'Status', '']} empty={!list.length} loading={request.loading}>
        {list.map(row => <tr key={row.id}><td className="code">{row.code}</td><td><strong>{row.name}</strong></td>
          <td>{row.type}</td><td>{roles[row.role] ?? row.role}</td><td><Status value={row.active ? 'Active' : 'Inactive'} /></td>
          <td className="actions"><button className="button secondary small" onClick={() => edit(row)}>Edit</button></td></tr>)}</Table>
    </section></>
}

export function Contacts({ company, revision, open, changed, notify, type }: PageProps & { type: 'Customer' | 'Supplier' }) {
  const path = companyPath(company.id, '/contacts')
  const request = useApi<Contact[]>(path, revision)
  const [term, search] = useState('')
  const list = (request.data ?? []).filter(row => row.type === type && `${row.name} ${row.email ?? ''}`.toLowerCase().includes(term.toLowerCase()))
  const lower = type.toLowerCase()
  const edit = (row?: Contact) => open({ title: (row ? 'Edit ' : 'New ') + lower, content: close =>
    <Form close={close} label={row ? 'Save contact' : 'Create contact'} save={async data => {
      await api(path + (row ? '/' + row.id : ''), row ? 'PUT' : 'POST', {
        type, name: value(data, 'name'), email: optional(data, 'email'), phone: optional(data, 'phone'), address: optional(data, 'address'),
        taxNumber: optional(data, 'taxNumber'), paymentTerms: numeric(data, 'paymentTerms'), creditLimit: numeric(data, 'creditLimit'),
        active: data.get('active') === 'on',
      }); changed(); notify(type + ' saved.')
    }}><div className="form-grid"><Field label={type + ' name'} wide><input name="name" defaultValue={row?.name} required /></Field>
      <Field label="Email"><input name="email" type="email" defaultValue={row?.email} /></Field><Field label="Phone"><input name="phone" type="tel" defaultValue={row?.phone} /></Field>
      <Field label="Tax identification number"><input name="taxNumber" defaultValue={row?.taxNumber} /></Field><Field label="Payment terms (days)"><input name="paymentTerms"
        type="number" min="0" max="3650" defaultValue={row?.paymentTerms ?? 30} required /></Field>
      {type === 'Customer' && <Field label="Credit limit"><input name="creditLimit" type="number" min="0" step=".01" defaultValue={(row?.creditLimit ?? 0) / 100} /></Field>}
      <Field label="Address" wide><textarea name="address" defaultValue={row?.address} rows={2} /></Field>
      <label className="checkbox"><input type="checkbox" name="active" defaultChecked={row?.active ?? true} /> Active contact</label></div></Form> })
  return <><Heading title={type === 'Customer' ? 'Customers' : 'Suppliers'} description={type === 'Customer' ? 'Manage customer contacts and invoicing terms.' : 'Manage supplier contacts and payment terms.'}>
    <button className="button primary" onClick={() => edit()}><Plus size={17} /> New {lower}</button></Heading>
    <ErrorLine error={request.error} /><section className="panel"><SearchInput value={term} change={search} label={'Search ' + lower + 's'} />
    <Table headers={['Name', 'Email', 'Phone', 'Terms', 'Status', '']} empty={!list.length} loading={request.loading}>
      {list.map(row => <tr key={row.id}><td><strong>{row.name}</strong></td><td>{row.email || '—'}</td><td>{row.phone || '—'}</td><td>{row.paymentTerms} days</td>
        <td><Status value={row.active ? 'Active' : 'Inactive'} /></td><td className="actions"><button className="button secondary small" onClick={() => edit(row)}>Edit</button></td></tr>)}
    </Table></section></>
}

export function Products({ company, revision, open, changed, notify }: PageProps) {
  const request = useApi<Product[]>(companyPath(company.id, '/products'), revision)
  const account = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const branches = useApi<Branch[]>(companyPath(company.id, '/branches'), revision)
  const [term, search] = useState('')
  const list = (request.data ?? []).filter(row => `${row.sku} ${row.name}`.toLowerCase().includes(term.toLowerCase()))
  function add() {
    open({ title: 'New product or service', content: close => <Form close={close} label="Create item" save={async data => {
      await api(companyPath(company.id, '/products'), 'POST', { sku: value(data, 'sku'), name: value(data, 'name'),
        category: optional(data, 'category'), barcode: optional(data, 'barcode'), unit: value(data, 'unit'),
        buyPrice: numeric(data, 'buyPrice'), sellPrice: numeric(data, 'sellPrice'), tracked: data.get('tracked') === 'on' })
      changed(); notify('Item created.')
    }}><div className="form-grid"><Field label="Name" wide><input name="name" required /></Field><Field label="SKU"><input name="sku" required /></Field>
      <Field label="Barcode"><input name="barcode" /></Field><Field label="Category"><input name="category" /></Field><Field label="Unit of measure"><input name="unit" defaultValue="unit" required /></Field>
      <Field label="Purchase price"><input name="buyPrice" type="number" min="0" step=".01" defaultValue="0" required /></Field>
      <Field label="Sales price"><input name="sellPrice" type="number" min="0" step=".01" defaultValue="0" required /></Field>
      <label className="checkbox field-wide"><input name="tracked" type="checkbox" /> Track inventory for this item</label></div></Form> })
  }
  function adjust(row: Product) {
    open({ title: 'Adjust stock', detail: row.sku + ' · ' + row.name, content: close => <Form close={close} label="Post adjustment" save={async data => {
      await api(companyPath(company.id, '/stock'), 'POST', { productId: row.id, date: value(data, 'date'), branchId: numeric(data, 'branchId'),
        kind: value(data, 'kind'), quantity: numeric(data, 'quantity'), unitCost: numeric(data, 'unitCost'), offsetAccountId: numeric(data, 'offsetAccountId'),
        memo: value(data, 'memo') })
      changed(); notify('Stock adjustment posted.')
    }}><div className="form-grid"><Field label="Date"><input name="date" type="date" defaultValue={today()} required /></Field>
      <Field label="Branch"><select name="branchId" required>{branches.data?.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}</select></Field>
      <Field label="Movement"><select name="kind"><option>Receipt</option><option>Issue</option></select></Field>
      <Field label="Quantity"><input type="number" name="quantity" min=".0001" step="any" required /></Field>
      <Field label="Unit cost for receipts"><input type="number" name="unitCost" min="0" step=".01" defaultValue={(row.buyPrice ?? 0) / 100} /></Field>
      <Field label="Offset account"><select name="offsetAccountId" required><option value="">Select account</option>{account.data?.filter(item => ['General', 'CostOfSales'].includes(item.role) && item.active)
        .map(item => <option key={item.id} value={item.id}>{item.code} · {item.name}</option>)}</select></Field>
      <Field label="Reason" wide><input name="memo" required /></Field></div></Form> })
  }
  return <><Heading title="Products and services" description="Manage sale and purchase items, stock quantities, and inventory costs.">
    <button className="button primary" onClick={add}><Plus size={17} /> New item</button></Heading>
    <ErrorLine error={request.error || account.error || branches.error} /><section className="panel"><SearchInput value={term} change={search} label="Search items" />
      <Table headers={['SKU', 'Name', 'Type', 'On hand', 'Stock value', 'Sales price', '']} empty={!list.length} loading={request.loading}>
        {list.map(row => <tr key={row.id}><td className="code">{row.sku}</td><td><strong>{row.name}</strong></td>
          <td>{row.tracked ? 'Stock item' : 'Untracked'}</td><td>{row.tracked ? row.onHand + ' ' + row.unit : '—'}</td>
          <td className="amount">{row.tracked ? money(row.stockValue, company.currency) : '—'}</td><td className="amount">{money(row.sellPrice, company.currency)}</td>
          <td className="actions">{row.tracked && <button className="button secondary small" onClick={() => adjust(row)}><ArrowLeftRight size={14} /> Adjust</button>}</td></tr>)}</Table>
    </section></>
}

export function TaxCodes({ company, revision, open, changed, notify }: PageProps) {
  const path = companyPath(company.id, '/tax-codes')
  const request = useApi<Tax[]>(path, revision)
  const accounts = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const taxAccounts = (accounts.data ?? []).filter(row => row.role === 'Tax' && row.active)
  function edit() {
    open({ title: 'New tax code', detail: 'Configure the rate and effective dates used on this company’s documents.', content: close =>
      <Form close={close} label="Create tax code" save={async data => {
        await api(path, 'POST', { code: value(data, 'code'), name: value(data, 'name'), kind: value(data, 'kind'), rate: numeric(data, 'rate'),
          effectiveFrom: value(data, 'effectiveFrom'), effectiveTo: optional(data, 'effectiveTo'), inputAccountId: numeric(data, 'inputAccountId'),
          outputAccountId: numeric(data, 'outputAccountId') })
        changed(); notify('Tax code saved.')
      }}><div className="form-grid"><Field label="Code"><input name="code" required /></Field><Field label="Name"><input name="name" required /></Field>
        <Field label="Tax type"><select name="kind"><option value="Vat">VAT</option><option value="Sscl">SSCL</option><option>Withholding</option><option value="IncomeTax">Income tax</option><option>Other</option></select></Field>
        <Field label="Rate (%)"><input name="rate" type="number" min="0" max="100" step="any" required /></Field>
        <Field label="Effective from"><input name="effectiveFrom" type="date" defaultValue={today()} required /></Field>
        <Field label="Effective to"><input name="effectiveTo" type="date" /></Field>
        <Field label="Input tax account"><select name="inputAccountId" required>{taxAccounts.filter(row => row.type === 'Asset').map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></Field>
        <Field label="Output tax account"><select name="outputAccountId" required>{taxAccounts.filter(row => row.type === 'Liability').map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></Field></div></Form> })
  }
  return <><Heading title="Tax codes" description="Manage effective-dated tax rates and their posting accounts.">
    <button className="button primary" onClick={edit}><Plus size={17} /> New tax code</button></Heading>
    <ErrorLine error={request.error || accounts.error} /><section className="panel">
      <Table headers={['Code', 'Tax name', 'Type', 'Rate', 'Effective from', 'Effective to', '']} empty={!request.data?.length} loading={request.loading}>
        {request.data?.map(row => <tr key={row.id}><td className="code">{row.code}</td><td><strong>{row.name}</strong></td><td>{({ Vat: 'VAT', Sscl: 'SSCL', IncomeTax: 'Income tax' } as Record<string, string>)[row.kind] ?? row.kind}</td>
          <td>{row.rate}%</td><td>{shortDate(row.effectiveFrom)}</td><td>{row.effectiveTo ? shortDate(row.effectiveTo) : '—'}</td>
          <td className="actions"><button className="button secondary small" onClick={() => open({ title: 'End tax rate', content: close =>
            <Form close={close} label="Save end date" save={async data => {
              await api(path + '/' + row.id + '/end', 'PUT', { end: value(data, 'end') }); changed(); notify('Tax rate updated.')
            }}><Field label="Effective to"><input type="date" name="end" defaultValue={row.effectiveTo ?? today()} required /></Field></Form> })}><Clock3 size={14} /> End rate</button></td></tr>)}</Table>
    </section></>
}

export function AuditLog({ company, revision, open }: PageProps) {
  const request = useApi<Audit[]>(companyPath(company.id, '/audit'), revision)
  return <><Heading title="Audit log" description="Review actions and changes recorded for this company." /><ErrorLine error={request.error} />
    <section className="panel"><Table headers={['Timestamp', 'Action', 'Entity', 'Record', '']} empty={!request.data?.length} loading={request.loading}>
      {request.data?.map(row => <tr key={row.id}><td>{new Date(row.timestamp.endsWith('Z') ? row.timestamp : row.timestamp + 'Z').toLocaleString()}</td>
        <td><Status value={row.action} /></td><td>{row.entity}</td><td>#{row.entityId ?? '—'}</td><td className="actions">
          <button className="button secondary small" onClick={() => open({ title: row.action + ' ' + row.entity, content: () =>
            <div className="padded audit-values">{[[row.before, 'Previous'], [row.after, 'New']].filter(([data]) => data).map(([data, label]) => <div key={label}>
              <h3>{label} values</h3><pre>{JSON.stringify(JSON.parse(data!), null, 2)}</pre></div>)}</div> })}>Details</button></td></tr>)}</Table></section></>
}
