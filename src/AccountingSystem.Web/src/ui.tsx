import { cloneElement, isValidElement, useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { AlertCircle, ChevronLeft, ChevronRight, Inbox, X } from 'lucide-react'
import { message } from './api'

export function ErrorLine({ error }: { error: string | null }) {
  return error && <div className="error-line" role="alert"><AlertCircle size={16} /> {error}</div>
}

export function Empty({ title = 'Nothing to show yet', detail, children }: { title?: string; detail?: string; children?: ReactNode }) {
  return <div className="empty"><span className="empty-icon"><Inbox size={22} /></span><strong>{title}</strong>
    {detail && <p>{detail}</p>}{children}</div>
}

export function Heading({ title, description, children }: { title: string; description: string; children?: ReactNode }) {
  return <div className="heading"><div><h1>{title}</h1><p>{description}</p></div>{children && <div className="heading-actions">{children}</div>}</div>
}

export function Table({ headers, children, empty, loading }: { headers: string[]; children: ReactNode; empty?: boolean; loading?: boolean }) {
  if (loading) return <div className="loading" role="status">Loading records…</div>
  if (empty) return <Empty />
  return <div className="table-wrap"><table><thead><tr>{headers.map((label, index) => <th key={index}>{label}</th>)}</tr></thead><tbody>{children}</tbody></table></div>
}

export function Pagination({ page, setPage, count }: { page: number; setPage: (page: number) => void; count: number }) {
  return <div className="pager"><button type="button" className="quiet icon-button" aria-label="Previous page" disabled={page <= 1} onClick={() => setPage(page - 1)}><ChevronLeft size={17} /></button>
    <span>Page {page}</span><button type="button" className="quiet icon-button" aria-label="Next page" disabled={count < 50} onClick={() => setPage(page + 1)}><ChevronRight size={17} /></button></div>
}

export function Status({ value }: { value: string }) {
  return <span className={`status ${value.toLowerCase().replaceAll(' ', '-')}`}><span />{value}</span>
}

export type ModalSpec = { title: string; detail?: string; content: (close: () => void) => ReactNode; wide?: boolean }
export type OpenModal = (value: ModalSpec | null) => void

export function Modal({ spec, close }: { spec: ModalSpec; close: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => { dialog.current?.showModal() }, [])
  return <dialog ref={dialog} className={spec.wide ? 'modal wide' : 'modal'} onCancel={close}
    onClick={event => { if (event.target === dialog.current) close() }} aria-labelledby="dialog-title">
    <div className="modal-content"><div className="modal-heading"><div><h2 id="dialog-title">{spec.title}</h2>{spec.detail && <p>{spec.detail}</p>}</div>
      <button type="button" className="quiet icon-button" onClick={close} aria-label="Close dialog"><X size={19} /></button></div>
      {spec.content(close)}</div>
  </dialog>
}

export function Form({ children, close, save, label = 'Save', destructive = false, closeOnSave = true }: {
  children?: ReactNode; close: () => void; save: (fields: FormData) => Promise<unknown>; label?: string; destructive?: boolean; closeOnSave?: boolean
}) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const data = new FormData(event.currentTarget)
    setBusy(true)
    setError(null)
    try { await save(data); if (closeOnSave) close() } catch (error) { setError(message(error)) }
    finally { setBusy(false) }
  }
  return <form onSubmit={submit}><div className="form-body">{children}<ErrorLine error={error} /></div><div className="form-actions">
    <button className="button secondary" type="button" onClick={close} disabled={busy}>Cancel</button>
    <button className={`button ${destructive ? 'danger' : 'primary'}`} type="submit" disabled={busy}>{busy ? 'Saving…' : label}</button></div>
  </form>
}

export function Field({ label, children, wide }: { label: string; children: ReactNode; wide?: boolean }) {
  const fieldId = useId()
  const input = isValidElement<{ id?: string }>(children) ? children : null
  const id = input?.props.id ?? fieldId
  return <div className={wide ? 'field field-wide' : 'field'}><label htmlFor={id}>{label}</label>
    {input ? cloneElement(input, { id }) : children}</div>
}

export const value = (fields: FormData, name: string) => String(fields.get(name) ?? '')
export const optional = (fields: FormData, name: string) => value(fields, name) || null
export const numeric = (fields: FormData, name: string) => Number(value(fields, name))
export const selected = (fields: FormData, name: string) => numeric(fields, name) || null
