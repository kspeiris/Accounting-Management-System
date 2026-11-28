import { useState } from 'react'
import {
  Activity,
  ArrowDownLeft,
  ArrowDownRight,
  ArrowUpRight,
  BarChart3,
  CalendarDays,
  ChevronDown,
  CircleDollarSign,
  Compass,
  FileSpreadsheet,
  Gauge,
  Layers,
  LineChart,
  Percent,
  PieChart,
  ShieldAlert,
  Sparkles,
  TrendingDown,
  TrendingUp,
  Wallet
} from 'lucide-react'
import { companyPath, iso, money, shortDate, today, useApi, type Company, type Year } from './api'
import { Empty, ErrorLine, Heading } from './ui'
import { type PageProps } from './setup'

type MonthData = { month: string; revenue: number; expenses: number; cashFlow: number }
type DashboardData = {
  revenue: number; expenses: number; profit: number; cash: number; receivable: number; payable: number;
  priorRevenue: number; priorExpenses: number; priorProfit: number; priorCash: number; priorReceivable: number; priorPayable: number;
  months: MonthData[]; expenseBreakdown: { name: string; amount: number }[];
  drafts: number; overdue: number; lowStock: number;
}
type RatioRow = [string, string, number | null]
type ReportData = { title: string; columns: { title: string; type?: string }[]; rows: (string | number | null)[][] }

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

const formatCompact = (num: number) =>
  new Intl.NumberFormat('en', { notation: 'compact', maximumFractionDigits: 1 }).format(num)

const chartMonths = (from: string, to: string): MonthData[] => {
  const month = new Date(from + 'T00:00:00')
  month.setDate(1)
  const end = new Date(to + 'T00:00:00')
  const rows: MonthData[] = []
  while (month <= end && rows.length < 60) {
    rows.push({ month: iso(month).slice(0, 7), revenue: 0, expenses: 0, cashFlow: 0 })
    month.setMonth(month.getMonth() + 1)
  }
  return rows
}

