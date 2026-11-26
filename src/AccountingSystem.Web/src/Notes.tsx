import { useState } from 'react'
import { Plus, RotateCcw } from 'lucide-react'
import { api, base, companyPath, money, shortDate, today, useApi, type Doc, type Product } from './api'
import { ErrorLine, Field, Form, Heading, Status, Table, numeric, optional, value } from './ui'
import type { PageProps } from './setup'

type SourceNote = { id: number; documentId: number; journalId: number; number: string; date: string; reason: string; amount: number; reversedDate?: string }
type NoteKind = 'Invoice' | 'Bill'
const typeName = (kind: NoteKind) => kind === 'Invoice' ? 'credit note' : 'debit note'
const documentPath = (kind: NoteKind) => kind === 'Invoice' ? 'invoices' : 'bills'

export function DocumentNotes(props: PageProps & { document: Doc }) {
  const { company, document, revision, open, changed, notify } = props
  const request = useApi<SourceNote[]>(companyPath(company.id, '/notes?document=' + document.id), revision)
  const products = useApi<Product[]>(document.type === 'Bill' ? companyPath(company.id, '/products') : null, revision)
  const kind = document.type as NoteKind
  const name = typeName(kind)
  const eligible = document.lines.filter(line => line.net > 0 && (kind === 'Invoice' || !line.productId ||
    products.data?.some(product => product.id === line.productId && !product.tracked)))
  return <section className="panel section-gap"><div className="panel-head"><div><h2>{kind === 'Invoice' ? 'Credit notes' : 'Debit notes'}</h2><p>Posted price adjustments applied to this document</p></div>
    {document.status === 'Posted' && document.total > document.paid + document.credited && eligible.length > 0 &&
      <button className="button secondary" onClick={() => open({ title: 'New ' + name, detail: 'Enter the adjustment before tax. The associated tax is calculated from the original document.',
        wide: true, content: close => <NoteForm close={close} initial={document} eligible={eligible} currency={company.currency} save={async input => {
          const result = await api<SourceNote>(companyPath(company.id, '/documents/' + document.id + '/notes'), 'POST', input)
          changed(); notify(result.number + ' posted.')
        }} /> })}><Plus size={16} /> New {name}</button>}
  </div><ErrorLine error={request.error || products.error} /><NoteTable {...props} kind={kind} notes={request.data ?? []} loading={request.loading} /></section>
}

function NoteForm({ close, initial, eligible, currency, save }: { close: () => void; initial: Doc; eligible: Doc['lines']; currency: string; save: (input: unknown) => Promise<void> }) {
  const [key] = useState(() => crypto.randomUUID())
  return <Form close={close} label="Post adjustment" save={fields => save({
    date: value(fields, 'date'), reason: value(fields, 'reason'), reference: optional(fields, 'reference'), key,
    lines: eligible.map(line => ({ documentLineId: line.id, net: numeric(fields, 'net-' + line.id) })).filter(line => line.net > 0),
  })}><div className="form-grid">
    <Field label="Effective date"><input type="date" name="date" min={initial.date} defaultValue={initial.date > today() ? initial.date : today()} required /></Field>
    <Field label="Reference"><input name="reference" /></Field>
    <Field label="Reason" wide><input name="reason" required /></Field></div>
    <div className="line-editor">{eligible.map(line => <div className="allocation" key={line.id}><div><strong>{line.description}</strong>
      <small>{money(line.net, currency)} original net</small></div>
      <Field label="Net adjustment"><input name={'net-' + line.id} type="number" min="0" max={line.net / 100} step=".01" /></Field></div>)}</div>
  </Form>
}

export function NotesRegister(props: PageProps & { kind: NoteKind }) {
  const { company, revision, kind } = props
  const request = useApi<SourceNote[]>(companyPath(company.id, '/notes?type=' + kind), revision)
  return <><Heading title={kind === 'Invoice' ? 'Credit notes' : 'Debit notes'} description="Review adjustments posted against original documents.">
    <a className="button secondary" href={'#' + documentPath(kind)}>{kind === 'Invoice' ? 'Open sales invoices' : 'Open purchase bills'}</a></Heading>
    <ErrorLine error={request.error} /><section className="panel"><NoteTable {...props} notes={request.data ?? []} loading={request.loading} /></section></>
}

function NoteTable({ company, notes, kind, open, changed, notify, loading }: PageProps & { notes: SourceNote[]; kind: NoteKind; loading: boolean }) {
  return <Table headers={['Number', 'Date', 'Reason', 'Amount', 'Status', '']} loading={loading} empty={!notes.length}>
    {notes.map(row => <tr key={row.id}><td><a className="text-link" href={`#journals/${row.journalId}`}>{row.number}</a></td>
      <td>{shortDate(row.date)}</td><td>{row.reason}</td><td className="amount">{money(row.amount, company.currency)}</td>
      <td><Status value={row.reversedDate ? 'Reversed' : 'Posted'} /></td><td className="actions"><div className="row-actions">
        <a className="button secondary small" href={base + companyPath(company.id, '/notes/' + row.id + '/pdf')}>PDF</a>
        <a className="button secondary small" href={`#${documentPath(kind)}/${row.documentId}`}>Document</a>
        {!row.reversedDate && <button className="button secondary small" onClick={() => open({ title: 'Reverse ' + typeName(kind), detail: row.number,
          content: close => <Form close={close} label="Reverse adjustment" destructive save={async data => {
            await api(companyPath(company.id, '/notes/' + row.id + '/reverse'), 'POST', { date: value(data, 'date'), memo: value(data, 'memo') })
            changed(); notify('Adjustment reversed.')
          }}><div className="form-grid"><Field label="Effective date"><input name="date" type="date" min={row.date} defaultValue={row.date > today() ? row.date : today()} required /></Field>
            <Field label="Reason" wide><input name="memo" required /></Field></div></Form> })}><RotateCcw size={14} /> Reverse</button>}
      </div></td></tr>)}
  </Table>
}
