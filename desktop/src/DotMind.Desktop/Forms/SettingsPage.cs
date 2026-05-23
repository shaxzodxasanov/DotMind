// Settings page laid out as four tabs:
//
//   General  — UI language, local data folder, offline/cloud-sync flags.
//   AI       — Claude API key, fast/smart model names, auto-proofread.
//   Braille  — Liblouis folder, default language + grade.
//   Engines  — Read-only health view of OCR / AI / braille engines.
//
// All labels go through Strings.T(...). The language combobox is the one
// place that writes back into AppSecrets.InterfaceLanguage and reminds the
// user to restart (WinForms controls capture their label text at construction
// time, so a live re-skin would mean rebuilding every page).

using DotMind.Core;
using DotMind.Desktop.Engine.Cloud;
using DotMind.Desktop.Localization;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class SettingsPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;

    // Header
    private readonly Label _statusLabel;

    // General tab
    private readonly ComboBox _languageCombo;
    private readonly TextBox _dataDirBox;
    private readonly CheckBox _offlineCheck;
    private readonly CheckBox _cloudSyncCheck;

    // AI tab
    private readonly TextBox _claudeKeyBox;
    private readonly TextBox _modelFastBox;
    private readonly TextBox _modelSmartBox;
    private readonly CheckBox _autoProofreadCheck;

    // Braille tab
    private readonly TextBox _liblouisDirBox;
    private readonly ComboBox _defaultLangCombo;
    private readonly NumericUpDown _defaultGradeNum;

    // Engines tab
    private readonly ListView _integrationsListView;

    private static readonly (string Code, string Display)[] InterfaceLanguages =
    [
        ("uz", "O'zbek"),
        ("en", "English"),
        ("ru", "Русский"),
    ];

    private static readonly string[] BrailleLanguages =
        ["uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math"];

    public SettingsPage(LocalEngine api, AppStateService state)
    {
        _api = api;
        _state = state;
        Padding = new Padding(24);
        BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE);

        // -- Header ---------------------------------------------------------
        var title = new Label
        {
            Text = Strings.T("settings.title"),
            Font = new Font("Segoe UI", 20f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 44,
        };
        Controls.Add(title);

        // -- Tabs -----------------------------------------------------------
        var tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 10f),
        };

        // Build the four tab pages. We instantiate each control field outside
        // its tab page so the field is always assigned, even when the user
        // never opens a particular tab.
        _languageCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        foreach (var (_, display) in InterfaceLanguages) _languageCombo.Items.Add(display);

        _dataDirBox = new TextBox { ReadOnly = true, BackColor = Color.FromArgb(0xF0, 0xEE, 0xF8) };
        _offlineCheck = new CheckBox { Text = Strings.T("settings.offlineMode"), AutoSize = true };
        _cloudSyncCheck = new CheckBox { Text = Strings.T("settings.cloudSync"), AutoSize = true };

        _claudeKeyBox = new TextBox { UseSystemPasswordChar = true, PlaceholderText = "sk-ant-…" };
        _modelFastBox = new TextBox { PlaceholderText = "claude-sonnet-4-6" };
        _modelSmartBox = new TextBox { PlaceholderText = "claude-opus-4-7" };
        _autoProofreadCheck = new CheckBox { Text = Strings.T("settings.autoProofread"), AutoSize = true };

        _liblouisDirBox = new TextBox { PlaceholderText = Strings.T("settings.liblouisDir.placeholder") };
        _defaultLangCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        foreach (var l in BrailleLanguages) _defaultLangCombo.Items.Add(l);
        _defaultGradeNum = new NumericUpDown { Minimum = 1, Maximum = 2, Value = 1, Width = 80 };

        _integrationsListView = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            Font = new Font("Segoe UI", 9.5f),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
            Dock = DockStyle.Fill,
        };
        _integrationsListView.Columns.Add(Strings.T("settings.engines.col.service"), 120);
        _integrationsListView.Columns.Add(Strings.T("settings.engines.col.engine"), 260);
        _integrationsListView.Columns.Add(Strings.T("settings.engines.col.status"), 100);

        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildAiTab());
        tabs.TabPages.Add(BuildBrailleTab());
        tabs.TabPages.Add(BuildEnginesTab());

        Controls.Add(tabs);

        // -- Footer ---------------------------------------------------------
        //
        // TableLayoutPanel keeps the status label on the left and a fixed-width
        // button column on the right. The earlier Dock=Fill + Dock=Right combo
        // let the label's Fill claim the whole footer and swallow the Save
        // button's hit-test region — clicks went to the label instead.
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(0, 8, 0, 8),
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _statusLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        footer.Controls.Add(_statusLabel, 0, 0);

        var cancelBtn = new Button
        {
            Text = Strings.T("common.cancel"),
            Width = 120,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x44, 0x44, 0x66),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Anchor = AnchorStyles.Right,
        };
        cancelBtn.FlatAppearance.BorderSize = 0;
        cancelBtn.Click += (_, _) => FindForm()?.Close();
        footer.Controls.Add(cancelBtn, 1, 0);

        var saveBtn = new Button
        {
            Text = Strings.T("settings.save"),
            Width = 140,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Anchor = AnchorStyles.Right,
        };
        saveBtn.FlatAppearance.BorderSize = 0;
        saveBtn.Click += async (_, _) => await SaveAsync(closeAfter: true);
        footer.Controls.Add(saveBtn, 2, 0);

        Controls.Add(footer);

        Load += async (_, _) => await RefreshAsync();
    }

    // -- Tab builders --------------------------------------------------------

    private TabPage BuildGeneralTab()
    {
        var page = new TabPage(Strings.T("settings.tab.general")) { Padding = new Padding(16), BackColor = Color.White };
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            AutoSize = true,
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddRow(stack, Strings.T("settings.lang.label"), _languageCombo);
        stack.Controls.Add(new Label
        {
            Text = Strings.T("settings.lang.note"),
            Font = new Font("Segoe UI", 8f),
            ForeColor = Color.FromArgb(0x77, 0x77, 0x99),
            AutoSize = true,
            Anchor = AnchorStyles.Left,
        }, 1, stack.RowCount - 1);
        AddSpacer(stack);

        AddRow(stack, Strings.T("settings.dataDir"), _dataDirBox);

        var openBtn = new Button
        {
            Text = Strings.T("settings.openFolder"),
            Width = 160,
            Height = 28,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x44, 0x44, 0x66),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
        };
        openBtn.FlatAppearance.BorderSize = 0;
        openBtn.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start("explorer.exe", _api.DataDir); }
            catch { /* ignore */ }
        };
        AddRow(stack, "", openBtn);

        AddRow(stack, "", _offlineCheck);
        AddRow(stack, "", _cloudSyncCheck);

        page.Controls.Add(stack);
        return page;
    }

    private TabPage BuildAiTab()
    {
        var page = new TabPage(Strings.T("settings.tab.ai")) { Padding = new Padding(16), BackColor = Color.White };
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            AutoSize = true,
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddRow(stack, Strings.T("settings.claudeKey"), _claudeKeyBox);
        stack.Controls.Add(new Label
        {
            Text = Strings.T("settings.claudeKey.note"),
            Font = new Font("Segoe UI", 8f),
            ForeColor = Color.FromArgb(0x77, 0x77, 0x99),
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            MaximumSize = new Size(700, 0),
        }, 1, stack.RowCount - 1);
        AddSpacer(stack);

        AddRow(stack, Strings.T("settings.modelFast"), _modelFastBox);
        AddRow(stack, Strings.T("settings.modelSmart"), _modelSmartBox);
        AddSpacer(stack);
        AddRow(stack, "", _autoProofreadCheck);

        page.Controls.Add(stack);
        return page;
    }

    private TabPage BuildBrailleTab()
    {
        var page = new TabPage(Strings.T("settings.tab.braille")) { Padding = new Padding(16), BackColor = Color.White };
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            AutoSize = true,
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var libRow = new Panel { Height = 32, Dock = DockStyle.Fill };
        var browseBtn = new Button
        {
            Text = Strings.T("settings.browse"),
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
            using var dlg = new FolderBrowserDialog { Description = Strings.T("settings.liblouisDir"), ShowNewFolderButton = false };
            if (dlg.ShowDialog(this) == DialogResult.OK) _liblouisDirBox.Text = dlg.SelectedPath;
        };
        _liblouisDirBox.Dock = DockStyle.Fill;
        libRow.Controls.Add(_liblouisDirBox);
        libRow.Controls.Add(browseBtn);

        AddRow(stack, Strings.T("settings.liblouisDir"), libRow);
        AddSpacer(stack);
        AddRow(stack, Strings.T("settings.defaultLang"), _defaultLangCombo);
        AddRow(stack, Strings.T("settings.defaultGrade"), _defaultGradeNum);

        page.Controls.Add(stack);
        return page;
    }

    private TabPage BuildEnginesTab()
    {
        var page = new TabPage(Strings.T("settings.tab.engines")) { Padding = new Padding(16), BackColor = Color.White };
        var refreshBtn = new Button
        {
            Text = Strings.T("settings.engines.refresh"),
            Width = 140,
            Height = 30,
            Dock = DockStyle.Top,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x5B, 0xB8, 0xF5),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        refreshBtn.FlatAppearance.BorderSize = 0;
        refreshBtn.Click += async (_, _) => await RefreshAsync();
        var spacer = new Panel { Height = 8, Dock = DockStyle.Top };
        page.Controls.Add(_integrationsListView);
        page.Controls.Add(spacer);
        page.Controls.Add(refreshBtn);
        return page;
    }

    // -- Layout helpers ------------------------------------------------------

    private static void AddRow(TableLayoutPanel stack, string label, Control control)
    {
        int row = stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        if (!string.IsNullOrEmpty(label))
        {
            stack.Controls.Add(new Label
            {
                Text = label,
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = Color.FromArgb(0x33, 0x33, 0x55),
                Anchor = AnchorStyles.Left,
                AutoSize = true,
                Padding = new Padding(0, 6, 0, 0),
            }, 0, row);
        }
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        stack.Controls.Add(control, 1, row);
    }

    private static void AddSpacer(TableLayoutPanel stack)
    {
        int row = stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        stack.Controls.Add(new Panel { Height = 1 }, 0, row);
    }

    // -- Refresh / save ------------------------------------------------------

    private async Task RefreshAsync()
    {
        _integrationsListView.Items.Clear();
        try
        {
            var health = _state.BackendHealth ?? await _api.GetHealthAsync();
            if (health is null)
            {
                SetStatus(Strings.T("settings.refreshfail").Replace("{0}", "—"), Color.Orange);
                return;
            }

            _dataDirBox.Text = _api.DataDir;

            var i = health.Integrations;
            _integrationsListView.Items.Add(new ListViewItem(new[]
                { "AI", i.Ai.Name, i.Ai.Live ? Strings.T("settings.status.live") : Strings.T("settings.status.local") }));
            _integrationsListView.Items.Add(new ListViewItem(new[]
                { "OCR", i.Ocr.Name, i.Ocr.Live ? Strings.T("settings.status.live") : Strings.T("settings.status.local") }));
            _integrationsListView.Items.Add(new ListViewItem(new[]
                { "Brayl", i.Braille.Engine, i.Braille.Live ? Strings.T("settings.status.live") : Strings.T("settings.status.local") }));

            var settings = await _api.GetSettingsAsync();
            if (settings is not null)
            {
                _offlineCheck.Checked = settings.OfflineMode;
                _cloudSyncCheck.Checked = settings.CloudSync;
                var langIdx = Array.FindIndex(BrailleLanguages, s => s == settings.DefaultLanguage);
                _defaultLangCombo.SelectedIndex = langIdx >= 0 ? langIdx : 0;
                _defaultGradeNum.Value = Math.Clamp(settings.DefaultGrade, 1, 2);
            }

            var secrets = _api.GetSecrets();
            _claudeKeyBox.Text = secrets.ClaudeApiKey ?? "";
            _modelFastBox.Text = secrets.ClaudeModelFast;
            _modelSmartBox.Text = secrets.ClaudeModelSmart;
            _liblouisDirBox.Text = secrets.LiblouisDir ?? "";
            _autoProofreadCheck.Checked = secrets.AutoProofread;

            var langCodeIdx = Array.FindIndex(InterfaceLanguages, t => t.Code == secrets.InterfaceLanguage);
            _languageCombo.SelectedIndex = langCodeIdx >= 0 ? langCodeIdx : 0;

            SetStatus($"DotMind {health.Version} ({health.Env})", Color.FromArgb(0x22, 0xC5, 0x5E));
        }
        catch (Exception ex)
        {
            SetStatus(string.Format(Strings.T("settings.refreshfail"), ex.Message), Color.Orange);
        }
    }

    private async Task SaveAsync(bool closeAfter)
    {
        try
        {
            await _api.UpdateSettingsAsync(new UserSettingsUpdate(
                OfflineMode: _offlineCheck.Checked,
                CloudSync: _cloudSyncCheck.Checked,
                DefaultLanguage: _defaultLangCombo.SelectedItem as string,
                DefaultGrade: (int)_defaultGradeNum.Value));

            var previousLang = _api.GetSecrets().InterfaceLanguage;
            var chosenLang = _languageCombo.SelectedIndex >= 0
                ? InterfaceLanguages[_languageCombo.SelectedIndex].Code
                : previousLang;

            _api.UpdateSecrets(new AppSecrets
            {
                ClaudeApiKey = string.IsNullOrWhiteSpace(_claudeKeyBox.Text) ? null : _claudeKeyBox.Text.Trim(),
                LiblouisDir = string.IsNullOrWhiteSpace(_liblouisDirBox.Text) ? null : _liblouisDirBox.Text.Trim(),
                ClaudeModelFast = string.IsNullOrWhiteSpace(_modelFastBox.Text) ? "claude-sonnet-4-6" : _modelFastBox.Text.Trim(),
                ClaudeModelSmart = string.IsNullOrWhiteSpace(_modelSmartBox.Text) ? "claude-opus-4-7" : _modelSmartBox.Text.Trim(),
                AutoProofread = _autoProofreadCheck.Checked,
                InterfaceLanguage = chosenLang,
            });

            SetStatus(Strings.T("settings.saved"), Color.FromArgb(0x22, 0xC5, 0x5E));

            var langChanged = !string.Equals(previousLang, chosenLang, StringComparison.OrdinalIgnoreCase);
            if (langChanged)
            {
                MessageBox.Show(this, Strings.T("settings.lang.note"),
                    Strings.T("settings.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            if (closeAfter)
            {
                FindForm()?.Close();
            }
            else
            {
                await RefreshAsync();
            }
        }
        catch (Exception ex)
        {
            SetStatus(string.Format(Strings.T("settings.savefail"), ex.Message), Color.FromArgb(0xEF, 0x44, 0x44));
        }
    }

    private void SetStatus(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
    }
}
