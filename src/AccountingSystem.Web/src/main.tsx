import { useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { Bell, BookOpen, Building2, ChevronDown, ChevronRight, CircleHelp, Database, FileBarChart, FileText, FolderOpen, Landmark, LayoutDashboard, Lock, LogOut, Menu, Package, PanelLeftClose, PanelLeftOpen, Plus, ReceiptText, Search, Settings2, ShieldCheck, UserCheck, Wallet, X, type LucideIcon } from 'lucide-react'
import { companyPath, desktop, rememberCompany, today, useApi, type Company, type Year } from './api'
import { Dashboard } from './Dashboard'
import { Analytics } from './Analytics'
import { LoginPage } from './LoginPage'
import { UserSettingsView, isUserAuthenticated, loadUserProfile, setAuthenticated, type UserProfileData } from './UserProfile'
import { Accounts, AuditLog, Contacts, Products, TaxCodes } from './Lists'
import { DocumentRegister, JournalRegister, PaymentRegister } from './Registers'
import { Reports, reportTitles } from './Reports'
import { Banking } from './Banking'
import { Budgets, FixedAssets, RecurringExpenses } from './Management'
import { NotesRegister } from './Notes'
import { Backups, Branches, Companies, FinancialYears, Settings, showNewCompany, type PageProps } from './setup'
import { Empty, ErrorLine, Heading, Modal, type ModalSpec } from './ui'
import './styles.css'

type Link = { key: string; label: string }
type Group = { title: string; icon: LucideIcon; children: Link[] }
const groups: Group[] = [
  { title: 'Accounting', icon: BookOpen, children: [
    { key: 'accounts', label: 'Chart of accounts' }, { key: 'journals', label: 'Journal entries' },
    { key: 'reports/general-ledger', label: 'General ledger' }, { key: 'reports/trial-balance', label: 'Trial balance' },
  ] },
  { title: 'Sales', icon: FileText, children: [
    { key: 'customers', label: 'Customers' }, { key: 'invoices', label: 'Sales invoices' }, { key: 'credit-notes', label: 'Credit notes' },
    { key: 'receipts', label: 'Customer payments' }, { key: 'reports/receivables', label: 'Accounts receivable' },
    { key: 'reports/contact-statement', label: 'Contact statements' },
  ] },
  { title: 'Purchases', icon: ReceiptText, children: [
    { key: 'suppliers', label: 'Suppliers' }, { key: 'bills', label: 'Purchase bills' }, { key: 'debit-notes', label: 'Debit notes' },
    { key: 'supplier-payments', label: 'Supplier payments' }, { key: 'reports/payables', label: 'Accounts payable' },
  ] },
  { title: 'Banking', icon: Landmark, children: [
    { key: 'cash-accounts', label: 'Cash and bank accounts' }, { key: 'reports/cash-book', label: 'Cash and bank book' },
    { key: 'bank-reconciliation', label: 'Bank reconciliation' },
    { key: 'reports/bank-reconciliations', label: 'Reconciliation report' },
  ] },
  { title: 'Expenses', icon: Wallet, children: [
    { key: 'expenses', label: 'Expenses' }, { key: 'recurring-expenses', label: 'Recurring expenses' }, { key: 'reports/expenses', label: 'Expense register' },
  ] },
  { title: 'Inventory', icon: Package, children: [
    { key: 'products', label: 'Products and services' }, { key: 'reports/stock-movements', label: 'Stock movements' },
    { key: 'reports/inventory', label: 'Inventory valuation' },
  ] },
  { title: 'Taxation', icon: ShieldCheck, children: [
    { key: 'tax-codes', label: 'Tax codes' }, { key: 'reports/tax', label: 'Tax transaction register' },
    { key: 'reports/tax-balances', label: 'Tax account balances' },
  ] },
  { title: 'Financial reports', icon: FileBarChart, children:
    ['income-statement', 'balance-sheet', 'cash-flow', 'equity', 'comparative-income', 'ratios', 'journal', 'sales', 'purchases', 'budget'].map(key => ({ key: 'reports/' + key, label: reportTitles[key] ?? key })) },
  { title: 'Management', icon: Database, children: [
    { key: 'fixed-assets', label: 'Fixed assets' }, { key: 'reports/fixed-assets', label: 'Fixed asset register' },
    { key: 'budgets', label: 'Budgets' },
  ] },
  { title: 'Workspace', icon: Settings2, children: [
    { key: 'companies', label: 'Companies' }, { key: 'branches', label: 'Branches' }, { key: 'years', label: 'Financial years' },
    { key: 'user-settings', label: 'User Profile & Security' },
    { key: 'audit', label: 'Audit log' }, { key: 'settings', label: 'Company settings' }, { key: 'backups', label: 'Backup & restore' },
  ] },
]
const routes = [{ key: 'dashboard', label: 'Dashboard' }, { key: 'analytics', label: 'Analysis' }, { key: 'user-settings', label: 'User Profile & Security' }, ...groups.flatMap(group => group.children)]
function routeNow() { return window.location.hash.slice(1) || 'dashboard' }
function navigate(route: string) { window.location.hash = route }
function routeDetails(route: string) {
  if (route.startsWith('reports/')) return { key: route, recordId: undefined }
  const [key = 'dashboard', id] = route.split('/')
  return { key, recordId: id && /^\d+$/.test(id) ? Number(id) : undefined }
}

function App() {
  const [route, setRoute] = useState(routeNow)
  const [revision, setRevision] = useState(0)
  const [companyId, setCompanyId] = useState(() => desktop?.companyId ?? (Number(localStorage.getItem('ledgerdesk-company')) || 0))
  const [yearId, setYearId] = useState<number>()
  const [modal, open] = useState<ModalSpec | null>(null)
  const [mini, setMini] = useState(false)
  const [mobile, setMobile] = useState(false)
  const [toast, notify] = useState('')
  const [authenticated, setAuth] = useState(isUserAuthenticated)
  const [userProfile, setUserProfile] = useState<UserProfileData>(loadUserProfile)
  const companies = useApi<Company[]>('/companies', revision)
  const company = companies.data?.find(item => item.id === companyId) ?? companies.data?.[0] ?? null
  const years = useApi<Year[]>(company ? companyPath(company.id, '/years') : null, revision)
  const year = years.data?.find(item => item.id === yearId) ?? years.data?.find(item => item.start <= today() && item.end >= today())
    ?? years.data?.at(-1)
  const { key, recordId } = routeDetails(route)
  const current = routes.find(link => link.key === key)
  const group = groups.find(item => item.children.some(link => link.key === key))
  const changed = () => setRevision(value => value + 1)
  const select = (id: number) => {
    setCompanyId(id)
    setYearId(undefined)
    rememberCompany(id)
    if (recordId) navigate(key)
  }
  function quick() {
    open({ title: 'New transaction', detail: 'Choose a transaction to record.', content: close => <div className="quick-list">
      {[['invoices', 'Sales invoice', FileText], ['bills', 'Purchase bill', ReceiptText],
        ['journals', 'Journal entry', BookOpen], ['expenses', 'Expense', Wallet]].map(([path, label, ItemIcon]) => {
        const Icon = ItemIcon as LucideIcon
        return <button type="button" key={String(path)} onClick={() => { close(); navigate(String(path) + '/new') }}><span className="activity-icon"><Icon size={18} /></span>
          <strong>{String(label)}</strong><ChevronRight size={16} /></button>
      })}
    </div> })
  }
  function search() {
    open({ title: 'Search workspace', content: close => <SearchPanel onChoose={key => { close(); navigate(key) }} /> })
  }
  useEffect(() => {
    const onHash = () => { setRoute(routeNow()); setMobile(false); window.scrollTo(0, 0) }
    window.addEventListener('hashchange', onHash)
    return () => window.removeEventListener('hashchange', onHash)
  }, [])
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') { event.preventDefault(); search() }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])
  useEffect(() => {
    if (!toast) return
    const timer = window.setTimeout(() => notify(''), 3500)
    return () => window.clearTimeout(timer)
  }, [toast])
  const companyList = companies.data ?? []
  const page: PageProps | null = company ? { company, year, revision, open, changed, notify, recordId } : null
  const newRecord = route.endsWith('/new')

  if (!authenticated) {
    return <LoginPage onLoginSuccess={() => setAuth(true)} />
  }

  const logout = () => {
    setAuthenticated(false)
    setAuth(false)
  }
  return <div className={mini ? 'app shell-mini' : 'app'}>
    <Sidebar mini={mini} mobile={mobile} active={key} collapse={() => setMini(!mini)} close={() => setMobile(false)} />
    {mobile && <button className="mobile-scrim" aria-label="Close navigation" onClick={() => setMobile(false)} />}
    <div className="workspace">
      <header className="topbar">
        <div className="top-left">
          <button className="quiet icon-button mobile-toggle" aria-label="Open navigation" onClick={() => setMobile(!mobile)}><Menu size={21} /></button>
          <nav className="breadcrumbs" aria-label="Breadcrumb"><a href="#dashboard">Workspace</a><ChevronRight size={13} /><span>{current?.label ?? 'Dashboard'}</span></nav>
        </div>
        <div className="top-actions">
          <button className="global-search" onClick={search}><Search size={16} /><span>Search workspace</span><kbd>Ctrl K</kbd></button>
          {company && <label className="top-select company-select"><Building2 size={16} className="select-icon" /><select aria-label="Current company" value={company.id}
            onChange={event => event.target.value === 'new' ? showNewCompany(open, changed, item => select(item.id)) : select(Number(event.target.value))}>
            {companyList.map(item => <option value={item.id} key={item.id}>{item.name}</option>)}<option value="new">+ New company</option></select><ChevronDown size={13} /></label>}
          {year && <label className="top-select year-select"><select aria-label="Current financial year" value={year.id} onChange={event => setYearId(Number(event.target.value))}>
            {years.data?.map(item => <option value={item.id} key={item.id}>{item.name}</option>)}</select><ChevronDown size={13} /></label>}
          <button className="quiet icon-button bell" aria-label="Notifications" onClick={() => open({ title: 'Notifications', content: close =>
            company ? <Notifications company={company} revision={revision} close={close} /> : <Empty title="No notifications" detail="Set up a company to receive accounting alerts." /> })}><Bell size={19} /></button>
          <button className="avatar topbar-user-avatar" aria-label="User profile & workspace options" onClick={() => open({ title: `${userProfile.name}`, detail: userProfile.title, content: close =>
            <div className="quick-list">
              <button onClick={() => { close(); navigate('user-settings') }}><UserCheck size={18} /> <strong>User Profile & Theme</strong><ChevronRight size={16} /></button>
              <button onClick={() => { close(); navigate('companies') }}><Building2 size={18} /> <strong>Companies</strong><ChevronRight size={16} /></button>
              <button onClick={() => { close(); navigate('backups') }}><Database size={18} /> <strong>Backup & restore</strong><ChevronRight size={16} /></button>
              <button className="text-red-button" onClick={() => { close(); logout() }}><LogOut size={18} /> <strong>Lock Workspace</strong><ChevronRight size={16} /></button>
            </div> })}>
            {userProfile.avatar ? <img src={userProfile.avatar} alt="Profile" className="topbar-avatar-img" /> : (userProfile.name?.[0] || 'L')}
          </button>
        </div>
      </header>
      <main className="main">
        <ErrorLine error={companies.error || years.error} />
        {companies.loading ? <div className="loading">Opening Ledgerdesk…</div> :
          key === 'dashboard' || !current ? <Dashboard key={company?.id ?? 0} company={company} year={year} revision={revision} open={open} changed={changed} quick={quick} /> :
          key === 'companies' ? <Companies companies={companyList} selectedId={company?.id} select={select} open={open} changed={changed} notify={notify} /> :
          key === 'backups' ? <Backups /> :
          key === 'user-settings' ? <UserSettingsView notify={notify} onProfileUpdated={setUserProfile} /> :
          !page ? <><Heading title={current.label} description="Choose the company whose records you want to open." />
            <section className="panel"><Empty title="Create a company to get started"><button className="button primary small" onClick={() => showNewCompany(open, changed)}><Plus size={16} /> Create company</button></Empty></section></> :
          <CompanyPage key={`${company?.id}-${year?.id}-${key}`} page={page} route={key} newRecord={newRecord} />}
      </main>
    </div>
    {modal && <Modal spec={modal} close={() => open(null)} />}
    {toast && <div className="toast" role="status"><ShieldCheck size={17} /><span>{toast}</span><button type="button" className="quiet icon-button" aria-label="Dismiss notification" onClick={() => notify('')}><X size={15} /></button></div>}
    {group && <span className="visually-hidden">Section {group.title}</span>}
  </div>
}

function CompanyPage({ route, page, newRecord }: { route: string; page: PageProps; newRecord: boolean }) {
  if (route.startsWith('reports/')) return <Reports {...page} kind={route.slice(8)} />
  switch (route) {
    case 'accounts': return <Accounts {...page} />
    case 'cash-accounts': return <Accounts {...page} cash />
    case 'bank-reconciliation': return <Banking {...page} />
    case 'journals': return <JournalRegister {...page} newRecord={newRecord} />
    case 'customers': return <Contacts {...page} type="Customer" />
    case 'suppliers': return <Contacts {...page} type="Supplier" />
    case 'invoices': return <DocumentRegister {...page} kind="Invoice" newRecord={newRecord} />
    case 'credit-notes': return <NotesRegister {...page} kind="Invoice" />
    case 'bills': return <DocumentRegister {...page} kind="Bill" newRecord={newRecord} />
    case 'debit-notes': return <NotesRegister {...page} kind="Bill" />
    case 'expenses': return <DocumentRegister {...page} kind="Expense" newRecord={newRecord} />
    case 'recurring-expenses': return <RecurringExpenses {...page} />
    case 'receipts': return <PaymentRegister {...page} type="Customer" />
    case 'supplier-payments': return <PaymentRegister {...page} type="Supplier" />
    case 'products': return <Products {...page} />
    case 'tax-codes': return <TaxCodes {...page} />
    case 'fixed-assets': return <FixedAssets {...page} />
    case 'budgets': return <Budgets {...page} />
    case 'audit': return <AuditLog {...page} />
    case 'settings': return <Settings {...page} />
    case 'branches': return <Branches {...page} />
    case 'years': return <FinancialYears {...page} />
    case 'analytics': return <Analytics {...page} />
    default: return null
  }
}

function Sidebar({ mini, mobile, active, collapse, close }: { mini: boolean; mobile: boolean; active: string; collapse: () => void; close: () => void }) {
  const [expanded, setExpanded] = useState<string[]>([])
  const activeGroup = groups.find(group => group.children.some(link => link.key === active))?.title
  return <aside className={mobile ? 'sidebar sidebar-open' : 'sidebar'} aria-label="Main navigation">
    <div className="brand-row"><a className="brand" href="#dashboard" aria-label="Ledgerdesk dashboard"><span className="brand-mark"><BookOpen size={21} strokeWidth={2.2} /></span>
      <span className="brand-name">Ledgerdesk<small>Accounting workspace</small></span></a>
      <button className="quiet icon-button nav-toggle" title={mini ? 'Expand sidebar' : 'Collapse sidebar'} aria-label={mini ? 'Expand sidebar' : 'Collapse sidebar'} onClick={collapse}>
        {mini ? <PanelLeftOpen size={17} /> : <PanelLeftClose size={17} />}</button>
      <button className="quiet icon-button mobile-toggle" aria-label="Close navigation" onClick={close}><X size={20} /></button></div>
    <nav className="side-nav"><div className="nav-caption">Workspace</div>
      <a href="#dashboard" className={active === 'dashboard' ? 'side-item active' : 'side-item'} title="Dashboard" aria-current={active === 'dashboard' ? 'page' : undefined}><LayoutDashboard size={19} /><span>Dashboard</span></a>
      <a href="#analytics" className={active === 'analytics' ? 'side-item active' : 'side-item'} title="Financial Analysis" aria-current={active === 'analytics' ? 'page' : undefined}><FileBarChart size={19} /><span>Analysis</span></a>
      <div className="nav-caption sections-caption">Modules</div>
      {groups.map(({ title, icon: Icon, children }) => {
        const isOpen = expanded.includes(title) || activeGroup === title
        return <div className="side-group" key={title}>
          <button className={activeGroup === title ? 'side-item group-active' : 'side-item'} type="button" title={title} aria-expanded={!mini && isOpen}
            onClick={() => { if (mini && !mobile) collapse(); setExpanded(value => value.includes(title) ? value.filter(name => name !== title) : [...value, title]) }}>
            <Icon size={18} /><span>{title}</span><ChevronDown size={14} className={isOpen ? 'nav-arrow rotated' : 'nav-arrow'} /></button>
          {isOpen && <div className="side-links">{children.map(link => <a href={'#' + link.key} key={link.key}
            className={active === link.key ? 'child-link active' : 'child-link'} aria-current={active === link.key ? 'page' : undefined}>{link.label}</a>)}</div>}
        </div>
      })}
    </nav>
    <div className="sidebar-foot"><a className="side-item" href="#backups" title="Backup & restore"><Database size={17} /><span>Backup & restore</span></a>
      <div className="local-status" title="Data is stored locally"><i /><span>Local workspace</span><CircleHelp size={14} /></div></div>
  </aside>
}

function SearchPanel({ onChoose }: { onChoose: (path: string) => void }) {
  const [term, setTerm] = useState('')
  const results = routes.filter(item => item.label.toLowerCase().includes(term.trim().toLowerCase()))
  return <div className="search-panel"><label className="search-box"><Search size={17} /><input aria-label="Find a module" placeholder="Find a module…" autoFocus value={term} onChange={e => setTerm(e.target.value)} /></label>
    {results.length ? <div className="search-results quick-list">{results.map(item => <button type="button" key={item.key} onClick={() => onChoose(item.key)}>
      <FolderOpen size={16} /><strong>{item.label}</strong><ChevronRight size={15} /></button>)}</div> : <Empty title="No matching modules" />}</div>
}

function Notifications({ company, revision, close }: { company: Company; revision: number; close: () => void }) {
  const to = today(), from = to.slice(0, 4) + '-01-01'
  const messages = useApi<{ drafts: number; overdue: number; lowStock: number }>(companyPath(company.id, `/dashboard?from=${from}&to=${to}`), revision)
  if (messages.loading) return <div className="loading">Checking accounting alerts…</div>
  if (messages.error) return <ErrorLine error={messages.error} />
  const links = [
    [messages.data?.drafts ?? 0, 'documents ready for review', '#invoices'],
    [messages.data?.overdue ?? 0, 'overdue invoices', '#reports/receivables'],
    [messages.data?.lowStock ?? 0, 'items out of stock', '#products'],
  ] as const
  const openItems = links.filter(item => item[0])
  return openItems.length ? <div className="notification-list">{openItems.map(([count, label, link]) =>
    <a key={link} href={link} onClick={close}><strong>{count}</strong> {label}<ChevronRight size={15} /></a>)}</div> : <Empty title="You’re up to date" detail="Accounting alerts will appear here." />
}

createRoot(document.getElementById('root')!).render(<App />)
