using DotMind.Desktop.Engine.Cloud;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class SettingsPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;
    private readonly TextBox _dataDirBox;
    private readonly ListView _integrationsListView;
    private readonly CheckBox _offlineCheck;
    private readonly CheckBox _cloudSyncCheck;
    private readonly Label _statusLabel;
    private readonly TextBox _claudeKeyBox;
    private readonly TextBox _liblouisDirBox;
    private readonly CheckBox _autoProofreadCheck;

    public SettingsPage(LocalEngine api, AppStateService state)
    {
        _api = api;
        _state = state;
        Padding = new Padding(32);
        AutoScroll = true;

        var title = new Label
        {
            Text = "Sozlamalar",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        // Data folder
        Controls.Add(new Label { Text = "Lokal ma'lumot papkasi:", Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI", 10f, FontStyle.Bold) });
        _dataDirBox = new TextBox
        {
            Text = _api.DataDir,
            Dock = DockStyle.Top,
            Height = 28,
            ReadOnly = true,
            Font = new Font("Segoe UI", 10f),
            BackColor = Color.FromArgb(0xF0, 0xEE, 0xF8),
        };
        Controls.Add(_dataDirBox);

        // Integrations
        Controls.Add(new Label
        {
            Text = "Vositalar holati:",
            Dock = DockStyle.Top,
            Height = 32,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Padding = new Padding(0, 12, 0, 0),
        });

        _integrationsListView = new ListView
        {
            Dock = DockStyle.Top,
            Height = 120,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            Font = new Font("Segoe UI", 9f),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
        };
        _integrationsListView.Columns.Add("Xizmat", 120);
        _integrationsListView.Columns.Add("Vosita", 200);
        _integrationsListView.Columns.Add("Holat", 100);
        Controls.Add(_integrationsListView);

        // -- Secrets (Claude key + Liblouis path) -----------------------------
        Controls.Add(new Label
        {
            Text = "Claude API kalit:",
            Dock = DockStyle.Top,
            Height = 32,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Padding = new Padding(0, 12, 0, 0),
        });
        _claudeKeyBox = new TextBox
        {
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font("Segoe UI", 10f),
            UseSystemPasswordChar = true,
            PlaceholderText = "sk-ant-…",
        };
        Controls.Add(_claudeKeyBox);
        Controls.Add(new Label
        {
            Text = "DPAPI bilan shifrlangan holda %LOCALAPPDATA%\\DotMind ichida saqlanadi. Boshqa foydalanuvchi/kompyuterda ochilmaydi.",
            Dock = DockStyle.Top,
            Height = 18,
            ForeColor = Color.FromArgb(0x77, 0x77, 0x99),
            Font = new Font("Segoe UI", 8f),
        });

        Controls.Add(new Label
        {
            Text = "Liblouis papkasi (liblouis.dll + tables/ joylashgan joy):",
            Dock = DockStyle.Top,
            Height = 32,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Padding = new Padding(0, 12, 0, 0),
        });
        var libRow = new Panel { Dock = DockStyle.Top, Height = 32 };
        _liblouisDirBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 10f),
            PlaceholderText = "C:\\Program Files\\liblouis  (bo'sh qoldirilsa ichki C# vositadan foydalanadi)",
        };
        var browseBtn = new Button
        {
            Text = "Tanlash…",
            Width = 100,
            Dock = DockStyle.Right,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x44, 0x44, 0x66),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f),
            Cursor = Cursors.Hand,
        };
        browseBtn.FlatAppearance.BorderSize = 0;
        browseBtn.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Liblouis o'rnatilgan papkani tanlang",
                ShowNewFolderButton = false,
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
                _liblouisDirBox.Text = dlg.SelectedPath;
        };
        libRow.Controls.Add(_liblouisDirBox);
        libRow.Controls.Add(browseBtn);
        Controls.Add(libRow);

        // Toggles
        var togglePanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 50,
            WrapContents = false,
            Padding = new Padding(0, 12, 0, 4),
        };
        _offlineCheck = new CheckBox { Text = "Offlayn rejim", Width = 140, Height = 28 };
        _cloudSyncCheck = new CheckBox { Text = "Bulutga sinxronlash", Width = 160, Height = 28 };
        _autoProofreadCheck = new CheckBox
        {
            Text = "Tekshiruvni avto-qabul qilish",
            Width = 220,
            Height = 28,
            AccessibleName = "Yoqilsa, Claude tekshiruv takliflari avtomatik qabul qilinadi",
        };
        togglePanel.Controls.AddRange([_offlineCheck, _cloudSyncCheck, _autoProofreadCheck]);
        Controls.Add(togglePanel);

        // Buttons
        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 50, WrapContents = false, Padding = new Padding(0, 4, 0, 4) };

        var refreshBtn = new Button
        {
            Text = "Yangilash",
            Width = 120,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x5B, 0xB8, 0xF5),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0),
        };
        refreshBtn.FlatAppearance.BorderSize = 0;
        refreshBtn.Click += async (_, _) => await RefreshAsync();
        btnPanel.Controls.Add(refreshBtn);

        var saveBtn = new Button
        {
            Text = "Saqlash",
            Width = 120,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        saveBtn.FlatAppearance.BorderSize = 0;
        saveBtn.Click += async (_, _) => await SaveAsync();
        btnPanel.Controls.Add(saveBtn);

        var openBtn = new Button
        {
            Text = "Papkani ochish",
            Width = 120,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x44, 0x44, 0x66),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(8, 0, 0, 0),
        };
        openBtn.FlatAppearance.BorderSize = 0;
        openBtn.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start("explorer.exe", _api.DataDir); }
            catch { /* ignore */ }
        };
        btnPanel.Controls.Add(openBtn);

        Controls.Add(btnPanel);

        _statusLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E),
        };
        Controls.Add(_statusLabel);

        Load += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        _integrationsListView.Items.Clear();
        try
        {
            var health = _state.BackendHealth ?? await _api.GetHealthAsync();
            if (health is null) { _statusLabel.Text = "Engine unavailable."; _statusLabel.ForeColor = Color.Orange; return; }

            var i = health.Integrations;
            _integrationsListView.Items.Add(new ListViewItem(["AI", i.Ai.Name, i.Ai.Live ? "Faol" : "Lokal"]));
            _integrationsListView.Items.Add(new ListViewItem(["OCR", i.Ocr.Name, i.Ocr.Live ? "Faol" : "Lokal"]));
            _integrationsListView.Items.Add(new ListViewItem(["Brayl", i.Braille.Engine, i.Braille.Live ? "Faol" : "Lokal"]));

            var settings = await _api.GetSettingsAsync();
            if (settings is not null)
            {
                _offlineCheck.Checked = settings.OfflineMode;
                _cloudSyncCheck.Checked = settings.CloudSync;
            }

            var secrets = _api.GetSecrets();
            _claudeKeyBox.Text = secrets.ClaudeApiKey ?? "";
            _liblouisDirBox.Text = secrets.LiblouisDir ?? "";
            _autoProofreadCheck.Checked = secrets.AutoProofread;

            _statusLabel.Text = $"DotMind {health.Version} ({health.Env})";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        catch (Exception ex) { _statusLabel.Text = $"Yangilab bo'lmadi: {ex.Message}"; _statusLabel.ForeColor = Color.Orange; }
    }

    private async Task SaveAsync()
    {
        try
        {
            await _api.UpdateSettingsAsync(new DotMind.Core.UserSettingsUpdate(
                OfflineMode: _offlineCheck.Checked,
                CloudSync: _cloudSyncCheck.Checked));

            var current = _api.GetSecrets();
            _api.UpdateSecrets(new AppSecrets
            {
                ClaudeApiKey = string.IsNullOrWhiteSpace(_claudeKeyBox.Text) ? null : _claudeKeyBox.Text.Trim(),
                LiblouisDir = string.IsNullOrWhiteSpace(_liblouisDirBox.Text) ? null : _liblouisDirBox.Text.Trim(),
                ClaudeModelFast = current.ClaudeModelFast,
                ClaudeModelSmart = current.ClaudeModelSmart,
                AutoProofread = _autoProofreadCheck.Checked,
            });

            _statusLabel.Text = "Sozlamalar saqlandi.";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Saqlab bo'lmadi: {ex.Message}";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }
}
