import { useState } from 'react'
import { Check, FileUp, Landmark, Paperclip, Plus } from 'lucide-react'
import { api, base, companyPath, money, shortDate, today, useApi, type Account } from './api'
import { ErrorLine, Field, Form, Heading, Status, Table, numeric, value } from './ui'
import type { PageProps } from './setup'

type BankLine = { id: number; date: string; reference: string; description: string; amount: number; journalLineId?: number; reconciliationId?: number }
type Choice = { id: number; journalId: number; number: string; date: string; memo: string; amount: number }
type Reconciliation = { id: number; cashAccountId: number; date: string; matchedCount: number; statementBalance: number; bookBalance: number; outstanding: number }
type Attachment = { id: number; name: string; size: number }

export function Attachments({ company, revision, changed, open, notify, owner, id }: PageProps & { owner: string; id: number }) {
  const path = companyPath(company.id, `/${owner}/${id}/attachments`)
  const files = useApi<Attachment[]>(path, revision)
  return <section className="panel section-gap">
    <div className="panel-head"><div><h2>Attachments</h2><p>Files saved with this record</p></div>
      <button className="button secondary small" onClick={() => open({ title: 'Attach a file', detail: 'PDF, JPEG, PNG, CSV, or XLSX up to 8 MB.',
        content: close => <Form close={close} label="Upload file" save={async data => {
          await api(path, 'POST', data); changed(); notify('Attachment uploaded.')
        }}><Field label="File"><input type="file" name="file" accept=".pdf,.jpg,.jpeg,.png,.csv,.xlsx" required /></Field></Form> })}>
        <Paperclip size={14} /> Attach file</button></div>
    <div className="padded"><ErrorLine error={files.error} />
      {files.data?.length ? <ul className="file-list">{files.data.map(file => <li key={file.id}>
        <a className="text-link" href={base + companyPath(company.id, '/attachments/' + file.id)}>{file.name}</a>
        <small>{Math.max(1, Math.ceil(file.size / 1024))} KB</small></li>)}</ul> : <span className="muted">{files.loading ? 'Loading files…' : 'No files attached.'}</span>}
    </div>
  </section>
}

