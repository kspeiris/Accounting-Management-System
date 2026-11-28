import { useState, type ReactNode } from 'react'
import { ArrowLeft, Check, FilePlus2, Plus, RotateCcw, Trash2 } from 'lucide-react'
import { api, base, companyPath, iso, money, shortDate, today, useApi, type Account, type Branch, type Company, type Contact, type Doc, type DocLine, type DocumentKind, type Due, type Journal, type JournalLine, type Payment, type Product, type Tax } from './api'
import { ErrorLine, Field, Form, Heading, Pagination, Status, Table, numeric, optional, selected, value } from './ui'
import type { PageProps } from './setup'
import { Attachments } from './Banking'
import { DocumentNotes } from './Notes'

const postingAccounts = (accounts: Account[]) => accounts.filter(row => row.active && !['Receivable', 'Payable', 'Inventory', 'FixedAsset', 'AccumulatedDepreciation'].includes(row.role))
const paths: Record<DocumentKind, string> = { Invoice: 'invoices', Bill: 'bills', Expense: 'expenses' }
const names: Record<DocumentKind, string> = { Invoice: 'Sales invoices', Bill: 'Purchase bills', Expense: 'Expenses' }
const choices = (accounts: Account[]) => accounts.map(row => <option key={row.id} value={row.id}>{row.code} · {row.name}</option>)

function CashFlowField({ initial = 'Operating' }: { initial?: string }) {
  return <Field label="Cash flow classification"><select name="cashFlow" defaultValue={initial}>
    <option>Operating</option><option>Investing</option><option>Financing</option>
  </select></Field>
}

type Flow = PageProps & { newRecord: boolean }
function Back({ path, label }: { path: string; label: string }) {
  return <a className="back-link" href={'#' + path}><ArrowLeft size={15} />{label}</a>
}

function ActionDialog({ page, path, title, detail, label, dated = false, destructive = false }: {
  page: PageProps; path: string; title: string; detail: string; label: string; dated?: boolean; destructive?: boolean
}) {
  return <button className={`button ${destructive ? 'secondary' : 'primary'}`} onClick={() => page.open({ title, detail, content: close =>
    <Form close={close} label={label} destructive={destructive} save={async data => {
      await api(companyPath(page.company.id, path), 'POST', dated ? { date: value(data, 'date'), memo: value(data, 'memo') } : undefined)
      page.changed(); page.notify(label + ' completed.')
    }}>{dated && <div className="form-grid"><Field label="Effective date"><input type="date" name="date" defaultValue={today()} required /></Field>
      <Field label="Reason" wide><input name="memo" required /></Field></div>}</Form> })}>
    {destructive ? <RotateCcw size={16} /> : <Check size={16} />}{label}
  </button>
}

function useRows<T>(initial: T[]) {
  const [rows, setRows] = useState(() => initial.map(data => ({ key: crypto.randomUUID(), data })))
  const append = (data: T) => setRows(previous => [...previous, { key: crypto.randomUUID(), data }])
  const remove = (key: string) => setRows(previous => previous.filter(row => row.key !== key))
  return { rows, append, remove }
}

function RowCard({ index, remove, children }: { index: number; remove?: () => void; children: ReactNode }) {
  return <div className="line-card"><div className="line-heading"><strong>Line {index + 1}</strong>
    {remove && <button className="quiet icon-button" type="button" aria-label={`Remove line ${index + 1}`} onClick={remove}><Trash2 size={15} /></button>}</div>
    <div className="form-grid">{children}</div></div>
}