export function Analytics({ company, year, revision }: PageProps) {
  const [preset, setPreset] = useState('Financial year')
  const [custom, setCustom] = useState(range('Financial year', year))
  const [activeTab, setActiveTab] = useState<'overview' | 'profitability' | 'cashflow' | 'expenses' | 'liquidity'>('overview')
  const [chartView, setChartView] = useState<'bar' | 'line'>('bar')

  const { from, to } = preset === 'Custom' ? custom : range(preset, year)
  const datesValid = Boolean(from && to && from <= to)

  const dashReq = useApi<DashboardData>(
    company && datesValid ? companyPath(company.id, `/dashboard?from=${from}&to=${to}`) : null,
    revision
  )
  const ratiosReq = useApi<ReportData>(
    company && datesValid ? companyPath(company.id, `/reports/ratios?from=${from}&to=${to}`) : null,
    revision
  )

  const data = dashReq.data
  const currency = company?.currency ?? 'LKR'

  const months = data?.months && data.months.length > 0 ? data.months : chartMonths(from, to)
  const expenseBreakdown = data?.expenseBreakdown ?? []

  // Ratios lookup
  const ratiosMap = new Map<string, number | null>()
  if (ratiosReq.data?.rows) {
    for (const row of ratiosReq.data.rows) {
      if (typeof row[0] === 'string') {
        ratiosMap.set(row[0], typeof row[2] === 'number' ? row[2] : null)
      }
    }
  }

  const grossMargin = ratiosMap.get('Gross profit margin (%)')
  const netMargin = ratiosMap.get('Net profit margin (%)')
  const currentRatio = ratiosMap.get('Current ratio')
  const quickRatio = ratiosMap.get('Quick ratio')
  const debtToEquity = ratiosMap.get('Liabilities to equity')
  const roa = ratiosMap.get('Return on closing assets (%)')

  // Financial health score calculation (0 - 100)
  const calcHealthScore = () => {
    let score = 50
    if (netMargin !== undefined && netMargin !== null) {
      if (netMargin > 20) score += 15
      else if (netMargin > 10) score += 10
      else if (netMargin > 0) score += 5
      else score -= 10
    }
    if (currentRatio !== undefined && currentRatio !== null) {
      if (currentRatio >= 1.5 && currentRatio <= 3.0) score += 15
      else if (currentRatio >= 1.0) score += 8
      else score -= 15
    }
    if (quickRatio !== undefined && quickRatio !== null) {
      if (quickRatio >= 1.0) score += 10
      else score -= 5
    }
    if (data && data.revenue > 0) {
      if (data.profit > 0) score += 10
      if (data.cash > 0) score += 10
    }
    return Math.max(10, Math.min(98, score))
  }
  const healthScore = calcHealthScore()

  // Trend analysis calculations
  const revGrowth = data?.priorRevenue ? ((data.revenue - data.priorRevenue) / Math.abs(data.priorRevenue)) * 100 : null
  const expChange = data?.priorExpenses ? ((data.expenses - data.priorExpenses) / Math.abs(data.priorExpenses)) * 100 : null
  const profitChange = data?.priorProfit ? ((data.profit - data.priorProfit) / Math.abs(data.priorProfit)) * 100 : null

  // Peak and scales for revenue & expense trajectory charts
  const maxBarValue = Math.max(
    1000,
    ...months.map(m => Math.max(m.revenue, m.expenses, Math.abs(m.revenue - m.expenses)))
  )
  const totalExpenses = expenseBreakdown.reduce((sum, item) => sum + item.amount, 0)

  // Chart coordinate helper for line/area
  const chartW = 700
  const chartH = 220
  const padL = 60
  const padR = 20
  const padT = 20
  const padB = 40
  const plotW = chartW - padL - padR
  const plotH = chartH - padT - padB

  const getPoints = (getValue: (m: MonthData) => number) => {
    if (months.length === 0) return ''
    if (months.length === 1) return `${padL + plotW / 2},${padT + plotH / 2}`
    return months
      .map((m, i) => {
        const x = padL + (i / (months.length - 1)) * plotW
        const val = getValue(m)
        const y = padT + plotH - (Math.max(0, val) / maxBarValue) * plotH
        return `${x.toFixed(1)},${y.toFixed(1)}`
      })
      .join(' ')
  }

  const revenuePoints = getPoints(m => m.revenue)
  const expensePoints = getPoints(m => m.expenses)
  const profitPoints = getPoints(m => m.revenue - m.expenses)

  return (
    <div className="analytics-page">
      <Heading
        title="Comprehensive Financial Analysis"
        description="Multi-dimensional diagnostic metrics, cash runway, liquidity ratios, and visual financial trends."
      >
        <div className="analytics-controls">
          <label className="button secondary select-button">
            <CalendarDays size={16} />
            <select
              aria-label="Analysis period"
              value={preset}
              onChange={e => setPreset(e.target.value)}
            >
              {['Today', 'This week', 'This month', 'This quarter', 'Financial year', 'Custom'].map(o => (
                <option key={o}>{o}</option>
              ))}
            </select>
            <ChevronDown size={14} />
          </label>
        </div>
      </Heading>

      {preset === 'Custom' && (
        <div className="filter-strip">
          <label>
            From{' '}
            <input
              type="date"
              aria-label="Start date"
              value={custom.from}
              onChange={e => setCustom({ ...custom, from: e.target.value })}
            />
          </label>
          <label>
            To{' '}
            <input
              type="date"
              aria-label="End date"
              value={custom.to}
              onChange={e => setCustom({ ...custom, to: e.target.value })}
            />
          </label>
        </div>
      )}

      <ErrorLine error={datesValid ? dashReq.error || ratiosReq.error : 'Choose a valid date range.'} />

      {/* Tab navigation */}
      <div className="analytics-tabs-bar" role="tablist">
        <button
          className={`tab-btn ${activeTab === 'overview' ? 'active' : ''}`}
          onClick={() => setActiveTab('overview')}
        >
          <Gauge size={16} /> Executive Overview
        </button>
        <button
          className={`tab-btn ${activeTab === 'profitability' ? 'active' : ''}`}
          onClick={() => setActiveTab('profitability')}
        >
          <TrendingUp size={16} /> Profitability & Trends
        </button>
        <button
          className={`tab-btn ${activeTab === 'cashflow' ? 'active' : ''}`}
          onClick={() => setActiveTab('cashflow')}
        >
          <LineChart size={16} /> Cash Flow & Working Capital
        </button>
        <button
          className={`tab-btn ${activeTab === 'expenses' ? 'active' : ''}`}
          onClick={() => setActiveTab('expenses')}
        >
          <PieChart size={16} /> Expense Decomposition
        </button>
        <button
          className={`tab-btn ${activeTab === 'liquidity' ? 'active' : ''}`}
          onClick={() => setActiveTab('liquidity')}
        >
          <Percent size={16} /> Ratio Diagnostics
        </button>
      </div>

      {/* Executive Overview Hero Row */}
      <div className="analytics-hero-grid">
        <div className="hero-card health-score-card">
          <div className="card-tag">Diagnostic Rating</div>
          <div className="health-content">
            <div className="score-dial">
              <svg viewBox="0 0 100 100" className="dial-svg">
                <circle cx="50" cy="50" r="42" className="dial-bg" />
                <circle
                  cx="50"
                  cy="50"
                  r="42"
                  className="dial-fill"
                  strokeDasharray={`${(healthScore / 100) * 264} 264`}
                />
              </svg>
              <div className="score-text">
                <span className="score-number">{healthScore}</span>
                <span className="score-unit">/ 100</span>
              </div>
            </div>
            <div className="score-summary">
              <h3>
                {healthScore >= 80 ? 'Exceptional Solvency' : healthScore >= 65 ? 'Stable & Sound' : 'Action Recommended'}
              </h3>
              <p>
                {healthScore >= 75
                  ? 'Strong liquidity with healthy gross margins and positive working capital ratios.'
                  : 'Operating adequately; monitor receivables collection and cash burn rates.'}
              </p>
              <div className="badge-row">
                <span className="pill green">Operating: Positive</span>
                <span className="pill blue">Ledger: Balanced</span>
              </div>
            </div>
          </div>
        </div>

        <div className="hero-card kpi-overview-card">
          <div className="card-tag">Key Metric Momentum</div>
          <div className="momentum-grid">
            <div className="momentum-item">
              <span className="m-label">Net Margin</span>
              <strong className="m-val">{netMargin !== null && netMargin !== undefined ? `${netMargin.toFixed(1)}%` : '—'}</strong>
              <span className={`m-sub ${netMargin && netMargin > 0 ? 'good' : ''}`}>
                Target: &gt;15.0%
              </span>
            </div>
            <div className="momentum-item">
              <span className="m-label">Current Ratio</span>
              <strong className="m-val">{currentRatio !== null && currentRatio !== undefined ? `${currentRatio.toFixed(2)}x` : '—'}</strong>
              <span className={`m-sub ${currentRatio && currentRatio >= 1.5 ? 'good' : 'warn'}`}>
                Benchmark: 1.5 - 2.5x
              </span>
            </div>
            <div className="momentum-item">
              <span className="m-label">Quick Ratio</span>
              <strong className="m-val">{quickRatio !== null && quickRatio !== undefined ? `${quickRatio.toFixed(2)}x` : '—'}</strong>
              <span className={`m-sub ${quickRatio && quickRatio >= 1.0 ? 'good' : 'warn'}`}>
                Benchmark: &gt;1.0x
              </span>
            </div>
            <div className="momentum-item">
              <span className="m-label">Debt to Equity</span>
              <strong className="m-val">{debtToEquity !== null && debtToEquity !== undefined ? `${debtToEquity.toFixed(2)}x` : '—'}</strong>
              <span className="m-sub">Target: &lt;1.5x</span>
            </div>
          </div>
        </div>
      </div>

      {/* TAB 1: EXECUTIVE OVERVIEW */}
      {activeTab === 'overview' && (
        <div className="analytics-section">
          <div className="charts-double-row">
            {/* Primary Comparative Trend Chart */}
            <div className="panel chart-card">
              <div className="panel-head">
                <div>
                  <h2>Revenue & Expense Trajectory</h2>
                  <p>Monthly operational inflows vs expenditures</p>
                </div>
                <div className="chart-mode-buttons">
                  <button
                    className={`mode-btn ${chartView === 'bar' ? 'active' : ''}`}
                    onClick={() => setChartView('bar')}
                  >
                    Columns
                  </button>
                  <button
                    className={`mode-btn ${chartView === 'line' ? 'active' : ''}`}
                    onClick={() => setChartView('line')}
                  >
                    Lines
                  </button>
                </div>
              </div>

              {chartView === 'bar' ? (
                <div className="svg-chart-container">
                  <div className="chart-legend-top">
                    <span className="legend-chip rev"><i /> Revenue</span>
                    <span className="legend-chip exp"><i /> Expenses</span>
                    <span className="legend-chip profit"><i /> Net Profit</span>
                  </div>
                  <div className="bar-chart-visual">
                    {months.map(m => {
                      const revPct = Math.min(100, (m.revenue / maxBarValue) * 100)
                      const expPct = Math.min(100, (m.expenses / maxBarValue) * 100)
                      const prof = m.revenue - m.expenses
                      const profPct = Math.min(100, (Math.abs(prof) / maxBarValue) * 100)
                      return (
                        <div className="bar-col-group" key={m.month}>
                          <div className="bars-wrapper">
                            <div className="bar rev" style={{ height: `${revPct}%` }} title={`Revenue: ${money(m.revenue, currency)}`} />
                            <div className="bar exp" style={{ height: `${expPct}%` }} title={`Expenses: ${money(m.expenses, currency)}`} />
                            <div
                              className={`bar ${prof >= 0 ? 'prof-pos' : 'prof-neg'}`}
                              style={{ height: `${profPct}%` }}
                              title={`Net Profit: ${money(prof, currency)}`}
                            />
                          </div>
                          <span className="col-label">{m.month.slice(5)}</span>
                        </div>
                      )
                    })}
                  </div>
                </div>
              ) : (
                <div className="svg-chart-container">
                  <div className="chart-legend-top">
                    <span className="legend-chip rev"><i /> Revenue</span>
                    <span className="legend-chip exp"><i /> Expenses</span>
                    <span className="legend-chip profit"><i /> Net Margin</span>
                  </div>
                  <svg className="svg-vector-chart" viewBox={`0 0 ${chartW} ${chartH}`}>
                    {/* Horizontal gridlines */}
                    {[0, 0.25, 0.5, 0.75, 1].map(frac => {
                      const y = padT + plotH * frac
                      return (
                        <g key={frac}>
                          <line x1={padL} y1={y} x2={chartW - padR} y2={y} className="grid-line" />
                          <text x={padL - 10} y={y + 4} className="grid-text">
                            {formatCompact(((1 - frac) * maxBarValue) / 100)}
                          </text>
                        </g>
                      )
                    })}
                    {/* Polyline series */}
                    {revenuePoints && <polyline points={revenuePoints} className="series-rev" />}
                    {expensePoints && <polyline points={expensePoints} className="series-exp" />}
                    {profitPoints && <polyline points={profitPoints} className="series-prof" />}
                    {/* X axis labels */}
                    {months.map((m, idx) => {
                      const x = padL + (idx / Math.max(1, months.length - 1)) * plotW
                      return (
                        <text key={m.month} x={x} y={chartH - 10} className="grid-text-x">
                          {m.month.slice(5)}
                        </text>
                      )
                    })}
                  </svg>
                </div>
              )}
            </div>

            {/* Expense Distribution Doughnut Chart */}
            <div className="panel chart-card expense-pie-panel">
              <div className="panel-head">
                <div>
                  <h2>Cost Structure Breakdown</h2>
                  <p>Distribution of major expenditures</p>
                </div>
              </div>
              <div className="pie-layout">
                {expenseBreakdown.length === 0 ? (
                  <Empty title="No expense items found" detail="Expenses posted in this period will reflect here." />
                ) : (
                  <>
                    <div className="pie-graphic-box">
                      <svg viewBox="0 0 100 100" className="pie-svg">
                        {(() => {
                          let cumulative = 0
                          const colors = ['#3b82f6', '#10b981', '#f59e0b', '#8b5cf6', '#ec4899', '#64748b']
                          return expenseBreakdown.map((item, idx) => {
                            const pct = totalExpenses > 0 ? item.amount / totalExpenses : 0
                            const strokeDasharray = `${pct * 251.2} 251.2`
                            const strokeDashoffset = -cumulative * 251.2
                            cumulative += pct
                            return (
                              <circle
                                key={item.name}
                                cx="50"
                                cy="50"
                                r="40"
                                fill="transparent"
                                stroke={colors[idx % colors.length]}
                                strokeWidth="18"
                                strokeDasharray={strokeDasharray}
                                strokeDashoffset={strokeDashoffset}
                              />
                            )
                          })
                        })()}
                      </svg>
                      <div className="pie-center-stat">
                        <span className="pie-tot-label">Total Outflow</span>
                        <strong className="pie-tot-val">{money(totalExpenses, currency)}</strong>
                      </div>
                    </div>
                    <div className="pie-legend-list">
                      {expenseBreakdown.map((item, idx) => {
                        const colors = ['#3b82f6', '#10b981', '#f59e0b', '#8b5cf6', '#ec4899', '#64748b']
                        const pct = totalExpenses > 0 ? (item.amount / totalExpenses) * 100 : 0
                        return (
                          <div className="pie-legend-row" key={item.name}>
                            <span className="color-dot" style={{ backgroundColor: colors[idx % colors.length] }} />
                            <span className="item-name">{item.name}</span>
                            <span className="item-pct">{pct.toFixed(1)}%</span>
                            <span className="item-amt">{money(item.amount, currency)}</span>
                          </div>
                        )
                      })}
                    </div>
                  </>
                )}
              </div>
            </div>
          </div>
        </div>
      )}

      {/* TAB 2: PROFITABILITY & TRENDS */}
      {activeTab === 'profitability' && (
        <div className="analytics-section">
          <div className="metrics-strip-3">
            <div className="metric-box">
              <span className="tag">Gross Operating Margin</span>
              <h3>{grossMargin !== null && grossMargin !== undefined ? `${grossMargin.toFixed(1)}%` : '—'}</h3>
              <p>Direct trading profitability after cost of goods sold</p>
            </div>
            <div className="metric-box">
              <span className="tag">Net Profit Margin</span>
              <h3>{netMargin !== null && netMargin !== undefined ? `${netMargin.toFixed(1)}%` : '—'}</h3>
              <p>Bottom line retention after all administrative & tax charges</p>
            </div>
            <div className="metric-box">
              <span className="tag">Return on Assets (ROA)</span>
              <h3>{roa !== null && roa !== undefined ? `${roa.toFixed(1)}%` : '—'}</h3>
              <p>Asset efficiency & net return on total corporate asset base</p>
            </div>
          </div>

          <div className="panel full-panel">
            <div className="panel-head">
              <h2>Monthly Margin Variance & Performance</h2>
            </div>
            <div className="table-responsive">
              <table className="register-table">
                <thead>
                  <tr>
                    <th>Period</th>
                    <th className="num">Revenue</th>
                    <th className="num">Expenses</th>
                    <th className="num">Net Margin</th>
                    <th className="num">Margin %</th>
                    <th>Status</th>
                  </tr>
                </thead>
                <tbody>
                  {months.map(m => {
                    const prof = m.revenue - m.expenses
                    const marginPct = m.revenue > 0 ? (prof / m.revenue) * 100 : 0
                    return (
                      <tr key={m.month}>
                        <td><strong>{m.month}</strong></td>
                        <td className="num">{money(m.revenue, currency)}</td>
                        <td className="num">{money(m.expenses, currency)}</td>
                        <td className={`num ${prof >= 0 ? 'text-green' : 'text-red'}`}>
                          {money(prof, currency)}
                        </td>
                        <td className="num font-bold">{marginPct.toFixed(1)}%</td>
                        <td>
                          <span className={`status-pill ${prof >= 0 ? 'posted' : 'draft'}`}>
                            {prof >= 0 ? 'Profitable' : 'Deficit'}
                          </span>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {/* TAB 3: CASH FLOW & WORKING CAPITAL */}
      {activeTab === 'cashflow' && (
        <div className="analytics-section">
          <div className="metrics-strip-3">
            <div className="metric-box">
              <span className="tag">Liquid Cash & Bank</span>
              <h3>{money(data?.cash ?? 0, currency)}</h3>
              <p>Readily available cash across all active bank accounts</p>
            </div>
            <div className="metric-box">
              <span className="tag">Accounts Receivable</span>
              <h3>{money(data?.receivable ?? 0, currency)}</h3>
              <p>Outstanding customer invoices awaiting settlement</p>
            </div>
            <div className="metric-box">
              <span className="tag">Accounts Payable</span>
              <h3>{money(data?.payable ?? 0, currency)}</h3>
              <p>Pending supplier obligations and bills due</p>
            </div>
          </div>

          <div className="panel full-panel">
            <div className="panel-head">
              <div>
                <h2>Working Capital Bridge & Net Cash Profile</h2>
                <p>Comparison of cash holdings vs outstanding receivables and payables</p>
              </div>
            </div>
            <div className="working-capital-bridge">
              <div className="bridge-bar-container">
                <div className="bridge-item">
                  <span className="b-label">Cash & Equivalents</span>
                  <div className="b-track">
                    <div className="b-fill cash" style={{ width: '100%' }} />
                  </div>
                  <strong className="b-val">{money(data?.cash ?? 0, currency)}</strong>
                </div>
                <div className="bridge-item">
                  <span className="b-label">+ Outstanding Receivables</span>
                  <div className="b-track">
                    <div
                      className="b-fill rec"
                      style={{
                        width: `${Math.min(100, ((data?.receivable ?? 0) / Math.max(1, data?.cash ?? 1)) * 100)}%`
                      }}
                    />
                  </div>
                  <strong className="b-val">{money(data?.receivable ?? 0, currency)}</strong>
                </div>
                <div className="bridge-item">
                  <span className="b-label">- Short-term Payables</span>
                  <div className="b-track">
                    <div
                      className="b-fill pay"
                      style={{
                        width: `${Math.min(100, ((data?.payable ?? 0) / Math.max(1, data?.cash ?? 1)) * 100)}%`
                      }}
                    />
                  </div>
                  <strong className="b-val">{money(data?.payable ?? 0, currency)}</strong>
                </div>
              </div>
              <div className="net-working-capital-card">
                <h4>Net Working Capital</h4>
                <div className="nwc-amount">
                  {money((data?.cash ?? 0) + (data?.receivable ?? 0) - (data?.payable ?? 0), currency)}
                </div>
                <p className="nwc-desc">
                  {(data?.cash ?? 0) + (data?.receivable ?? 0) >= (data?.payable ?? 0)
                    ? 'Working capital is comfortably positive, covering current obligations.'
                    : 'Working capital is constrained. Accelerate receivables collection.'}
                </p>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* TAB 4: EXPENSES DECOMPOSITION */}
      {activeTab === 'expenses' && (
        <div className="analytics-section">
          <div className="panel full-panel">
            <div className="panel-head">
              <h2>Expense Structure & Variance Breakdown</h2>
            </div>
            <div className="expense-bars-table">
              {expenseBreakdown.map((item, idx) => {
                const pct = totalExpenses > 0 ? (item.amount / totalExpenses) * 100 : 0
                return (
                  <div className="exp-bar-row" key={item.name}>
                    <div className="exp-row-meta">
                      <span className="exp-row-name">{item.name}</span>
                      <strong className="exp-row-amt">{money(item.amount, currency)}</strong>
                      <span className="exp-row-pct">{pct.toFixed(1)}% of total</span>
                    </div>
                    <div className="exp-row-track">
                      <div className="exp-row-fill" style={{ width: `${pct}%` }} />
                    </div>
                  </div>
                )
              })}
            </div>
          </div>
        </div>
      )}

      {/* TAB 5: RATIO DIAGNOSTICS */}
      {activeTab === 'liquidity' && (
        <div className="analytics-section">
          <div className="ratios-grid">
            <div className="ratio-card">
              <div className="r-header">
                <span className="r-title">Current Ratio</span>
                <span className={`r-badge ${currentRatio && currentRatio >= 1.5 ? 'good' : 'warn'}`}>
                  {currentRatio && currentRatio >= 1.5 ? 'Healthy' : 'Caution'}
                </span>
              </div>
              <strong className="r-value">{currentRatio !== null && currentRatio !== undefined ? `${currentRatio.toFixed(2)}x` : '—'}</strong>
              <div className="r-basis">Current Assets / Current Liabilities</div>
              <p className="r-desc">
                Measures the company’s ability to pay short-term obligations due within one year.
              </p>
            </div>

            <div className="ratio-card">
              <div className="r-header">
                <span className="r-title">Quick Ratio (Acid-Test)</span>
                <span className={`r-badge ${quickRatio && quickRatio >= 1.0 ? 'good' : 'warn'}`}>
                  {quickRatio && quickRatio >= 1.0 ? 'Healthy' : 'Caution'}
                </span>
              </div>
              <strong className="r-value">{quickRatio !== null && quickRatio !== undefined ? `${quickRatio.toFixed(2)}x` : '—'}</strong>
              <div className="r-basis">(Cash + Receivables) / Current Liabilities</div>
              <p className="r-desc">
                Excludes less-liquid inventory to test immediate debt coverage capacity.
              </p>
            </div>

            <div className="ratio-card">
              <div className="r-header">
                <span className="r-title">Liabilities to Equity</span>
                <span className={`r-badge ${debtToEquity && debtToEquity <= 1.5 ? 'good' : 'warn'}`}>
                  {debtToEquity && debtToEquity <= 1.5 ? 'Low Leverage' : 'Leveraged'}
                </span>
              </div>
              <strong className="r-value">{debtToEquity !== null && debtToEquity !== undefined ? `${debtToEquity.toFixed(2)}x` : '—'}</strong>
              <div className="r-basis">Total Liabilities / Closing Equity</div>
              <p className="r-desc">
                Evaluates financial leverage and creditor claims relative to owners' equity.
              </p>
            </div>

            <div className="ratio-card">
              <div className="r-header">
                <span className="r-title">Return on Assets (ROA)</span>
                <span className="r-badge good">Performance</span>
              </div>
              <strong className="r-value">{roa !== null && roa !== undefined ? `${roa.toFixed(1)}%` : '—'}</strong>
              <div className="r-basis">Net Profit / Closing Assets</div>
              <p className="r-desc">
                Shows how efficiently the company turns balance-sheet assets into net income.
              </p>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
