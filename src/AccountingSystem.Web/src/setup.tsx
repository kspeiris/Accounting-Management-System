import { Download, Lock, Plus, Unlock, Database } from 'lucide-react'
import { api, base, companyPath, desktop, iso, shortDate, useApi, type Branch, type Company, type Period, type Year } from './api'
import { ErrorLine, Field, Form, Heading, Status, Table, optional, value, type OpenModal } from './ui'

export type PageProps = { company: Company; year?: Year; revision: number; changed: () => void; open: OpenModal; recordId?: number; notify: (message: string) => void }

export function showNewCompany(open: OpenModal, changed: () => void, created?: (company: Company) => void) {
  const now = new Date()
  open({ title: 'Create company', detail: 'Set up the first financial year and a standard chart of accounts.', content: close =>
    <Form close={close} label="Create company" save={async fields => {
      const company = await api<Company>('/companies', 'POST', {
        name: value(fields, 'name'), currency: value(fields, 'currency'), yearStart: value(fields, 'yearStart'),
        yearEnd: value(fields, 'yearEnd'), inventoryMethod: value(fields, 'inventoryMethod'),
        registrationNumber: optional(fields, 'registrationNumber'), taxNumber: optional(fields, 'taxNumber'),
      })
      created?.(company)
      changed()
    }}>
      <div className="form-grid"><Field label="Company name" wide><input name="name" required maxLength={200} autoFocus /></Field>
        <Field label="Base currency"><input name="currency" defaultValue="LKR" pattern="[A-Za-z]{3}" maxLength={3} required /></Field>
        <Field label="Inventory costing"><select name="inventoryMethod"><option value="WeightedAverage">Weighted average</option><option value="Fifo">FIFO</option></select></Field>
        <Field label="Financial year start"><input type="date" name="yearStart" defaultValue={iso(new Date(now.getFullYear(), 0, 1))} required /></Field>
        <Field label="Financial year end"><input type="date" name="yearEnd" defaultValue={iso(new Date(now.getFullYear(), 11, 31))} required /></Field>
        <Field label="Registration number"><input name="registrationNumber" /></Field><Field label="Tax identification number"><input name="taxNumber" /></Field>
      </div>
    </Form> })
}

export function Companies({ companies, selectedId, select, open, changed, notify }: { companies: Company[]; selectedId?: number; select: (id: number) => void; open: OpenModal; changed: () => void; notify: (message: string) => void }) {
  return <><Heading title="Companies" description="Manage the company books saved on this computer.">
    <div className="flex gap-2"><button className="button primary" onClick={() => showNewCompany(open, changed, company => select(company.id))}><Plus size={17} /> New company</button>
    {selectedId && <button className="button secondary" onClick={async () => {
      const result = await api(companyPath(selectedId, '/seed'), 'POST');
      notify('Mock data loaded successfully');
      changed();
    }}><Database size={17} /> Load mock data</button>}</div></Heading>
    <section className="panel"><Table headers={['Company', 'Currency', 'Inventory costing', '']} empty={!companies.length}>
      {companies.map(company => <tr key={company.id}><td><strong>{company.name}</strong></td><td>{company.currency}</td>
        <td>{company.inventoryMethod === 'Fifo' ? 'FIFO' : 'Weighted average'}</td><td className="actions">{company.id === selectedId ? <Status value="Current" /> :
          <button className="button secondary small" onClick={() => select(company.id)}>Open books</button>}</td></tr>)}
    </Table></section></>
}

export function Settings({ company, open, changed, notify }: PageProps) {
  const fields = [['name', 'Company name'], ['registrationNumber', 'Registration number'], ['taxNumber', 'Tax identification number'],
    ['email', 'Email'], ['phone', 'Phone'], ['address', 'Address']] as const
  return <><Heading title="Company settings" description="Manage the details used in this company’s accounting records.">
    <button className="button primary" onClick={() => open({ title: 'Edit company details', content: close =>
      <Form close={close} save={async data => {
        await api(companyPath(company.id), 'PUT', Object.fromEntries(fields.map(([key]) => [key, optional(data, key)])))
        changed(); notify('Company details saved.')
      }}><div className="form-grid">{fields.map(([key, label]) => <Field label={label} key={key} wide={key === 'name' || key === 'address'}>
        <input name={key} defaultValue={company[key]} required={key === 'name'} type={key === 'email' ? 'email' : 'text'} /></Field>)}</div></Form> })}>Edit details</button>
  </Heading>
    <section className="panel"><dl className="detail-grid">{fields.map(([key, label]) => <div key={key}><dt>{label}</dt><dd>{company[key] || '—'}</dd></div>)}
      <div><dt>Currency</dt><dd>{company.currency}</dd></div><div><dt>Inventory costing</dt><dd>{company.inventoryMethod === 'Fifo' ? 'FIFO' : 'Weighted average'}</dd></div>
    </dl></section></>
}