export function JournalRegister(props: Flow) {
  const { company, revision, changed, notify, recordId, newRecord } = props
  const path = companyPath(company.id, '/journals')
  const [page, setPage] = useState(1)
  const list = useApi<Journal[]>(recordId || newRecord ? null : path + '?page=' + page, revision)
  const request = useApi<Journal>(recordId ? path + '/' + recordId : null, revision)
  const accounts = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const branches = useApi<Branch[]>(companyPath(company.id, '/branches'), revision)
  const row = request.data
  const goBack = () => { window.location.hash = 'journals' }
  function journalForm(close: () => void, draft?: Journal) {
    return <JournalForm close={close} initial={draft} save={async data => {
      const saved = await api<Journal>(draft ? path + '/' + draft.id : path, draft ? 'PUT' : 'POST', data)
      changed(); notify('Journal draft saved.')
      if (!draft) window.location.hash = 'journals/' + saved.id
    }} accounts={postingAccounts(accounts.data ?? [])} branches={branches.data ?? []} />
  }
  if (newRecord) return <><Back path="journals" label="Journal entries" /><Heading title="New journal entry" description="Record balanced debit and credit lines. Posting is a separate action." />
    <ErrorLine error={accounts.error || branches.error} /><section className="panel in-page-form">{journalForm(goBack)}</section></>
  if (recordId) return <><Back path="journals" label="Journal entries" /><ErrorLine error={request.error || accounts.error} />
    {request.loading && <div className="loading">Loading journal…</div>}
    {row && <><Heading title={row.number} description={row.memo}>
      {row.status === 'Draft' && <button className="button secondary" onClick={() => props.open({
        title: 'Edit journal draft', wide: true, content: close => journalForm(close, row),
      })}>Edit draft</button>}
      {(row.status === 'Draft' || row.status === 'Approved') && <>
        {row.status === 'Draft' && <ActionDialog page={props} path={`/journals/${row.id}/approve`} title="Approve journal" detail="Mark this journal as reviewed." label="Approve" />}
        <ActionDialog page={props} path={`/journals/${row.id}/void`} title="Void journal draft" detail="Keep this draft for audit history and exclude it from posting." label="Void draft" dated destructive />
        <ActionDialog page={props} path={`/journals/${row.id}/post`} title="Post journal" detail="The journal will appear in the general ledger and financial reports." label="Post journal" /></>}
      {row.status === 'Posted' && row.source === 'Manual' && <ActionDialog page={props} path={`/journals/${row.id}/reverse`} title="Reverse journal" detail="Create a new entry with the debits and credits swapped." label="Reverse journal" dated destructive />}
    </Heading>
      <section className="panel"><dl className="detail-grid">
        <div><dt>Posting date</dt><dd>{shortDate(row.date)}</dd></div><div><dt>Source</dt><dd>{row.source}</dd></div>
        <div><dt>Reference</dt><dd>{row.reference ?? '—'}</dd></div><div><dt>Status</dt><dd><Status value={row.status} /></dd></div>
        <div><dt>Cash flow classification</dt><dd>{row.cashFlow}</dd></div>
      </dl><Table headers={['Account', 'Description', 'Debit', 'Credit']}>
        {row.lines.map((line, index) => <tr key={index}><td>{accounts.data?.find(item => item.id === line.accountId)?.name ?? line.accountId}</td>
          <td>{line.memo ?? '—'}</td><td className="amount">{money(line.debit, company.currency)}</td><td className="amount">{money(line.credit, company.currency)}</td></tr>)}
        <tr className="total-row"><td>Total</td><td /><td>{money(row.lines.reduce((total, line) => total + line.debit, 0), company.currency)}</td>
          <td>{money(row.lines.reduce((total, line) => total + line.credit, 0), company.currency)}</td></tr>
      </Table></section><Attachments {...props} owner="journals" id={row.id} /></>}
  </>
  return <><Heading title="Journal entries" description="Review, post, and reverse the entries that make up your general ledger.">
    <a href="#journals/new" className="button primary"><Plus size={17} /> New journal</a></Heading>
    <ErrorLine error={list.error} /><section className="panel"><Table headers={['Journal', 'Date', 'Description', 'Source', 'Status', 'Debits']} loading={list.loading} empty={!list.data?.length}>
      {list.data?.map(item => <tr key={item.id}><td><a className="text-link" href={`#journals/${item.id}`}>{item.number}</a></td>
        <td>{shortDate(item.date)}</td><td>{item.memo}</td><td>{item.source}</td><td><Status value={item.status} /></td><td className="amount">{money(item.lines.reduce((sum, line) => sum + line.debit, 0), company.currency)}</td></tr>)}
    </Table><Pagination page={page} setPage={setPage} count={list.data?.length ?? 0} /></section></>
}

