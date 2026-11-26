# Ledgerdesk

Ledgerdesk is a single-user accounting application for Windows. ASP.NET Core serves the React interface on the loopback address. SQLite holds the books, attached documents and audit trail. One operator can manage multiple companies, each with its own accounts, branches, periods and base currency. LKR is the setup default.

## Start on Windows

Install the .NET 10 SDK and Node.js 22.12 or later. From the project directory, run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Start-Ledgerdesk.ps1
```

The launcher builds the application and opens it at `http://127.0.0.1:5187/`. Keep the terminal open while using it. Stop it with **Ctrl+C**. Use `-NoBuild` once the release build exists or `-NoBrowser` to open the address yourself. Use `-Port 5190` if the default port is taken.

The published copy in this workspace can also be started by opening `dist\Ledgerdesk\AccountingSystem.API.exe`. Keep its accompanying files in the same folder.

The default database is `%LOCALAPPDATA%\Ledgerdesk\ledger.sqlite`. Pass `-DataDirectory "C:\path\to\books"` to use a separate installation. Keep that folder on a local disk. Windows account access controls protect the local database. Every signed-in person using the same Windows account has access to those books.

## Set up the first company

1. Choose **Create company**, set the currency and fiscal dates, and select FIFO or weighted average inventory costing.
2. Review the seeded chart of accounts. Add your own accounts, branches, customers, suppliers, products and effective-dated tax codes.
3. Record a balanced opening journal for ordinary ledger accounts. Create and post an invoice, bill, expense or manual journal. Drafts appear in the registers. Posted transactions feed the dashboard and reports.
4. Use the customer or supplier payment register to allocate a receipt or payment. Review receivable or payable aging and compare the trial balance to the financial statements.

For cash flow, choose a classification on the source transaction when it differs from operating activity. Asset acquisitions and disposals use investing activity. The indirect cash flow report reconciles closing cash to the ledger.

For bank reconciliation, import a UTF-8 CSV with the header `date,reference,description,amount`, ISO dates, stable unique bank references and signed amounts. On the first reconciliation, imported and matched activity needs to include any bank opening balance. Match each imported line to a posted movement before completing the period.

## Back up and restore

Use **Backup & restore** to download a consistent database snapshot. While Ledgerdesk is open, the first maintenance run of each day also creates a snapshot under the data folder’s `Backups` directory. The same maintenance task generates due recurring expenses as drafts. You can generate those drafts manually from **Recurring expenses**.

To restore, close Ledgerdesk and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Start-Ledgerdesk.ps1 -NoBuild -Restore "C:\path\to\backup.sqlite"
```

Use the same `-DataDirectory` you used to launch, if applicable. The restore checks the backup and saves a copy of the existing database before replacement. The next startup applies any pending schema migrations.

## Build, test and package

```powershell
dotnet build AccountingSystem.sln
dotnet test AccountingSystem.sln
Set-Location src/AccountingSystem.Web
npm.cmd ci
npm.cmd run build
npx.cmd playwright install chromium
npm.cmd run test:e2e
```

The end-to-end test starts its own local API on port 5192 and stores test data under the ignored `.local` directory. The browser scenario needs a Debug build and the frontend build. Backend integration tests create their own temporary SQLite databases.

Run `deployment/Publish-Ledgerdesk.ps1` from PowerShell to publish to `dist/Ledgerdesk`. The framework-dependent Windows x64 build requires the .NET 10 ASP.NET Core runtime. Add `-SelfContained` to publish with the runtime.

See [architecture](docs/architecture.md) and [development progress](DEVELOPMENT_PROGRESS.md).
