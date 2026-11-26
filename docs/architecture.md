# Local accounting application

One operator runs Ledgerdesk in a Windows Forms window. WebView2 displays the React interface, and the same process hosts the ASP.NET Core service on an automatically assigned loopback port. The desktop app also supports the existing date, currency, company and branch settings. First run against a fresh database starts with empty books. The default currency is LKR.

## Layers and storage

- Domain defines accounting values and records. Application defines request and response contracts. Infrastructure implements EF Core SQLite persistence, posting workflows and queries. API serves the local React UI and routes requests to infrastructure.
- Companies own branches, periods, accounts, contacts, tax codes, products, journals and source documents. Journal lines are the authoritative general ledger. Source postings and subledger updates commit in a single transaction. Payment allocations link payments to documents. Audit events record changes alongside the transaction.
- Financial calculations use decimal arithmetic. Amounts are stored as signed 64-bit integer minor units with two decimal places per company. Quantities and rates use decimal. Manual and source journal lines require positive one-sided amounts and balanced totals. Posting requires an open period. Corrections use a new journal with swapped debits and credits.
- Automated posting uses a write transaction and unique constraints for originating documents, reference numbers and payment idempotency. Migration runs at startup. A backup takes a consistent SQLite snapshot.

## API

`/api/v1/companies` lists and creates companies. `/api/v1/companies/{companyId}/…` scopes configuration, accounts, periods, journals, contacts, source documents, payments and reports to the selected company. A financial command returns the persisted record or problem details. Reports select posted journal lines by date. `/api/v1/backup` downloads the database snapshot.

## Posting decisions

- Receivable and payable control accounts are updated by source documents, allocations and linked credit or debit notes. Price notes carry forward the original tax treatment, respect the remaining line balances and reduce outstanding balances on their effective date. Full stock returns follow the source-document reversal. FIFO customer returns enter inventory at their original issue cost, in a new receipt layer.
- Branches label financial transactions. Inventory costing and availability are calculated across the company.
- Cash-flow classification is recorded on postings. The indirect report reconciles profit to operating cash and reconciles total cash change against the ledger. Asset acquisition and disposal are classified as investing activity.
- Operating-system permissions protect the local database. The desktop host requires a per-launch session header sent by its WebView2 control. Navigation stays on the application's origin. The separate browser development host is loopback-only and uses the HTTP origin checks without the desktop header.
- Both entry points use the same SQLite database and hold the same ownership lock. The desktop releases its local service when the window closes and replaces the database only after a restore request and integrity checks. Native file dialogs save backups and exports.

## Interface

The application uses a collapsible navigation rail, a company selector, date-filtered dashboard and reports, searchable registers, and clear actions for draft, post and reversal workflows. Deep navy anchors the navigation. Light slate surfaces and restrained blue accents keep dense financial data readable. Status labels include text and color.

The interface uses React, TypeScript, Vite and custom CSS. SkiaSharp renders PDF exports, ClosedXML writes Excel workbooks, and the API handles CSV import and export locally.
