using System.Globalization;
using AccountingSystem.API;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AccountingSystem.Desktop;

internal sealed class DesktopWindow : Form
{
    private const string BackupFilter = "Ledgerdesk backup (*.sqlite;*.db)|*.sqlite;*.db|All files (*.*)|*.*";
    private readonly Uri _origin;
    private readonly string _dataFolder;
    private readonly string _session;
    private bool _workspaceLoaded;
    private readonly WebView2 _webView = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Label _status = new()
    {
        Dock = DockStyle.Fill, Text = "Opening your books…", TextAlign = ContentAlignment.MiddleCenter,
        BackColor = Color.FromArgb(248, 250, 252), ForeColor = Color.FromArgb(23, 37, 84)
    };

    public string? RestoreFile { get; private set; }

    public DesktopWindow(Uri origin, string dataFolder, string session)
    {
        _origin = origin;
        _dataFolder = dataFolder;
        _session = session;

        Text = "Ledgerdesk";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(650, 480);
        var workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        Size = new Size(Math.Min(1360, workArea.Width), Math.Min(900, workArea.Height));

        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add("&Backup settings", null, (_, _) => NavigateTo("#backups"));
        file.DropDownItems.Add("&Restore backup…", null, (_, _) => ChooseBackup());
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add("E&xit", null, (_, _) => Close());
        var menu = new MenuStrip { Dock = DockStyle.Top };
        menu.Items.Add(file);
        MainMenuStrip = menu;
        Controls.Add(_webView);
        Controls.Add(_status);
        Controls.Add(menu);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            var profile = Path.Combine(_dataFolder, "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            if (IsDisposed || Disposing) return;
            await _webView.EnsureCoreWebView2Async(environment);
            if (IsDisposed || Disposing) return;

            var view = _webView.CoreWebView2;
            view.Settings.AreDevToolsEnabled = false;
            view.Settings.AreBrowserAcceleratorKeysEnabled = false;
            view.Settings.IsStatusBarEnabled = false;
            view.WebMessageReceived += SaveSelectedCompany;
            view.AddWebResourceRequestedFilter(new Uri(_origin, "*").AbsoluteUri,
                CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            view.WebResourceRequested += (_, request) =>
            {
                if (IsAppUrl(request.Request.Uri)) request.Request.Headers.SetHeader(LedgerdeskHost.DesktopSessionHeader, _session);
            };
            view.NavigationStarting += (_, navigation) => navigation.Cancel = !IsAppUrl(navigation.Uri);
            view.NewWindowRequested += (_, window) =>
            {
                window.Handled = true;
                if (IsAppUrl(window.Uri)) view.Navigate(window.Uri);
            };
            view.DownloadStarting += SaveDownload;
            view.NavigationCompleted += (_, navigation) =>
            {
                // WebView2 can report attachment downloads as failed navigations after the workspace is open.
                if (_workspaceLoaded) return;
                if (navigation.IsSuccess && navigation.HttpStatusCode < 400)
                {
                    _workspaceLoaded = true;
                    _status.Visible = false;
                    _webView.Visible = true;
                    _webView.Focus();
                }
                else if (navigation.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                {
                    ShowError("Ledgerdesk could not load the workspace. Close the window and reopen the app.");
                }
            };
            view.ProcessFailed += (_, failure) =>
            {
                if (failure.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                    ShowError("The Windows web renderer closed. Reopen Ledgerdesk to continue.");
            };
            var company = ReadSelectedCompany().ToString(CultureInfo.InvariantCulture);
            await view.AddScriptToExecuteOnDocumentCreatedAsync(
                $"Object.defineProperty(window, 'ledgerdeskDesktop', {{ value: Object.freeze({{ companyId: {company} }}) }});");
            if (!IsDisposed && !Disposing) NavigateTo("");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowError("Install the Microsoft Edge WebView2 Runtime, then reopen Ledgerdesk.");
        }
        catch (Exception error)
        {
            ShowError($"Ledgerdesk could not open its window. {error.GetBaseException().Message}");
        }
    }

    private bool IsAppUrl(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == _origin.Scheme &&
        uri.Host == _origin.Host && uri.Port == _origin.Port && uri.UserInfo.Length == 0;

    private void NavigateTo(string route) => _webView.CoreWebView2?.Navigate(new Uri(_origin, route).AbsoluteUri);

    private string CompanyPreference => Path.Combine(_dataFolder, "selected-company");

    private int ReadSelectedCompany()
    {
        try
        {
            return File.Exists(CompanyPreference) && int.TryParse(File.ReadAllText(CompanyPreference), NumberStyles.None,
                CultureInfo.InvariantCulture, out var company) ? company : 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private void SaveSelectedCompany(object? sender, CoreWebView2WebMessageReceivedEventArgs message)
    {
        const string prefix = "\"select-company:";
        var json = message.WebMessageAsJson;
        if (!IsAppUrl(message.Source) || !json.StartsWith(prefix, StringComparison.Ordinal) ||
            json[^1] != '"' || !int.TryParse(json.AsSpan(prefix.Length, json.Length - prefix.Length - 1),
                NumberStyles.None, CultureInfo.InvariantCulture, out var company) || company <= 0)
            return;
        try { File.WriteAllText(CompanyPreference, company.ToString(CultureInfo.InvariantCulture)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private void ShowError(string message)
    {
        if (IsDisposed || Disposing) return;
        _webView.Visible = false;
        _status.Text = message;
        _status.Visible = true;
    }

    private void ChooseBackup()
    {
        using var picker = new OpenFileDialog { Title = "Open a Ledgerdesk backup", Filter = BackupFilter };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        if (IsLiveDatabase(picker.FileName))
        {
            MessageBox.Show(this, "Choose a backup file separate from the live database.", "Ledgerdesk");
            return;
        }
        var choice = MessageBox.Show(this,
            "Restore the selected backup? Ledgerdesk will save a copy of your current books before replacing them.",
            "Restore Ledgerdesk backup", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (choice != DialogResult.Yes) return;
        RestoreFile = picker.FileName;
        Close();
    }

    private void SaveDownload(object? sender, CoreWebView2DownloadStartingEventArgs download)
    {
        download.Handled = true;
        var deferral = download.GetDeferral();
        BeginInvoke(() =>
        {
            using (deferral)
            using (var picker = new SaveFileDialog
            {
                Title = "Save from Ledgerdesk", FileName = Path.GetFileName(download.ResultFilePath),
                Filter = "All files (*.*)|*.*", OverwritePrompt = true
            })
            {
                if (picker.ShowDialog(this) != DialogResult.OK)
                {
                    download.Cancel = true;
                    return;
                }
                if (IsLiveDatabase(picker.FileName))
                {
                    download.Cancel = true;
                    MessageBox.Show(this, "Choose a different file name to protect the open books.", "Ledgerdesk");
                    return;
                }
                download.ResultFilePath = picker.FileName;
            }
        });
    }

    private bool IsLiveDatabase(string path)
    {
        var name = Path.GetFullPath(path);
        return new[] { "ledger.sqlite", "ledger.sqlite-wal", "ledger.sqlite-shm", "ledger.lock" }
            .Any(file => string.Equals(name, Path.Combine(_dataFolder, file), StringComparison.OrdinalIgnoreCase));
    }
}
