import { useState } from 'react'
import { ArrowDownLeft, ArrowDownRight, ArrowLeftRight, ArrowRight, ArrowUpRight, CalendarDays, ChevronDown, CircleDollarSign, ClipboardList, FileText, Landmark, Plus, ReceiptText, TrendingUp, Wallet, type LucideIcon } from 'lucide-react'
import { companyPath, iso, money, shortDate, today, useApi, type Company, type Due, type Year } from './api'
import { Empty, ErrorLine, Heading, type OpenModal } from './ui'
import { showNewCompany } from './setup'

type Month = { month: string; revenue: number; expenses: number; cashFlow: number }
type Activity = { id: number; number: string; date: string; memo: string; source: string; amount: number }
type DashboardData = {
  revenue: number; expenses: number; profit: number; cash: number; receivable: number; payable: number;
  priorRevenue: number; priorExpenses: number; priorProfit: number; priorCash: number; priorReceivable: number; priorPayable: number;
  months: Month[]; expenseBreakdown: { name: string; amount: number }[]; activity: Activity[]; due: Due[];
  drafts: number; overdue: number; lowStock: number;
}
type Metric = ['revenue' | 'expenses' | 'profit' | 'cash' | 'receivable' | 'payable', string, LucideIcon, string, string]
const metrics: Metric[] = [
  ['revenue', 'Total revenue', TrendingUp, 'blue', 'priorRevenue'],
  ['expenses', 'Total expenses', ReceiptText, 'orange', 'priorExpenses'],
  ['profit', 'Net profit', CircleDollarSign, 'green', 'priorProfit'],
  ['cash', 'Cash & bank', Landmark, 'purple', 'priorCash'],
  ['receivable', 'Receivables', ArrowDownLeft, 'cyan', 'priorReceivable'],
  ['payable', 'Payables', ArrowUpRight, 'rose', 'priorPayable'],
]

function range(preset: string, year: Year | undefined) {
  const now = new Date()
  const month = now.getMonth()
  const y = now.getFullYear()
  if (preset === 'Today') return { from: today(), to: today() }
  if (preset === 'This week') return { from: iso(new Date(y, month, now.getDate() - (now.getDay() + 6) % 7)), to: today() }
  if (preset === 'This month') return { from: iso(new Date(y, month, 1)), to: iso(new Date(y, month + 1, 0)) }
  if (preset === 'This quarter') return { from: iso(new Date(y, month - month % 3, 1)), to: iso(new Date(y, month - month % 3 + 3, 0)) }
  return { from: year?.start ?? `${y}-01-01`, to: year?.end ?? `${y}-12-31` }
}
const monthLabel = (month: string) => new Date(month + '-01T00:00:00').toLocaleDateString('en', { month: 'short' })
const chartMonths = (from: string, to: string) => {
  const month = new Date(from + 'T00:00:00')
  month.setDate(1)
  const end = new Date(to + 'T00:00:00')
  const rows: Month[] = []
  while (month <= end && rows.length < 60) {
    rows.push({ month: iso(month).slice(0, 7), revenue: 0, expenses: 0, cashFlow: 0 })
    month.setMonth(month.getMonth() + 1)
  }
  return rows
}