export function FinancialYears({ company, revision, changed, open, notify, year }: PageProps) {
  const years = useApi<Year[]>(companyPath(company.id, '/years'), revision)
  const periods = useApi<Period[]>(companyPath(company.id, '/periods'), revision)
  const selectedYear = year ?? years.data?.[0]
  const date = new Date()
  const create = () => open({ title: 'New financial year', content: close => <Form close={close} label="Create year" save={async data => {
    await api(companyPath(company.id, '/years'), 'POST', { name: value(data, 'name'), start: value(data, 'start'), end: value(data, 'end') })
    changed(); notify('Financial year created.')
  }}>
    <div className="form-grid"><Field label="Name" wide><input name="name" required /></Field>
      <Field label="Starts"><input name="start" type="date" defaultValue={iso(new Date(date.getFullYear() + 1, 0, 1))} required /></Field>
      <Field label="Ends"><input name="end" type="date" defaultValue={iso(new Date(date.getFullYear() + 1, 11, 31))} required /></Field></div>
  </Form> })
  const shown = (periods.data ?? []).filter(period => !selectedYear || period.financialYearId === selectedYear.id)
  return <><Heading title="Financial years" description="Set fiscal dates, manage posting locks, and close completed years.">
    <button className="button primary" onClick={create}><Plus size={17} /> New financial year</button></Heading>
    <ErrorLine error={years.error || periods.error} />
    <section className="panel"><Table headers={['Financial year', 'Starts', 'Ends', 'Status', '']} loading={years.loading} empty={!years.data?.length}>
      {years.data?.map(row => <tr key={row.id}><td><strong>{row.name}</strong></td><td>{shortDate(row.start)}</td><td>{shortDate(row.end)}</td>
        <td><Status value={row.closed ? 'Closed' : 'Open'} /></td><td className="actions">{!row.closed && <button className="button secondary small"
          onClick={() => open({ title: 'Close ' + row.name, detail: 'Revenue and expense balances will transfer to retained earnings. All periods in this financial year will lock.',
            content: close => <Form close={close} destructive label="Close year" save={async () => {
              await api(companyPath(company.id, `/years/${row.id}/close`), 'POST'); changed(); notify('Financial year closed.')
            }} /> })}>Close year</button>}</td></tr>)}
    </Table></section>
    <section className="panel section-gap"><div className="panel-head"><div><h2>Accounting periods</h2><p>{selectedYear?.name ?? 'Financial year periods'}</p></div></div>
      <Table headers={['Starts', 'Ends', 'Status', '']} loading={periods.loading} empty={!shown.length}>
        {shown.map(row => <tr key={row.id}><td>{shortDate(row.start)}</td><td>{shortDate(row.end)}</td><td><Status value={row.locked ? 'Locked' : 'Open'} /></td>
          <td className="actions">{!selectedYear?.closed && <button className="button secondary small" onClick={() => open({
            title: row.locked ? 'Reopen period' : 'Lock period', detail: `${shortDate(row.start)} through ${shortDate(row.end)}`,
            content: close => <Form close={close} label={row.locked ? 'Reopen period' : 'Lock period'} save={async () => {
              await api(companyPath(company.id, `/periods/${row.id}`), 'PUT', { locked: !row.locked }); changed(); notify('Period updated.')
            }} /> })}>{row.locked ? <Unlock size={14} /> : <Lock size={14} />}{row.locked ? 'Reopen' : 'Lock'}</button>}</td></tr>)}
      </Table></section>
  </>
}

export function Branches({ company, revision, changed, open, notify }: PageProps) {
  const request = useApi<Branch[]>(companyPath(company.id, '/branches'), revision)
  return <><Heading title="Branches" description="Keep track of the locations represented in this company’s books.">
    <button className="button primary" onClick={() => open({ title: 'New branch', content: close => <Form close={close} label="Create branch" save={async data => {
      await api(companyPath(company.id, '/branches'), 'POST', { name: value(data, 'name') }); changed(); notify('Branch created.')
    }}><Field label="Branch name"><input name="name" required /></Field></Form> })}><Plus size={17} /> New branch</button></Heading>
    <ErrorLine error={request.error} /><section className="panel"><Table headers={['Branch']} empty={!request.data?.length} loading={request.loading}>
      {request.data?.map(row => <tr key={row.id}><td><strong>{row.name}</strong></td></tr>)}</Table></section></>
}

export function Backups() {
  return <><Heading title="Backup & restore" description="Save a local SQLite snapshot of your company books and audit history." />
    <section className="panel backup-panel"><div className="panel-head"><div><h2>Download backup</h2><p>The snapshot includes all companies in this Ledgerdesk installation.</p></div></div>
      <div className="padded"><a href={base + '/backup'} className="button primary"><Download size={16} /> Download SQLite backup</a></div>
    </section>
    <section className="panel section-gap"><div className="panel-head"><div><h2>Restore backup</h2>
      <p>Ledgerdesk saves a copy of your current database before restoring.</p></div></div>
      <div className="padded restore-details">{desktop ? <>Choose <strong>File → Restore backup…</strong> in the Ledgerdesk window, then select a SQLite backup.</> :
        <>Close Ledgerdesk. From the project folder, run <code>powershell -ExecutionPolicy Bypass -File .\Start-Ledgerdesk.ps1 -Restore "C:\path\ledgerdesk-backup.sqlite"</code>.</>}</div>
    </section></>
}
