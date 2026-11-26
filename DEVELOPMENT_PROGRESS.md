# Development progress

## Implemented

| Area | Working through the application |
| --- | --- |
| Local installation | Self-contained Windows x64 desktop build, WebView2 in a native window, in-process local API, SQLite migrations and separate company books |
| Company setup | Company details, currency, branches, default and custom accounts, financial years, period locks and retained-earnings close |
| Bookkeeping | Balanced manual drafts, editing, approval, posting and reversal. SQLite guards posted journals and audit records. |
| Sales and purchases | Customers, suppliers, invoices, bills, credit and debit price notes, partial and multi-document allocations, dated aging and contact statements |
| Cash and banking | Cash and bank accounts, cash book, bank movements through journals, CSV import, one-to-one matching and completed reconciliation history |
| Expenses and inventory | Cash expenses, recurring draft generation, products, company-wide FIFO or weighted-average costing, stock issue and receipt, valuation and eligible full reversals |
| Fixed assets | Acquisition, straight-line and reducing-balance schedules, disposal and a dated asset register |
| Tax entry | Effective-dated VAT and generic invoice tax codes, tax-inclusive and tax-exclusive amounts, tax transaction register and balances for manually posted tax accounts |
| Reports | Posted-ledger dashboard, general ledger, trial balance, income statement, balance sheet, indirect cash flow, changes in equity, selected ratios, year-over-year income and budget variance |
| Records and exports | Local validated attachments, activity audit, PDF documents and receipts, report CSV/XLSX/PDF, manual and daily backups, validated offline restore |

## API

API routes use `/api/v1`. `/health`, `/backup` and `/companies` operate at the installation level. Company data lives under `/companies/{companyId}`.

| Company endpoints | Operations |
| --- | --- |
| `/accounts`, `/branches`, `/years`, `/periods` | Manage company configuration, lock a period, close a year |
| `/journals`, `/documents` | List and save drafts, approve and post, reverse or void |
| `/contacts`, `/payments`, `/open-items` | Manage counterparties, allocate and reverse payments, list open documents as of a date |
| `/notes`, `/documents/{id}/notes` | List, post, reverse and export linked credit and debit notes |
| `/products`, `/stock`, `/tax-codes` | Manage products, post stock adjustments and configure effective rates |
| `/bank-lines`, `/bank-reconciliations` | Import and match statement data and complete reconciliations |
| `/assets`, `/budgets`, `/recurring-expenses` | Asset accounting, budget targets and reviewable recurring drafts |
| `/{owner}/{id}/attachments`, `/attachments/{id}` | Upload, list and download company-scoped files |
| `/dashboard`, `/reports/{kind}`, `/reports/{kind}/export/{format}`, `/audit` | Read ledger-based data, export reports and review changes |

## Migrations

- **InitialBooks** creates companies, accounts, periods, journals, documents, allocations, inventory and audit tables.
- **LedgerGuards** enforces journal balancing, company scope, posting period locks and immutability in SQLite.
- **BusinessOperations** adds statement reconciliation, assets, attachments, budget and recurring tables and cash flow classification.
- **DocumentNotes** adds linked credit and debit notes and document credit balances.

## Verification

Eight xUnit integration tests passed against migrated SQLite databases. Coverage includes posting and reversal, company isolation, locked periods, payment idempotency, credit notes, FIFO, reconciliation, year end, fixed assets, cash flow, recurring drafts, budgets, attachments, exports and backup restore.

The Playwright scenario passed company creation, invoice posting, payment allocation, financial statements, imported bank reconciliation, credit notes, PDF and database downloads, and mobile navigation. The packaged Windows executable started from a different working directory, served its bundled UI and API, applied migrations, and created the daily SQLite snapshot. See the README for test commands.

The desktop smoke test opened the self-contained build in WebView2, verified that the private local API rejects requests without the desktop session, created two companies, and confirmed that the database and selected company persisted after reopening. It also downloaded a SQLite backup and restored both companies into a separate data folder using the packaged executable. Native file dialog inspection remains open because the computer-use approval timed out.

## Pending and known limitations

- Close the remaining gap in old-balance onboarding with a dedicated way to load existing receivable and payable documents and opening stock in bulk.
- Add partial physical stock returns, refund workflows, and warehouse or branch stock balances and transfers. Current credit and debit notes are price adjustments. Tracked purchase adjustments require an eligible full source-document reversal. The inventory cost pool belongs to the company.
- Add fixed-asset transfers and revaluations, dedicated employee records and optional payroll.
- Extend tax configuration with SSCL threshold and turnover calculations, withholding allocation, tax period close and validated filing exports. These use separate manual postings today. Consult the applicable tax rules before preparing returns. [Sri Lanka Inland Revenue Department tax publications](https://www.ird.gov.lk/en/publications/SitePages/acts.aspx)
- Add compound bank matches, fully configurable document numbering, broader financial ratios, cash-basis statements and deeper liquidity analysis.
- Add scheduled report delivery, email notifications, and higher-volume testing. Automated local maintenance currently creates backup files and generates due expense drafts while the program is open.
- This edition uses a Windows-local deployment and one operator. Hosted access, PostgreSQL and multi-user roles are outside that deployment model.