function JournalForm({ save, close, accounts, branches, initial }: {
  save: (data: unknown) => Promise<void>; close: () => void; accounts: Account[]; branches: Branch[]
  initial?: Journal
}) {
  const lines = useRows<JournalLine | null>(initial?.lines ?? [null, null])
  return <Form close={close} closeOnSave={Boolean(initial)} label="Save draft" save={data => save({
    date: value(data, 'date'), branchId: numeric(data, 'branchId'), memo: value(data, 'memo'), reference: optional(data, 'reference'), cashFlow: value(data, 'cashFlow'),
    lines: lines.rows.map(({ key }) => ({ accountId: numeric(data, 'account' + key), memo: optional(data, 'memo' + key),
      debit: numeric(data, 'debit' + key), credit: numeric(data, 'credit' + key) })),
  })}>
    <div className="form-grid"><Field label="Posting date"><input type="date" name="date" defaultValue={initial?.date ?? today()} required /></Field>
      <Field label="Branch"><select name="branchId" defaultValue={initial?.branchId} required>{branches.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></Field>
      <Field label="Description" wide><input name="memo" defaultValue={initial?.memo} required /></Field>
      <Field label="Reference"><input name="reference" defaultValue={initial?.reference} /></Field><CashFlowField initial={initial?.cashFlow} /></div>
    <div className="line-editor">{lines.rows.map(({ key, data }, index) => <RowCard key={key} index={index} remove={lines.rows.length > 2 ? () => lines.remove(key) : undefined}>
      <Field label="Account"><select name={'account' + key} defaultValue={data?.accountId ?? ''} required><option value="">Choose account</option>{choices(accounts)}</select></Field>
      <Field label="Memo"><input name={'memo' + key} defaultValue={data?.memo} /></Field>
      <Field label="Debit"><input name={'debit' + key} type="number" min="0" step=".01" defaultValue={data?.debit ? data.debit / 100 : ''} /></Field>
      <Field label="Credit"><input name={'credit' + key} type="number" min="0" step=".01" defaultValue={data?.credit ? data.credit / 100 : ''} /></Field>
    </RowCard>)}</div><button type="button" className="button secondary" onClick={() => lines.append(null)}><Plus size={16} /> Add journal line</button>
  </Form>
}

function status(row: Doc) {
  if (row.status !== 'Posted' || row.type === 'Expense') return row.status
  if (row.paid === row.total) return 'Paid'
  if (row.paid + row.credited === row.total) return 'Settled'
  if (row.dueDate < today()) return 'Overdue'
  return row.paid ? 'Partially paid' : row.credited ? 'Partially credited' : 'Posted'
}

export function DocumentRegister(props: Flow & { kind: DocumentKind }) {
  const { company, revision, changed, notify, open, recordId, newRecord, kind } = props
  const path = companyPath(company.id, '/documents')
  const [page, setPage] = useState(1)
  const list = useApi<Doc[]>(recordId || newRecord ? null : path + '?type=' + kind + '&page=' + page, revision)
  const request = useApi<Doc>(recordId ? path + '/' + recordId : null, revision)
  const accounts = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const branches = useApi<Branch[]>(companyPath(company.id, '/branches'), revision)
  const contacts = useApi<Contact[]>(companyPath(company.id, '/contacts'), revision)
  const taxes = useApi<Tax[]>(companyPath(company.id, '/tax-codes'), revision)
  const products = useApi<Product[]>(companyPath(company.id, '/products'), revision)
  const slug = paths[kind]
  const title = names[kind]
  const lower = kind.toLowerCase()
  const row = request.data?.type === kind ? request.data : null
  const contactList = (contacts.data ?? []).filter(item => item.type === (kind === 'Invoice' ? 'Customer' : 'Supplier'))
  const accountList = accounts.data ?? []
  function form(close: () => void, doc?: Doc) {
    return <DocumentForm close={close} initial={doc} kind={kind} contacts={contactList} branches={branches.data ?? []} accounts={accountList}
      taxes={taxes.data ?? []} products={products.data ?? []} save={async data => {
        const saved = await api<Doc>(doc ? path + '/' + doc.id : path, doc ? 'PUT' : 'POST', data)
        changed(); notify(kind + ' draft saved.')
        if (!doc) window.location.hash = slug + '/' + saved.id
      }} />
  }
  const error = list.error || request.error || accounts.error || branches.error || contacts.error || taxes.error || products.error
  if (newRecord) return <><Back path={slug} label={title} /><Heading title={'New ' + lower} description="Enter document details and save a draft before posting." />
    <ErrorLine error={error} /><section className="panel in-page-form">{form(() => { window.location.hash = slug })}</section></>
  if (recordId) return <><Back path={slug} label={title} /><ErrorLine error={error || (request.data && !row ? 'Document not found in this register.' : null)} />
    {request.loading && <div className="loading">Loading document…</div>}
    {row && <><Heading title={row.number} description={contactList.find(item => item.id === row.contactId)?.name ?? kind}>
      {row.status === 'Draft' && <button className="button secondary" onClick={() => open({ title: 'Edit ' + lower, wide: true, content: close => form(close, row) })}>Edit draft</button>}
      {row.journalId && <a className="button secondary" href={'#journals/' + row.journalId}>View journal</a>}
      {row.journalId && <a className="button secondary" href={base + path + '/' + row.id + '/pdf'}>Download PDF</a>}
      {row.status === 'Draft' && <ActionDialog page={props} path={`/documents/${row.id}/approve`} title={'Approve ' + lower} detail="Mark this draft as reviewed." label="Approve" />}
      {(row.status === 'Draft' || row.status === 'Approved') && <ActionDialog page={props} path={`/documents/${row.id}/post`} title={'Post ' + lower}
        detail="Posting updates the general ledger and any related balances." label={'Post ' + lower} />}
      {row.status !== 'Void' && <ActionDialog page={props} path={`/documents/${row.id}/void`} title={'Void ' + lower} detail="This records the reason and reverses any posted amounts where eligible." label={'Void ' + lower} dated destructive />}
    </Heading>
      <section className="panel"><dl className="detail-grid">
        <div><dt>Document date</dt><dd>{shortDate(row.date)}</dd></div><div><dt>Due date</dt><dd>{shortDate(row.dueDate)}</dd></div>
        <div><dt>Status</dt><dd><Status value={status(row)} /></dd></div><div><dt>Reference</dt><dd>{row.reference ?? '—'}</dd></div>
        <div><dt>Branch</dt><dd>{branches.data?.find(item => item.id === row.branchId)?.name ?? '—'}</dd></div>
        {kind !== 'Expense' && <div><dt>Allocated payments</dt><dd>{money(row.paid, company.currency)}</dd></div>}
        {kind !== 'Expense' && <><div><dt>Credits and adjustments</dt><dd>{money(row.credited, company.currency)}</dd></div>
          <div><dt>Outstanding</dt><dd>{money(row.status === 'Posted' ? row.total - row.paid - row.credited : 0, company.currency)}</dd></div></>}
      </dl>
      <Table headers={['Description', 'Account', 'Quantity', 'Unit price', 'Net', 'Tax']}>{row.lines.map((line, index) =>
        <tr key={index}><td>{line.description}</td><td>{accountList.find(item => item.id === line.accountId)?.name ?? '—'}</td>
          <td>{line.quantity}</td><td className="amount">{money(line.unitPrice, company.currency)}</td>
          <td className="amount">{money(line.net, company.currency)}</td><td className="amount">{money(line.tax, company.currency)}</td></tr>)}</Table>
      <dl className="detail-grid document-total"><div><dt>Subtotal</dt><dd>{money(row.net, company.currency)}</dd></div>
        <div><dt>Tax</dt><dd>{money(row.tax, company.currency)}</dd></div><div><dt>Total</dt><dd>{money(row.total, company.currency)}</dd></div></dl>
      {row.notes && <div className="padded">{row.notes}</div>}</section>
      {row.journalId && kind !== 'Expense' && <DocumentNotes {...props} document={row} />}
      <Attachments {...props} owner="documents" id={row.id} /></>}
  </>
  return <><Heading title={title} description={kind === 'Invoice' ? 'Create, post, and track invoices issued to customers.' :
    kind === 'Bill' ? 'Record purchases and manage amounts owed to suppliers.' : 'Record expenses paid from cash or bank accounts.'}>
    <a className="button primary" href={`#${slug}/new`}><Plus size={17} /> New {lower}</a></Heading>
    <ErrorLine error={error} /><section className="panel"><Table headers={['Number', 'Date', 'Contact', 'Due date', 'Status', 'Total']}
      loading={list.loading} empty={!list.data?.length}>
      {list.data?.map(item => <tr key={item.id}><td><a className="text-link" href={`#${slug}/${item.id}`}>{item.number}</a></td><td>{shortDate(item.date)}</td>
        <td>{contactList.find(person => person.id === item.contactId)?.name ?? '—'}</td><td>{shortDate(item.dueDate)}</td>
        <td><Status value={status(item)} /></td><td className="amount">{money(item.total, company.currency)}</td></tr>)}
    </Table><Pagination page={page} setPage={setPage} count={list.data?.length ?? 0} /></section></>
}

function DocumentForm({ close, initial, kind, contacts, branches, accounts, taxes, products, save }: {
  close: () => void; initial?: Doc; kind: DocumentKind; contacts: Contact[]; branches: Branch[]; accounts: Account[]; taxes: Tax[]; products: Product[];
  save: (data: unknown) => Promise<void>
}) {
  const lines = useRows<DocLine | null>(initial?.lines ?? [null])
  const expense = kind === 'Expense'
  const [date, setDate] = useState(initial?.date ?? today())
  const [due, setDue] = useState(initial?.dueDate ?? today())
  const [person, setPerson] = useState(initial?.contactId ? String(initial.contactId) : '')
  function updateDue(date: string, id: string) {
    if (!date) { setDue(''); return }
    const result = new Date(date + 'T00:00:00')
    result.setDate(result.getDate() + (expense ? 0 : contacts.find(row => row.id === Number(id))?.paymentTerms ?? 0))
    setDue(iso(result))
  }
  return <Form close={close} closeOnSave={Boolean(initial)} label="Save draft" save={fields => save({
    type: kind, date: value(fields, 'date'), dueDate: value(fields, 'dueDate'), branchId: numeric(fields, 'branchId'),
    contactId: selected(fields, 'contactId'), cashAccountId: selected(fields, 'cashAccountId'), reference: optional(fields, 'reference'), notes: optional(fields, 'notes'),
    cashFlow: value(fields, 'cashFlow'),
    lines: lines.rows.map(({ key }) => ({ description: value(fields, 'description' + key), accountId: numeric(fields, 'account' + key),
      productId: selected(fields, 'product' + key), taxCodeId: selected(fields, 'tax' + key), quantity: numeric(fields, 'quantity' + key),
      unitPrice: numeric(fields, 'price' + key), discount: numeric(fields, 'discount' + key), taxInclusive: fields.get('inclusive' + key) === 'on' })),
  })}>
    <div className="form-grid"><Field label={kind === 'Invoice' ? 'Customer' : 'Supplier'}><select name="contactId" value={person} required={!expense}
      onChange={e => { setPerson(e.target.value); updateDue(date, e.target.value) }}><option value="">{expense ? 'None' : 'Choose contact'}</option>{contacts.filter(row => row.active || row.id === initial?.contactId)
        .map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></Field>
      <Field label="Branch"><select name="branchId" defaultValue={initial?.branchId} required>{branches.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></Field>
      <Field label="Document date"><input type="date" name="date" value={date} required onChange={e => { setDate(e.target.value); updateDue(e.target.value, person) }} /></Field>
      <Field label="Due date"><input type="date" name="dueDate" value={due} min={date} onChange={e => setDue(e.target.value)} required /></Field>
      {expense && <Field label="Paid from"><select name="cashAccountId" defaultValue={initial?.cashAccountId} required><option value="">Select cash or bank account</option>
        {choices(accounts.filter(row => row.active && row.role === 'Cash'))}</select></Field>}
      <Field label="Reference"><input name="reference" defaultValue={initial?.reference} /></Field>
      <CashFlowField initial={initial?.cashFlow} />
      <Field label="Notes" wide><textarea name="notes" defaultValue={initial?.notes} rows={2} /></Field>
    </div>
    <div className="line-editor">{lines.rows.map(({ key, data }, index) => <RowCard key={key} index={index} remove={lines.rows.length > 1 ? () => lines.remove(key) : undefined}>
      <DocumentLineFields prefix={key} initial={data} kind={kind} accounts={accounts} taxes={taxes} products={products} date={date} />
    </RowCard>)}</div><button className="button secondary" type="button" onClick={() => lines.append(null)}><Plus size={16} /> Add line</button>
  </Form>
}

function DocumentLineFields({ prefix, initial, kind, accounts, taxes, products, date }: {
  prefix: string; initial: DocLine | null; kind: DocumentKind; accounts: Account[]; taxes: Tax[]; products: Product[]; date: string
}) {
  const [product, setProduct] = useState(initial?.productId ?? 0)
  const [description, setDescription] = useState(initial?.description ?? '')
  const [price, setPrice] = useState(initial ? String(initial.unitPrice / 100) : '')
  const [account, setAccount] = useState(initial?.accountId ?? 0)
  const item = products.find(row => row.id === product)
  const eligible = accounts.filter(row => row.active && (kind === 'Invoice' ? row.type === 'Revenue' :
    item?.tracked ? row.role === 'Inventory' : ['Asset', 'Expense'].includes(row.type) && ['General', 'CostOfSales'].includes(row.role)))
  return <>
    <Field label="Item"><select name={'product' + prefix} value={product || ''} onChange={e => {
      const next = products.find(item => item.id === Number(e.target.value))
      setProduct(next?.id ?? 0)
      if (next) {
        setDescription(next.name); setPrice(String((kind === 'Invoice' ? next.sellPrice : next.buyPrice) / 100))
        if (next.tracked && kind === 'Bill') setAccount(accounts.find(row => row.role === 'Inventory')?.id ?? 0)
        else if (next.tracked && kind === 'Invoice' && !account) setAccount(accounts.find(row => row.type === 'Revenue')?.id ?? 0)
      }
    }}><option value="">Custom line</option>{products.filter(row => kind !== 'Expense' || !row.tracked).map(row =>
      <option key={row.id} value={row.id}>{row.sku} · {row.name}</option>)}</select></Field>
    <Field label="Account"><select name={'account' + prefix} value={eligible.some(row => row.id === account) ? account : ''} onChange={e => setAccount(Number(e.target.value))} required>
      <option value="">Choose account</option>{choices(eligible)}</select></Field>
    <Field label="Description" wide><input name={'description' + prefix} value={description} onChange={e => setDescription(e.target.value)} required /></Field>
    <Field label="Quantity"><input type="number" name={'quantity' + prefix} min=".0001" step="any" defaultValue={initial?.quantity ?? 1} required /></Field>
    <Field label="Unit price"><input type="number" name={'price' + prefix} min="0" step=".01" value={price} onChange={e => setPrice(e.target.value)} required /></Field>
    <Field label="Discount (%)"><input type="number" name={'discount' + prefix} min="0" max="100" step="any" defaultValue={initial?.discount ?? 0} /></Field>
    <Field label="Tax code"><select name={'tax' + prefix} defaultValue={initial?.taxCodeId ?? ''}><option value="">No tax code</option>
      {taxes.filter(row => ['Vat', 'Other'].includes(row.kind) && row.effectiveFrom <= date && (!row.effectiveTo || row.effectiveTo >= date)).map(row => <option key={row.id} value={row.id}>{row.code} · {row.rate}%</option>)}</select></Field>
    <label className="checkbox field-wide"><input type="checkbox" name={'inclusive' + prefix} defaultChecked={initial?.taxInclusive} /> Price includes tax</label>
  </>
}

export function PaymentRegister(props: PageProps & { type: 'Customer' | 'Supplier' }) {
  const { company, revision, changed, notify, open, type } = props
  const [page, setPage] = useState(1)
  const [attachment, setAttachment] = useState<number>()
  const path = companyPath(company.id, '/payments')
  const request = useApi<Payment[]>(path + '?type=' + type + '&page=' + page, revision)
  const contacts = useApi<Contact[]>(companyPath(company.id, '/contacts'), revision)
  const accounts = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const people = contacts.data?.filter(row => row.type === type) ?? []
  const list = (request.data ?? []).filter(row => people.some(person => person.id === row.contactId))
  const customer = type === 'Customer'
  function record() {
    open({ title: customer ? 'Record customer payment' : 'Record supplier payment', wide: true, content: close =>
      <PaymentForm company={company} contacts={people.filter(row => row.active)} accounts={accounts.data?.filter(row => row.active && row.role === 'Cash') ?? []}
        close={close} save={async input => { await api(path, 'POST', input); changed(); notify('Payment posted.') }} /> })
  }
  return <><Heading title={type + ' payments'} description={customer ? 'Allocate cash and bank receipts to posted invoices.' : 'Allocate cash and bank payments to posted bills.'}>
    <button className="button primary" onClick={record}><Plus size={17} /> Record payment</button></Heading>
    <ErrorLine error={request.error || contacts.error || accounts.error} />
    <section className="panel"><Table headers={['Payment', 'Date', type, 'Method', 'Total', 'Status', '']} empty={!list.length} loading={request.loading || contacts.loading}>
      {list.map(item => <tr key={item.id}><td><a className="text-link" href={`#journals/${item.journalId}`}>{item.number}</a></td><td>{shortDate(item.date)}</td>
        <td>{people.find(row => row.id === item.contactId)?.name}</td><td>{item.method}</td><td className="amount">{money(item.total, company.currency)}</td>
        <td><Status value={item.reversedDate ? 'Reversed' : 'Posted'} /></td><td className="actions"><div className="row-actions">
          <a className="button secondary small" href={base + path + '/' + item.id + '/pdf'}>Receipt PDF</a>
          <button className="button secondary small" onClick={() => setAttachment(attachment === item.id ? undefined : item.id)}>Files</button>
          {!item.reversedDate && <ActionDialog page={props}
            path={`/payments/${item.id}/reverse`} title="Reverse payment" detail="The reversal will reopen the allocated balances." label="Reverse payment" dated destructive />}</div></td></tr>)}
    </Table><Pagination page={page} setPage={setPage} count={request.data?.length ?? 0} /></section>
    {attachment && <Attachments {...props} owner="payments" id={attachment} />}</>
}

function PaymentForm({ company, contacts, accounts, close, save }: {
  company: Company; contacts: Contact[]; accounts: Account[]; close: () => void; save: (data: unknown) => Promise<void>
}) {
  const [contact, setContact] = useState('')
  const [date, setDate] = useState(today())
  const [key] = useState(() => crypto.randomUUID())
  const items = useApi<Due[]>(contact && date ? companyPath(company.id, `/open-items?asOf=${date}&contact=${contact}`) : null)
  return <Form close={close} label="Post payment" save={data => save({
    date, key, contactId: Number(contact), cashAccountId: numeric(data, 'cashAccountId'), method: value(data, 'method'),
    reference: optional(data, 'reference'), cashFlow: value(data, 'cashFlow'),
    allocations: (items.data ?? []).map(item => ({ documentId: item.id, amount: numeric(data, 'allocation' + item.id) })).filter(row => row.amount > 0),
  })}>
    <div className="form-grid"><Field label="Contact"><select name="contactId" value={contact} onChange={e => setContact(e.target.value)} required>
      <option value="">Choose contact</option>{contacts.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></Field>
      <Field label="Payment date"><input type="date" value={date} onChange={e => setDate(e.target.value)} required /></Field>
      <Field label="Cash or bank account"><select name="cashAccountId" required><option value="">Choose account</option>{choices(accounts)}</select></Field>
      <Field label="Payment method"><select name="method"><option>Bank transfer</option><option>Cash</option><option>Cheque</option><option>Card</option><option>Other</option></select></Field>
      <Field label="Reference"><input name="reference" /></Field><CashFlowField />
    </div>
    <ErrorLine error={items.error} />
    {contact && <div className="line-editor" key={contact + date}><h3><FilePlus2 size={16} /> Allocate payment</h3>
      {items.loading ? <div className="loading">Loading outstanding items…</div> : items.data?.length ? items.data.map(item =>
        <div className="allocation" key={item.id}><div><strong>{item.number}</strong><small>{money(item.outstanding, company.currency)} outstanding</small></div>
          <Field label="Amount to allocate"><input type="number" min="0" max={item.outstanding / 100} step=".01" name={'allocation' + item.id} /></Field></div>)
        : <p className="muted">No open documents for this contact and date.</p>}</div>}
  </Form>
}
