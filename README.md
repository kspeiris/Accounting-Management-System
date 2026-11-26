# Ledgerdesk

Ledgerdesk is a single-user Windows desktop accounting application. Its own window displays the accounting workspace, and SQLite holds the books, attached documents and audit trail. One operator can manage multiple companies, each with its own accounts, branches, periods and base currency. LKR is the setup default.

## Start on Windows

Open `dist\Ledgerdesk-Desktop\Ledgerdesk.exe` from the published folder. To move or share the app, extract `dist\Ledgerdesk-Windows-x64.zip` and open `Ledgerdesk.exe` inside it. Keep the accompanying files in the same folder. The desktop app uses the Microsoft Edge WebView2 Evergreen Runtime. The self-contained package includes .NET. [Microsoft WebView2 Runtime distribution](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution)

For development, install the .NET 10 SDK and Node.js 22.12 or later, then run this from the project directory.

```powershell
powershell -ExecutionPolicy Bypass -File .\Start-Ledgerdesk.ps1
```

The launcher builds and opens the desktop window. Closing the window stops the service. Use `-NoBuild` once the desktop Release build exists. For browser development, `-Web` opens the browser and `-NoBrowser` starts the API only. `-Port` applies to those two modes.

The desktop app opens the same default database at `%LOCALAPPDATA%\Ledgerdesk\ledger.sqlite`. Close the old browser version before opening the same books in the desktop app. Pass `-DataDirectory "C:\path\to\books"` to the launcher for a separate data folder. Keep the data folder on a local disk. Windows account access controls protect the local files.

## Set up the first company

1. Choose **Create company**, set the currency and fiscal dates, and select FIFO or weighted average inventory costing.
2. Review the seeded chart of accounts. Add your own accounts, branches, customers, suppliers, products and effective-dated tax codes.
3. Record a balanced opening journal for ordinary ledger accounts. Create and post an invoice, bill, expense or manual journal. Drafts appear in the registers. Posted transactions feed the dashboard and reports.
4. Use the customer or supplier payment register to allocate a receipt or payment. Review receivable or payable aging and compare the trial balance to the financial statements.

For cash flow, choose a classification on the source transaction when it differs from operating activity. Asset acquisitions and disposals use investing activity. The indirect cash flow report reconciles closing cash to the ledger.

For bank reconciliation, import a UTF-8 CSV with the header `date,reference,description,amount`, ISO dates, stable unique bank references and signed amounts. On the first reconciliation, imported and matched activity needs to include any bank opening balance. Match each imported line to a posted movement before completing the period.

## Back up and restore

Use **Backup & restore** to save a consistent database snapshot. The desktop app opens a Windows **Save As** dialog for backups, attachments and exports. While Ledgerdesk is open, the first maintenance run of each day also creates a snapshot under the data folder’s `Backups` directory. The same maintenance task generates due recurring expenses as drafts.

In the desktop window, select **File → Restore backup…** and choose a SQLite backup. Ledgerdesk stops its service, checks the backup, saves the existing books and reopens the workspace. For a command-line restore, close Ledgerdesk and run the following.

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

Run `deployment/Publish-Ledgerdesk.ps1 -SelfContained` from PowerShell to publish Windows x64 to `dist/Ledgerdesk-Desktop` with the .NET runtimes included. The framework-dependent build requires the .NET 10 Desktop and ASP.NET Core runtimes. After publishing, run `npm.cmd run test:desktop` from the web project directory to check the installed WebView2 integration against an isolated SQLite fixture.

See [architecture](docs/architecture.md) and [development progress](DEVELOPMENT_PROGRESS.md).
