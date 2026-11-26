import { useEffect, useState } from 'react'

export const base = '/api/v1'
const host = window as Window & {
  ledgerdeskDesktop?: { companyId: number }
  chrome?: { webview?: { postMessage: (message: string) => void } }
}
export const desktop = host.ledgerdeskDesktop
export function rememberCompany(id: number) {
  if (desktop) host.chrome?.webview?.postMessage('select-company:' + id)
  else localStorage.setItem('ledgerdesk-company', String(id))
}
export const companyPath = (id: number, path = '') => `/companies/${id}${path}`
export const iso = (date = new Date()) =>
  `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
export const today = () => iso()
export const money = (cents: number, currency: string, withCurrency = true) =>
  `${withCurrency ? currency + ' ' : ''}${new Intl.NumberFormat('en-LK', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(cents / 100)}`
export const shortDate = (value: string) => new Date(value + 'T00:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })
export const message = (error: unknown) => error instanceof Error ? error.message : 'Something went wrong.'

export async function api<T>(path: string, method = 'GET', body?: unknown, signal?: AbortSignal): Promise<T> {
  const request = await fetch(base + path, {
    method, signal,
    headers: body === undefined || body instanceof FormData ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : body instanceof FormData ? body : JSON.stringify(body),
  })
  if (!request.ok) {
    const envelope = await request.json().catch(() => null)
    throw new Error(envelope?.title ?? `Request failed (${request.status}).`)
  }
  return request.status === 204 ? undefined as T : request.json()
}

export function useApi<T>(path: string | null, revision = 0) {
  const [result, setResult] = useState<{ path: string; data: T | null; error: string | null } | null>(null)
  useEffect(() => {
    if (!path) return
    const controller = new AbortController()
    api<T>(path, 'GET', undefined, controller.signal)
      .then(data => setResult({ path, data, error: null }))
      .catch((error: unknown) => { if (!controller.signal.aborted) setResult({ path, data: null, error: message(error) }) })
    return () => controller.abort()
  }, [path, revision])
  return {
    data: result?.path === path ? result.data : null,
    error: result?.path === path ? result.error : null,
    loading: path !== null && result?.path !== path,
  }
}

export type Company = { id: number; name: string; currency: string; inventoryMethod: string; registrationNumber?: string; taxNumber?: string; address?: string; email?: string; phone?: string }
export type Account = { id: number; code: string; name: string; type: string; role: string; parentId?: number; description?: string; active: boolean; nonCurrent: boolean }
export type Branch = { id: number; name: string }
export type Year = { id: number; name: string; start: string; end: string; closed: boolean }
export type Period = { id: number; financialYearId: number; start: string; end: string; locked: boolean }
export type Contact = { id: number; type: string; name: string; email?: string; phone?: string; address?: string; taxNumber?: string; paymentTerms: number; creditLimit: number; active: boolean }
export type Journal = { id: number; number: string; status: string; date: string; memo: string; reference?: string; source: string; branchId: number; reversesId?: number; cashFlow: string; lines: JournalLine[] }
export type JournalLine = { accountId: number; debit: number; credit: number; memo?: string }
export type DocumentKind = 'Invoice' | 'Bill' | 'Expense'
export type Doc = { id: number; type: DocumentKind; number: string; date: string; dueDate: string; branchId: number; contactId?: number; cashAccountId?: number; reference?: string; notes?: string; status: string; cashFlow: string; total: number; net: number; tax: number; paid: number; credited: number; journalId?: number; lines: DocLine[] }
export type DocLine = { id: number; description: string; accountId: number; productId?: number; taxCodeId?: number; quantity: number; unitPrice: number; discount: number; taxInclusive: boolean; net: number; tax: number }
export type Due = { id: number; number: string; contact: string; dueDate: string; outstanding: number }
export type Payment = { id: number; number: string; date: string; contactId: number; cashAccountId: number; method: string; reference?: string; total: number; journalId: number; reversedDate?: string; allocations: { documentId: number; amount: number }[] }
export type Product = { id: number; sku: string; name: string; category?: string; barcode?: string; unit: string; tracked: boolean; buyPrice: number; sellPrice: number; onHand: number; stockValue: number }
export type Tax = { id: number; code: string; name: string; kind: string; rate: number; effectiveFrom: string; effectiveTo?: string; inputAccountId: number; outputAccountId: number }
export type Audit = { id: number; timestamp: string; action: string; entity: string; entityId?: number; before?: string; after?: string }
export type Report = { title: string; columns: { label: string; kind: string }[]; rows: (string | number | null)[][] }