export function Dashboard({ company, year, revision, open, changed, quick }: {
  company: Company | null; year?: Year; revision: number; open: OpenModal; changed: () => void; quick: () => void
}) {
  const [preset, setPreset] = useState('Financial year')
  const [custom, setCustom] = useState(range('Financial year', year))
  const { from, to } = preset === 'Custom' ? custom : range(preset, year)
  const datesValid = Boolean(from && to && from <= to)
  const request = useApi<DashboardData>(company && datesValid ? companyPath(company.id, `/dashboard?from=${from}&to=${to}`) : null, revision)
  const data = request.data
  const currency = company?.currency ?? 'LKR'
  const months = data?.months ?? chartMonths(from, to)
  const chartData = months.some(month => month.revenue || month.expenses)
  const [chartMode, setChartMode] = useState('Revenue and expenses')
  const amounts = (month: Month) => chartMode === 'Cash flow' ? [month.cashFlow] :
    chartMode === 'Net profit' ? [month.revenue - month.expenses] : [month.revenue, month.expenses]
  const peak = Math.max(1, ...months.flatMap(month => amounts(month).map(Math.abs)))
  const hasBar = months.some(month => amounts(month).some(amount => amount !== 0))
  const top = Math.max(1, Math.ceil(peak / (100 * Math.pow(10, Math.floor(Math.log10(peak / 100))))) * (100 * Math.pow(10, Math.floor(Math.log10(peak / 100)))))
  const negative = months.some(month => amounts(month).some(amount => amount < 0))
  const setup = () => showNewCompany(open, changed)
  return <div className="dashboard">
    <Heading title="Financial overview" description="Track your business performance and accounting activity.">
      <label className="button secondary select-button"><CalendarDays size={16} /><select aria-label="Dashboard period" value={preset} onChange={event => setPreset(event.target.value)}>
        {['Today', 'This week', 'This month', 'This quarter', 'Financial year', 'Custom'].map(option => <option key={option}>{option}</option>)}
      </select><ChevronDown size={14} /></label>
      <button className="button primary" onClick={company ? quick : setup}><Plus size={17} />{company ? 'New transaction' : 'Create company'}</button>
    </Heading>
    {preset === 'Custom' && <div className="filter-strip"><label>From <input type="date" aria-label="Dashboard start date" value={custom.from} onChange={e => setCustom({ ...custom, from: e.target.value })}/></label>
      <label>To <input type="date" aria-label="Dashboard end date" value={custom.to} onChange={e => setCustom({ ...custom, to: e.target.value })}/></label></div>}
    <ErrorLine error={datesValid ? request.error : 'Choose a valid date range.'} />
    {!company && <section className="setup-strip"><span className="setup-icon"><Landmark size={19} /></span><div><strong>Set up your company books</strong>
      <p>Add a company to open your ledger and start recording transactions.</p></div><button className="quiet setup-action" onClick={setup}>Get started <ArrowRight size={15} /></button></section>}
    <section className="kpi-grid" aria-label="Key financial metrics">
      {metrics.map(([key, label, Icon, color, prior]) => {
        const current = data?.[key] ?? 0
        const previous = data?.[prior as keyof DashboardData] as number | undefined
        const change = previous ? (current - previous) / Math.abs(previous) * 100 : null
        return <article className="kpi" key={key}><span className={`metric-icon ${color}`}><Icon size={17} /></span><div className="kpi-label">{label}</div>
          <strong className="kpi-value">{money(current, currency)}</strong>
          <div className="kpi-note">{change === null ? <span className="muted">—</span> :
            <span className={change < 0 ? 'trend down' : 'trend'}>{change < 0 ? <ArrowDownRight size={13} /> : <ArrowUpRight size={13} />}{Math.abs(change).toFixed(1)}%</span>} <span>vs. prior period</span></div>
        </article>
      })}
    </section>
    <div className="dashboard-grid charts">
      <section className="panel chart-panel">
        <div className="panel-head"><div><h2>Financial performance</h2><p>Monthly movement in the selected period</p></div>
          <label className="button secondary small select-button"><select aria-label="Chart metric" value={chartMode} onChange={e => setChartMode(e.target.value)}>
            {['Revenue and expenses', 'Net profit', 'Cash flow'].map(option => <option key={option}>{option}</option>)}
          </select><ChevronDown size={14} /></label></div>
        <div className="chart-legend">{chartMode === 'Revenue and expenses' ? <><span><i />Revenue</span><span><i className="light" />Expenses</span></> : <span><i />{chartMode}</span>}</div>
        <div className="chart-main" role="img" aria-label={hasBar ? 'Monthly ' + chartMode.toLowerCase() : 'No posted transactions in this period'}>
          <div className="axis-y">{[1, .75, .5, .25, 0].map(fraction => <span key={fraction}>{hasBar ? new Intl.NumberFormat('en', { notation: 'compact', maximumFractionDigits: 1 }).format((negative ? 2 * fraction - 1 : fraction) * top / 100) : fraction === 0 ? '0' : '—'}</span>)}</div>
          <div className="chart-plot" style={{ gridTemplateColumns: `repeat(${Math.max(1, months.length)}, minmax(${months.length > 18 ? 26 : 18}px, 1fr))` }}>
            <div className="gridlines">{[0, 1, 2, 3, 4].map(line => <div key={line} />)}</div>
            {months.map(month => <div className="month" key={month.month}><div className="bars">{amounts(month).map((amount, index) =>
              <span key={index} title={`${monthLabel(month.month)} · ${money(amount, currency)}`} className={index === 1 ? 'bar light' : 'bar'} style={{
                height: `${Math.abs(amount) / top * (negative ? 50 : 100)}%`,
                bottom: negative ? `${amount >= 0 ? 50 : 50 - Math.abs(amount) / top * 50}%` : 0,
                marginLeft: amounts(month).length === 1 ? 0 : index === 0 ? '-16%' : '16%',
              }} />)}</div><span className="axis-x">{monthLabel(month.month)}</span></div>)}
            {!hasBar && <div className="chart-empty"><span><TrendingUp size={21} /></span><strong>{chartData ? 'No movement for this metric' : 'No posted transactions yet'}</strong><small>Activity will appear here after posting.</small></div>}
          </div>
        </div>
      </section>
      <section className="panel breakdown-panel"><div className="panel-head"><div><h2>Expense breakdown</h2><p>Spending by account</p></div><span className="panel-icon"><Wallet size={17} /></span></div>
        <Breakdown data={data?.expenseBreakdown ?? []} currency={currency} />
      </section>
    </div>
    <div className="dashboard-grid activities">
      <section className="panel"><div className="panel-head"><div><h2>Recent activity</h2><p>Latest entries posted to your ledger</p></div>
        {company && <a href="#journals" className="text-link">View journals <ArrowRight size={14} /></a>}</div>
        {data?.activity.length ? <div className="activity-list">{data.activity.map(item => <a href={`#journals/${item.id}`} key={item.id} className="activity-row"><span className="activity-icon"><ArrowLeftRight size={16} /></span>
          <span><strong>{item.memo}</strong><small>{item.number} &middot; {shortDate(item.date)}</small></span><strong>{money(item.amount, currency)}</strong></a>)}</div>
          : <Empty title="No recent activity" detail="Posted journals will appear here." />}
      </section>
      <section className="panel"><div className="panel-head"><div><h2>Outstanding documents</h2><p>Invoices and bills awaiting payment</p></div><span className="panel-icon"><ClipboardList size={17} /></span></div>
        {data?.due.length ? <div className="activity-list">{data.due.map(item => <a href={item.number.startsWith('INV-') ? `#invoices/${item.id}` : `#bills/${item.id}`} key={item.id} className="activity-row">
          <span className="activity-icon"><FileText size={16} /></span><span><strong>{item.contact}</strong><small>{item.number} &middot; {shortDate(item.dueDate)}</small></span>
          <strong>{money(item.outstanding, currency)}</strong></a>)}</div> : <Empty title="Nothing awaiting payment" detail="Open invoices and bills will appear here." />}
      </section>
    </div>
  </div>
}

const palette = ['#2459dd', '#5c83f6', '#88a7fc', '#a9bcf3', '#654cbe', '#44a5ac', '#ecc695', '#bfc8da']
function Breakdown({ data, currency }: { data: { name: string; amount: number }[]; currency: string }) {
  const total = data.reduce((sum, item) => sum + item.amount, 0)
  let offset = 0
  const segments = data.map((item, index) => {
    const start = offset
    offset += item.amount / total * 100
    return `${palette[index]} ${start}% ${offset}%`
  }).join(', ')
  return <div className="breakdown-body">
    <div className="donut" style={{ background: total ? `conic-gradient(${segments})` : undefined }}>
      <div><small>Total expenses</small><strong>{money(total, currency, false)}</strong></div>
    </div>
    {data.length ? <ul className="breakdown-list">{data.map((item, index) => <li key={item.name}><span><i style={{ background: palette[index] }} />{item.name}</span><strong>{money(item.amount, currency, false)}</strong></li>)}</ul>
      : <span className="muted donut-empty">No expenses in this period</span>}
  </div>
}