export function Banking(props: PageProps) {
  const { company, revision, changed, open, notify } = props
  const [accountId, select] = useState<number>()
  const cashAccounts = useApi<Account[]>(companyPath(company.id, '/accounts'), revision)
  const cash = cashAccounts.data?.filter(row => row.active && row.role === 'Cash') ?? []
  const selected = cash.find(row => row.id === accountId) ?? cash[0]
  const path = companyPath(company.id, '/bank-lines')
  const args = '?account=' + selected?.id
  const lines = useApi<BankLine[]>(selected ? path + args : null, revision)
  const candidates = useApi<Choice[]>(selected ? path + '/candidates' + args : null, revision)
  const history = useApi<Reconciliation[]>(companyPath(company.id, '/bank-reconciliations'), revision)
  const [attachmentId, setAttachmentId] = useState<number>()
  function importCsv(account: Account) {
    open({ title: 'Import bank statement', detail: account.name, content: close =>
      <Form close={close} label="Import statement" save={async fields => {
        const result = await api<{ imported: number }>(path + '/import?account=' + account.id, 'POST', fields)
        changed(); notify(`${result.imported} statement lines imported.`)
      }}><Field label="UTF-8 CSV file"><input name="file" type="file" accept=".csv" required /></Field>
        <p className="muted inline-note">Use the columns <code>date,reference,description,amount</code>. Each line needs a unique bank reference, a YYYY-MM-DD date, and a signed amount.</p>
      </Form> })
  }
  function match(line: BankLine) {
    const options = candidates.data?.filter(row => row.amount === line.amount) ?? []
    open({ title: 'Match statement line', detail: line.description + ' · ' + money(line.amount, company.currency), content: close =>
      <Form close={close} label={line.journalLineId ? 'Remove match' : 'Match ledger entry'} save={async fields => {
        await api(path + '/' + line.id + '/match', 'PUT', { journalLineId: line.journalLineId ? null : numeric(fields, 'journalLineId') })
        changed(); notify('Statement line updated.')
      }}>{!line.journalLineId && <Field label="Posted bank movement"><select name="journalLineId" required><option value="">{options.length ? 'Select a match' : 'No matching posted amounts'}</option>
        {options.map(row => <option key={row.id} value={row.id}>{row.number} · {shortDate(row.date)} · {row.memo}</option>)}</select></Field>}</Form> })
  }
  function complete(account: Account) {
    open({ title: 'Complete bank reconciliation', detail: account.name, content: close =>
      <Form close={close} label="Complete reconciliation" save={async fields => {
        await api(companyPath(company.id, '/bank-reconciliations'), 'POST', {
          cashAccountId: account.id, date: value(fields, 'date'), statementBalance: numeric(fields, 'balance'),
        })
        changed(); notify('Bank reconciliation completed.')
      }}><div className="form-grid">
        <Field label="Statement closing date"><input type="date" name="date" defaultValue={today()} required /></Field>
        <Field label="Statement closing balance"><input name="balance" type="number" step=".01" required /></Field>
      </div><p className="muted inline-note">Match all imported lines through this date. Subsequent postings to this account must use a later date.</p></Form> })
  }
  return <><Heading title="Bank reconciliation" description="Import statement lines and match them to posted cash and bank movements.">
    <a className="button secondary" href="#journals/new"><Plus size={16} /> Record bank movement</a>
    {selected && <><button className="button secondary" onClick={() => importCsv(selected)}><FileUp size={16} /> Import statement</button>
      <button className="button primary" onClick={() => complete(selected)}><Check size={16} /> Complete reconciliation</button></>}
  </Heading>
    <ErrorLine error={cashAccounts.error || lines.error || candidates.error || history.error} />
    <section className="panel"><div className="table-tools bank-tools"><Field label="Cash or bank account"><select value={selected?.id ?? ''} onChange={event => {
      select(Number(event.target.value)); setAttachmentId(undefined)
    }}>{cash.map(row => <option key={row.id} value={row.id}>{row.code} · {row.name}</option>)}</select></Field>
      <a className="text-link" href="#reports/bank-reconciliations">Reconciliation report</a></div>
      <Table headers={['Date', 'Bank reference', 'Description', 'Amount', 'Status', '']} empty={!lines.data?.length} loading={lines.loading || cashAccounts.loading}>
        {lines.data?.map(row => <tr key={row.id}><td>{shortDate(row.date)}</td><td className="code">{row.reference}</td><td>{row.description}</td>
          <td className="amount">{money(row.amount, company.currency)}</td><td><Status value={row.reconciliationId ? 'Completed' : row.journalLineId ? 'Matched' : 'Unmatched'} /></td>
          <td className="actions"><div className="row-actions"><button type="button" className="button secondary small" onClick={() => setAttachmentId(attachmentId === row.id ? undefined : row.id)}
            aria-label={'Attachments for ' + row.reference}><Paperclip size={14} /></button>
            {!row.reconciliationId && <button className="button secondary small" onClick={() => match(row)}>{row.journalLineId ? 'Unmatch' : 'Match'}</button>}</div></td></tr>)}
      </Table>
    </section>
    {attachmentId && <Attachments {...props} owner="bank-lines" id={attachmentId} />}
    <section className="panel section-gap"><div className="panel-head"><div><h2>Reconciliation history</h2><p>Completed periods for the selected account</p></div>
      <span className="panel-icon"><Landmark size={17} /></span></div>
      <Table headers={['Date', 'Statement balance', 'Book balance', 'Uncleared', 'Matches']} loading={history.loading}
        empty={!history.data?.some(row => row.cashAccountId === selected?.id)}>
        {history.data?.filter(row => row.cashAccountId === selected?.id).slice().reverse().map(row => <tr key={row.id}><td>{shortDate(row.date)}</td>
          <td className="amount">{money(row.statementBalance, company.currency)}</td><td className="amount">{money(row.bookBalance, company.currency)}</td>
          <td className="amount">{money(row.outstanding, company.currency)}</td><td>{row.matchedCount}</td></tr>)}
      </Table>
    </section></>
}
