// Settings page laid out as three tabs + a status strip at the top:
//
//   [Status pills]  — kompakt holat: AI provayder, OCR motor, Brayl motor.
//   General  — UI language, local data folder.
//   AI       — per-provider API key + models (Anthropic, Gemini, …), task
//              routes (Layout / Proofread / Image → which provider), trace
//              log folder shortcut. Adding a new provider here is a single
//              entry in SecretStore.KnownProviderIds.
//   Braille  — Liblouis folder, default language (grade kodga ko'milgan).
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

    // AI tab — one card per known provider, plus task routes + trace folder
    private readonly Dictionary<string, ProviderControls> _providerControls = new();
    private readonly ComboBox _layoutRouteCombo;
    private readonly ComboBox _proofreadRouteCombo;
    private readonly ComboBox _imageRouteCombo;
    private readonly ComboBox _tableRouteCombo;
    private readonly ComboBox _codeRouteCombo;
    private readonly CheckBox _autoProofreadCheck;

    // Braille tab
    private readonly TextBox _liblouisDirBox;
    private readonly ComboBox _defaultLangCombo;
    private readonly NumericUpDown _defaultGradeNum;

    // Status pills row (replaces the old Engines tab) — refreshed on Load.
    private readonly Label _aiStatusPill;
    private readonly Label _ocrStatusPill;
    private readonly Label _brailleStatusPill;

    /// <summary>
    /// Language combobox options — populated from Strings.Available so a user
    /// can drop a new .ini into <c>languages/</c> and see it appear without a
    /// code change.
    /// </summary>
    private (string Code, string Display)[] _interfaceLanguages = Array.Empty<(string, string)>();

    /// <summary>
    /// Brayl Til + Daraja kombinatsiyasi — har element <c>LiblouisService.AvailableTables</c>
    /// dan keladi. Foydalanuvchi shu ro'yxatdan bittasini tanlasa, yashirin
    /// holatda til kodi va daraja birga saqlanadi.
    /// </summary>
    private (string Code, int Grade, string Display)[] _brailleTables =
        Array.Empty<(string, int, string)>();

    /// <summary>One AI provider's UI controls — created on demand for each id.</summary>
    private sealed class ProviderControls
    {
        public required string ProviderId { get; init; }
        public required TextBox ApiKeyBox { get; init; }
        public required TextBox FastModelBox { get; init; }
        public required TextBox SmartModelBox { get; init; }
        public required TextBox DailyReqLimitBox { get; init; }
        public required TextBox DailyTokenLimitBox { get; init; }
        public required Label UsageLabel { get; init; }
    }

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

        // Build the four tab pages. Field controls are constructed outside
        // their tab page so they're always assigned even if the user never
        // opens a tab.
        _interfaceLanguages = Localization.Strings.Available.ToArray();
        _languageCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        foreach (var (_, display) in _interfaceLanguages) _languageCombo.Items.Add(display);

        _dataDirBox = new TextBox { ReadOnly = true, BackColor = Color.FromArgb(0xF0, 0xEE, 0xF8) };

        _autoProofreadCheck = new CheckBox { Text = Strings.T("settings.autoProofread"), AutoSize = true };
        _layoutRouteCombo    = NewProviderCombo();
        _proofreadRouteCombo = NewProviderCombo();
        _imageRouteCombo     = NewProviderCombo();
        _tableRouteCombo     = NewProviderCombo();
        _codeRouteCombo      = NewProviderCombo();

        _liblouisDirBox = new TextBox { PlaceholderText = Strings.T("settings.liblouisDir.placeholder") };
        _brailleTables = DotMind.Desktop.Engine.Liblouis.LiblouisService.AvailableTables.ToArray();
        _defaultLangCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        foreach (var (_, _, display) in _brailleTables) _defaultLangCombo.Items.Add(display);
        // _defaultGradeNum saqlanadi (boshqa joylarda kerak bo'lsa qaytib chiqariladi),
        // lekin UI'da ko'rsatilmaydi — daraja kombinatsiya elementiga ko'milgan.
        _defaultGradeNum = new NumericUpDown { Minimum = 1, Maximum = 2, Value = 1, Width = 80, Visible = false };

        // Status pills — kompakt holat lentasi. Engines tabini bir-uch satrli
        // tablitsa o'rniga, har sahifa ochilganda ko'zga ko'rinadigan 3 ta pill
        // bilan almashtirildi.
        _aiStatusPill      = NewStatusPill();
        _ocrStatusPill     = NewStatusPill();
        _brailleStatusPill = NewStatusPill();
        Controls.Add(BuildStatusStrip());

        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildAiTab());
        tabs.TabPages.Add(BuildBrailleTab());

        Controls.Add(tabs);

        // -- Footer ---------------------------------------------------------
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

    private static ComboBox NewProviderCombo()
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        foreach (var id in SecretStore.KnownProviderIds) c.Items.Add(id);
        return c;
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

        page.Controls.Add(stack);
        return page;
    }

    private TabPage BuildAiTab()
    {
        // The page hosts a vertically scrollable column: a card per known
        // provider on top, the task-route dropdowns below, then the trace log
        // shortcut. AutoScroll = true so adding a fourth provider doesn't
        // break the layout.
        var page = new TabPage(Strings.T("settings.tab.ai"))
        {
            Padding = new Padding(16),
            BackColor = Color.White,
            AutoScroll = true,
        };

        var column = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };

        // --- Providers section --------------------------------------------
        column.Controls.Add(SectionLabel(Strings.T("settings.ai.providers")));
        foreach (var id in SecretStore.KnownProviderIds)
        {
            column.Controls.Add(BuildProviderCard(id));
        }

        // --- Task routes section ------------------------------------------
        column.Controls.Add(SectionLabel(Strings.T("settings.ai.taskRoutes")));
        column.Controls.Add(BuildTaskRoutesCard());

        // --- Trace log --------------------------------------------------
        var traceBtn = new Button
        {
            Text = Strings.T("settings.ai.openTraceFolder"),
            Width = 260,
            Height = 32,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x44, 0x44, 0x66),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 12, 0, 0),
        };
        traceBtn.FlatAppearance.BorderSize = 0;
        traceBtn.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start("explorer.exe", _api.TraceLog.TraceDir); }
            catch { /* ignore */ }
        };
        column.Controls.Add(traceBtn);

        column.Controls.Add(new Label
        {
            Text = Strings.T("settings.ai.openTraceFolder.note"),
            Font = new Font("Segoe UI", 8f),
            ForeColor = Color.FromArgb(0x77, 0x77, 0x99),
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 8),
        });

        // Auto proofread checkbox sits at the bottom — it's an AI-related
        // preference, just not provider-specific.
        column.Controls.Add(_autoProofreadCheck);

        page.Controls.Add(column);
        return page;
    }

    private GroupBox BuildProviderCard(string providerId)
    {
        var card = new GroupBox
        {
            Text = Strings.T("settings.provider." + providerId),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x33, 0x33, 0x55),
            Width = 720,
            Padding = new Padding(12, 16, 12, 12),
            Margin = new Padding(0, 4, 0, 8),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };

        var apiKeyBox    = new TextBox { UseSystemPasswordChar = true, Width = 460, PlaceholderText = "API key" };
        var (defaultFast, defaultSmart) = SecretStore.DefaultModelsFor(providerId);
        var fastModelBox  = new TextBox { Width = 460, PlaceholderText = defaultFast };
        var smartModelBox = new TextBox { Width = 460, PlaceholderText = defaultSmart };
        var dailyReqLimitBox = new TextBox { Width = 220, PlaceholderText = "—" };
        var dailyTokenLimitBox = new TextBox { Width = 220, PlaceholderText = "—" };
        var usageLabel = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 9f, FontStyle.Italic),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x66),
            AutoSize = true,
        };

        _providerControls[providerId] = new ProviderControls
        {
            ProviderId = providerId,
            ApiKeyBox = apiKeyBox,
            FastModelBox = fastModelBox,
            SmartModelBox = smartModelBox,
            DailyReqLimitBox = dailyReqLimitBox,
            DailyTokenLimitBox = dailyTokenLimitBox,
            UsageLabel = usageLabel,
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            AutoSize = true,
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddRow(stack, Strings.T("settings.provider.apiKey"), apiKeyBox);
        AddRow(stack, Strings.T("settings.provider.modelFast"), fastModelBox);
        AddRow(stack, Strings.T("settings.provider.modelSmart"), smartModelBox);
        AddRow(stack, Strings.T("settings.provider.dailyReqLimit"), dailyReqLimitBox);
        AddRow(stack, Strings.T("settings.provider.dailyTokenLimit"), dailyTokenLimitBox);
        AddRow(stack, "", usageLabel);

        var note = new Label
        {
            Text = Strings.T("settings.provider." + providerId + ".note"),
            Font = new Font("Segoe UI", 8f),
            ForeColor = Color.FromArgb(0x77, 0x77, 0x99),
            AutoSize = true,
            MaximumSize = new Size(680, 0),
            Margin = new Padding(0, 6, 0, 0),
        };
        stack.Controls.Add(note, 1, stack.RowCount);
        stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        card.Controls.Add(stack);
        card.Height = stack.PreferredSize.Height + 40;
        return card;
    }

    private GroupBox BuildTaskRoutesCard()
    {
        var card = new GroupBox
        {
            Text = Strings.T("settings.ai.taskRoutes.title"),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x33, 0x33, 0x55),
            Width = 720,
            Padding = new Padding(12, 16, 12, 12),
            Margin = new Padding(0, 4, 0, 8),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            AutoSize = true,
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddRow(stack, Strings.T("settings.taskRoute.layout"),    _layoutRouteCombo);
        AddRow(stack, Strings.T("settings.taskRoute.proofread"), _proofreadRouteCombo);
        AddRow(stack, Strings.T("settings.taskRoute.image"),     _imageRouteCombo);
        AddRow(stack, Strings.T("settings.taskRoute.table"),     _tableRouteCombo);
        AddRow(stack, Strings.T("settings.taskRoute.code"),      _codeRouteCombo);

        card.Controls.Add(stack);
        return card;
    }

    private static Label SectionLabel(string text) => new()
    {
        Text = text,
        Font = new Font("Segoe UI", 11f, FontStyle.Bold),
        ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
        AutoSize = true,
        Margin = new Padding(0, 12, 0, 6),
    };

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

        page.Controls.Add(stack);
        return page;
    }

    /// <summary>
    /// Builds the 3-pill horizontal strip that replaces the old "Vositalar" tab.
    /// Pills carry only short strings — the actual configuration UI lives in
    /// the AI and Brayl tabs below them.
    /// </summary>
    private Panel BuildStatusStrip()
    {
        var strip = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.FromArgb(0xF0, 0xEE, 0xF8),
            Padding = new Padding(0, 4, 0, 4),
        };
        strip.Controls.Add(_aiStatusPill);
        strip.Controls.Add(_ocrStatusPill);
        strip.Controls.Add(_brailleStatusPill);
        return strip;
    }

    private static Label NewStatusPill() => new()
    {
        AutoSize = true,
        Padding = new Padding(10, 6, 10, 6),
        Margin = new Padding(4, 2, 4, 2),
        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
        BackColor = Color.White,
        ForeColor = Color.FromArgb(0x33, 0x33, 0x55),
        BorderStyle = BorderStyle.FixedSingle,
        Text = "—",
    };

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
            UpdatePill(_aiStatusPill,      "AI",   i.Ai.Name,       i.Ai.Live);
            UpdatePill(_ocrStatusPill,     "OCR",  i.Ocr.Name,      i.Ocr.Live);
            UpdatePill(_brailleStatusPill, "Brayl", i.Braille.Engine, i.Braille.Live);

            var settings = await _api.GetSettingsAsync();
            if (settings is not null)
            {
                var langIdx = Array.FindIndex(_brailleTables,
                    t => string.Equals(t.Code, settings.DefaultLanguage, StringComparison.OrdinalIgnoreCase)
                         && t.Grade == settings.DefaultGrade);
                if (langIdx < 0) langIdx = Array.FindIndex(_brailleTables,
                    t => string.Equals(t.Code, settings.DefaultLanguage, StringComparison.OrdinalIgnoreCase));
                _defaultLangCombo.SelectedIndex = langIdx >= 0 ? langIdx : 0;
                _defaultGradeNum.Value = Math.Clamp(settings.DefaultGrade, 1, 2);
            }

            var secrets = _api.GetSecrets();
            var usageToday = _api.UsageMonitor.ProviderUsageToday;
            foreach (var (providerId, controls) in _providerControls)
            {
                var p = secrets.GetOrAddProvider(providerId);
                controls.ApiKeyBox.Text   = p.ApiKey ?? "";
                controls.FastModelBox.Text  = p.ModelFast;
                controls.SmartModelBox.Text = p.ModelSmart;
                controls.DailyReqLimitBox.Text   = p.DailyRequestLimit?.ToString() ?? "";
                controls.DailyTokenLimitBox.Text = p.DailyTokenLimit?.ToString() ?? "";
                usageToday.TryGetValue(providerId, out var u);
                u ??= new ProviderUsage();
                controls.UsageLabel.Text = string.Format(
                    Strings.T("settings.provider.usageToday"),
                    u.Requests, u.InputTokens);
            }

            _layoutRouteCombo.SelectedItem    = secrets.TaskRoutes.Layout;
            _proofreadRouteCombo.SelectedItem = secrets.TaskRoutes.Proofread;
            _imageRouteCombo.SelectedItem     = secrets.TaskRoutes.Image;
            _tableRouteCombo.SelectedItem     = secrets.TaskRoutes.Table;
            _codeRouteCombo.SelectedItem      = secrets.TaskRoutes.Code;
            // Fallback to first known provider if the saved route is unknown.
            if (_layoutRouteCombo.SelectedIndex    < 0 && _layoutRouteCombo.Items.Count > 0)    _layoutRouteCombo.SelectedIndex = 0;
            if (_proofreadRouteCombo.SelectedIndex < 0 && _proofreadRouteCombo.Items.Count > 0) _proofreadRouteCombo.SelectedIndex = 0;
            if (_imageRouteCombo.SelectedIndex     < 0 && _imageRouteCombo.Items.Count > 0)     _imageRouteCombo.SelectedIndex = 0;
            if (_tableRouteCombo.SelectedIndex     < 0 && _tableRouteCombo.Items.Count > 0)     _tableRouteCombo.SelectedIndex = 0;
            if (_codeRouteCombo.SelectedIndex      < 0 && _codeRouteCombo.Items.Count > 0)      _codeRouteCombo.SelectedIndex = 0;

            _liblouisDirBox.Text = secrets.LiblouisDir ?? "";
            _autoProofreadCheck.Checked = secrets.AutoProofread;

            var langCodeIdx = Array.FindIndex(_interfaceLanguages, t => t.Code == secrets.InterfaceLanguage);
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
            // Combined dropdown ko'milgan til + daraja juftligini bitta tanlovga
            // aylantiradi — saqlash paytida ikkalasini ham ajratamiz.
            string? brailleLang = null;
            int? brailleGrade = null;
            if (_defaultLangCombo.SelectedIndex >= 0
                && _defaultLangCombo.SelectedIndex < _brailleTables.Length)
            {
                var sel = _brailleTables[_defaultLangCombo.SelectedIndex];
                brailleLang = sel.Code;
                brailleGrade = sel.Grade;
            }

            await _api.UpdateSettingsAsync(new UserSettingsUpdate(
                DefaultLanguage: brailleLang,
                DefaultGrade: brailleGrade));

            var previousLang = _api.GetSecrets().InterfaceLanguage;
            var chosenLang = _languageCombo.SelectedIndex >= 0
                ? _interfaceLanguages[_languageCombo.SelectedIndex].Code
                : previousLang;

            // Build the new AppSecrets from the per-provider controls + routes.
            var next = new AppSecrets
            {
                LiblouisDir = string.IsNullOrWhiteSpace(_liblouisDirBox.Text) ? null : _liblouisDirBox.Text.Trim(),
                AutoProofread = _autoProofreadCheck.Checked,
                InterfaceLanguage = chosenLang,
                TaskRoutes = new TaskRoutes
                {
                    Layout    = _layoutRouteCombo.SelectedItem as string    ?? "anthropic",
                    Proofread = _proofreadRouteCombo.SelectedItem as string ?? "anthropic",
                    Image     = _imageRouteCombo.SelectedItem as string     ?? "anthropic",
                    Table     = _tableRouteCombo.SelectedItem as string     ?? "anthropic",
                    Code      = _codeRouteCombo.SelectedItem as string      ?? "anthropic",
                },
            };
            foreach (var (providerId, controls) in _providerControls)
            {
                var (defaultFast, defaultSmart) = SecretStore.DefaultModelsFor(providerId);
                next.Providers[providerId] = new ProviderSecrets
                {
                    ApiKey = string.IsNullOrWhiteSpace(controls.ApiKeyBox.Text) ? null : controls.ApiKeyBox.Text.Trim(),
                    ModelFast  = string.IsNullOrWhiteSpace(controls.FastModelBox.Text)  ? defaultFast  : controls.FastModelBox.Text.Trim(),
                    ModelSmart = string.IsNullOrWhiteSpace(controls.SmartModelBox.Text) ? defaultSmart : controls.SmartModelBox.Text.Trim(),
                    DailyRequestLimit = ParseNullableInt(controls.DailyReqLimitBox.Text),
                    DailyTokenLimit   = ParseNullableInt(controls.DailyTokenLimitBox.Text),
                };
            }

            _api.UpdateSecrets(next);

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

    /// <summary>
    /// Pill rangini hayotbaxshlik holatiga qarab o'zgartiradi: live (yashil),
    /// fallback/local (sariq). Matn: "[label] engineName".
    /// </summary>
    private static void UpdatePill(Label pill, string label, string engineName, bool live)
    {
        pill.Text = $"  {label}: {engineName}  ";
        pill.BackColor = live
            ? Color.FromArgb(0xE3, 0xF7, 0xE9)   // soft green
            : Color.FromArgb(0xFD, 0xF1, 0xD7);  // soft amber
        pill.ForeColor = live
            ? Color.FromArgb(0x16, 0x82, 0x3A)
            : Color.FromArgb(0x9A, 0x65, 0x06);
    }

    private static int? ParseNullableInt(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return int.TryParse(text.Trim(), out var n) && n > 0 ? n : null;
    }
}
