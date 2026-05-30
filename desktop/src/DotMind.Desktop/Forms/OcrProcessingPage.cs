// Workflow page: three primary actions and three "tezkor ajratish" follow-ups.
//
// Primary row:
//   1) Matn ajratib olish   — OCR / DOCX read, shows plain text
//   2) Word'ga aylantirish  — full AI layout + DocxBuilder
//   3) Brayl kitob to'plami — layout + proofread + image describe + tactile,
//                             packaged into chapter/section folders
//
// Quick-extract row:
//   4) Jadvallarni ajratish — .xlsx + _meaning.txt for every Table block
//   5) Rasmlarni ajratish   — original bytes + optional _description.txt
//   6) Kodlarni ajratish    — every Code block dumped as a runnable source file
//
// Each action runs end-to-end; user does not have to choose engines, options,
// or sub-flags. A ProgressPanel above the log shows the operation's step
// plan (with the current step highlighted), an overall progress bar, an
// estimated time remaining, and a Cancel button. The Package flow auto-routes
// DOCX inputs through the local DocxReader (no AI call) and PDFs through
// AI vision; the first step label reflects the chosen path.

using DotMind.Core;
using DotMind.Desktop.Engine.Cloud;
using DotMind.Desktop.Forms.Controls;
using DotMind.Desktop.Localization;
using DotMind.Desktop.Services;
using DotMind.Desktop.Services.Progress;

namespace DotMind.Desktop.Forms;

public sealed class OcrProcessingPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;
    private readonly Label _docLabel;
    private readonly ProgressPanel _progress;
    private readonly TextBox _logBox;
    private readonly Button[] _actionButtons;

    // AI selection bar — provider + fast/smart model fields. Edits here are
    // saved straight to AppSecrets so the choice persists across sessions and
    // also drives the Settings → AI task routes (all three tasks point at the
    // chosen provider).
    private readonly ComboBox _aiProviderCombo;
    private readonly TextBox _aiFastModelBox;
    private readonly TextBox _aiSmartModelBox;
    private bool _aiBarSuppressEvents;

    /// <summary>
    /// Har tugma uchun taxminiy token soni ko'rsatiladigan label'lar.
    /// Kalit — tugmaning nomi ("extract", "convert", "package", "tables",
    /// "images", "codes", "brailleDocx"). Hujjat tanlanganda
    /// <see cref="RefreshEstimatesAsync"/> ularni yangilaydi.
    /// </summary>
    private readonly Dictionary<string, Label> _estimateLabels = new();

    /// <summary>
    /// Page-navigation hook. Set by the host (ShellForm) so the Ctrl+1/2/3
    /// shortcuts work even when this page lives in a standalone FeatureWindow,
    /// where the shell's own KeyPreview never sees the keys.
    /// </summary>
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Action<Type>? NavigateRequested { get; set; }

    public OcrProcessingPage(LocalEngine api, AppStateService state)
    {
        _api = api;
        _state = state;
        Padding = new Padding(28);
        BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE);

        // Title
        var title = new Label
        {
            Text = Strings.T("processing.title"),
            Font = new Font("Segoe UI", 20f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 44,
        };
        Controls.Add(title);

        _docLabel = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 10f),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x66),
            Dock = DockStyle.Top,
            Height = 28,
        };
        Controls.Add(_docLabel);

        // AI selection bar — auto-saves to AppSecrets when the user changes
        // provider or model. The chosen provider routes ALL three tasks
        // (Layout/Proofread/Image) so that any button below uses it.
        _aiProviderCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 220,
            Font = new Font("Segoe UI", 9.5f),
        };
        foreach (var id in SecretStore.KnownProviderIds) _aiProviderCombo.Items.Add(id);
        _aiFastModelBox  = new TextBox { Width = 220, Font = new Font("Segoe UI", 9.5f) };
        _aiSmartModelBox = new TextBox { Width = 220, Font = new Font("Segoe UI", 9.5f) };
        Controls.Add(BuildAiBar());
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 130,
            Padding = new Padding(0, 8, 0, 8),
            WrapContents = false,
        };

        var extractBtn = MakeActionButton(
            Strings.T("processing.action.extract"),
            Strings.T("processing.action.extract.sub"),
            Color.FromArgb(0x5B, 0xB8, 0xF5),
            estimateKey: "extract");
        extractBtn.Click += async (_, _) => await ExtractOnlyAsync();

        var convertBtn = MakeActionButton(
            Strings.T("processing.action.convert"),
            Strings.T("processing.action.convert.sub"),
            Color.FromArgb(0x22, 0xC5, 0x5E),
            estimateKey: "convert");
        convertBtn.Click += async (_, _) => await ConvertToDocxAsync();

        var packageBtn = MakeActionButton(
            Strings.T("processing.action.package"),
            Strings.T("processing.action.package.sub"),
            Color.FromArgb(0x8B, 0x5C, 0xF6),
            estimateKey: "package");
        packageBtn.Click += async (_, _) => await PackageBookAsync();

        actions.Controls.AddRange([extractBtn, convertBtn, packageBtn]);
        Controls.Add(actions);

        // Quick-extract row — smaller "Tezkor ajratish" buttons that pull
        // tables / images / code blocks into their own folders without
        // running the whole package pipeline.
        var quickHeader = new Label
        {
            Text = Strings.T("processing.quick.title"),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x33, 0x33, 0x55),
            Dock = DockStyle.Top,
            Height = 24,
            Padding = new Padding(0, 4, 0, 2),
        };
        Controls.Add(quickHeader);

        var quickActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 116,
            Padding = new Padding(0, 0, 0, 8),
            WrapContents = true,
        };

        var tablesBtn = MakeQuickButton(
            Strings.T("processing.quick.tables"),
            Color.FromArgb(0x0E, 0xA5, 0xE9),
            estimateKey: "tables");
        tablesBtn.Click += async (_, _) => await ExtractTablesAsync();

        var imagesBtn = MakeQuickButton(
            Strings.T("processing.quick.images"),
            Color.FromArgb(0xF5, 0x9E, 0x0B),
            estimateKey: "images");
        imagesBtn.Click += async (_, _) => await ExtractImagesAsync();

        var codesBtn = MakeQuickButton(
            Strings.T("processing.quick.codes"),
            Color.FromArgb(0xEC, 0x48, 0x99),
            estimateKey: "codes");
        codesBtn.Click += async (_, _) => await ExtractCodesAsync();

        // Brayl unicode .docx — offline, AI'siz. Faqat DOCX hujjatlar uchun
        // aktiv bo'ladi (UpdateButtonsForDocument shu mantiqni kuzatadi).
        var brailleDocxBtn = MakeQuickButton(
            Strings.T("processing.quick.brailleUnicodeDocx"),
            Color.FromArgb(0x6D, 0x28, 0xD9),
            estimateKey: "brailleDocx");
        brailleDocxBtn.Click += async (_, _) => await ConvertDocxToBrailleAsync();

        // Emboss — opens the emboss dialog (raw BRF passthrough / save .brf).
        // Needs no active document (the dialog has its own file picker), so it
        // is not part of _actionButtons and never triggers the auto-open flow.
        var embossBtn = MakeQuickButton(
            Strings.T("processing.quick.emboss"),
            Color.FromArgb(0x0E, 0x76, 0x4E));
        embossBtn.Click += (_, _) => OpenEmbossDialog();

        quickActions.Controls.AddRange([tablesBtn, imagesBtn, codesBtn, brailleDocxBtn, embossBtn]);
        Controls.Add(quickActions);

        _actionButtons = [extractBtn, convertBtn, packageBtn, tablesBtn, imagesBtn, codesBtn, brailleDocxBtn];

        // Progress panel — replaces the old single status label
        _progress = new ProgressPanel
        {
            Dock = DockStyle.Top,
            Margin = new Padding(0, 6, 0, 6),
        };
        Controls.Add(_progress);

        // Log
        _logBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9.5f),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        Controls.Add(_logBox);

        VisibleChanged += (_, _) =>
        {
            if (Visible)
            {
                UpdateDocLabel();
                RefreshAiBar();
                // Wire the warning prompt every time the page becomes visible.
                // The factory's WarningPrompt is shared with the rest of the
                // app — we install ours when the page is on top and remove it
                // when navigating away so MessageBox doesn't pop up on the
                // wrong owner.
                _api.AiFactory.WarningPrompt = AskWarningAsync;
            }
            else
            {
                _api.AiFactory.WarningPrompt = null;
            }
        };
        _state.StateChanged += UpdateDocLabel;

        _aiProviderCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_aiBarSuppressEvents) return;
            ApplyAiSelection(providerChanged: true);
        };
        _aiFastModelBox.Leave  += (_, _) => { if (!_aiBarSuppressEvents) ApplyAiSelection(providerChanged: false); };
        _aiSmartModelBox.Leave += (_, _) => { if (!_aiBarSuppressEvents) ApplyAiSelection(providerChanged: false); };

        // Clicking the empty page area or the document label with no document
        // open pops the file picker — "interact with anything → pick a file".
        Click += async (_, _) => { if (_state.ActiveDocument is null) await EnsureDocumentAsync(); };
        _docLabel.Click += async (_, _) => { if (_state.ActiveDocument is null) await EnsureDocumentAsync(); };
    }

    private Panel BuildAiBar()
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(0, 8, 0, 4) };
        var label = new Label
        {
            Text = Strings.T("processing.ai.title"),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x33, 0x33, 0x55),
            AutoSize = true,
            Location = new Point(0, 10),
        };
        panel.Controls.Add(label);

        _aiProviderCombo.Location = new Point(80, 6);
        panel.Controls.Add(_aiProviderCombo);

        var fastLabel = new Label
        {
            Text = Strings.T("processing.ai.fast"),
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x66),
            AutoSize = true,
            Location = new Point(320, 10),
        };
        panel.Controls.Add(fastLabel);
        _aiFastModelBox.Location = new Point(360, 6);
        panel.Controls.Add(_aiFastModelBox);

        var smartLabel = new Label
        {
            Text = Strings.T("processing.ai.smart"),
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x66),
            AutoSize = true,
            Location = new Point(600, 10),
        };
        panel.Controls.Add(smartLabel);
        _aiSmartModelBox.Location = new Point(650, 6);
        panel.Controls.Add(_aiSmartModelBox);
        return panel;
    }

    private void RefreshAiBar()
    {
        _aiBarSuppressEvents = true;
        try
        {
            var secrets = _api.GetSecrets();
            // The "active" provider on this page mirrors whichever provider the
            // Layout task is routed to (we keep the three task routes in sync
            // when the user changes provider here).
            var active = secrets.TaskRoutes.Layout;
            var providerIdx = SecretStore.KnownProviderIds.ToList().IndexOf(active);
            _aiProviderCombo.SelectedIndex = providerIdx >= 0 ? providerIdx : 0;
            var p = secrets.GetOrAddProvider((string)_aiProviderCombo.SelectedItem!);
            _aiFastModelBox.Text = p.ModelFast;
            _aiSmartModelBox.Text = p.ModelSmart;
        }
        finally
        {
            _aiBarSuppressEvents = false;
        }
    }

    private void ApplyAiSelection(bool providerChanged)
    {
        if (_aiProviderCombo.SelectedItem is not string providerId) return;
        var secrets = _api.GetSecrets();

        if (providerChanged)
        {
            // Switching provider pulls the persisted models for that provider
            // back into the bar — overwrites whatever was on the page so the
            // user sees what's actually saved.
            var p = secrets.GetOrAddProvider(providerId);
            _aiBarSuppressEvents = true;
            try
            {
                _aiFastModelBox.Text  = p.ModelFast;
                _aiSmartModelBox.Text = p.ModelSmart;
            }
            finally { _aiBarSuppressEvents = false; }
        }

        var (defaultFast, defaultSmart) = SecretStore.DefaultModelsFor(providerId);
        var providerSecrets = secrets.GetOrAddProvider(providerId);
        providerSecrets.ModelFast  = string.IsNullOrWhiteSpace(_aiFastModelBox.Text)  ? defaultFast  : _aiFastModelBox.Text.Trim();
        providerSecrets.ModelSmart = string.IsNullOrWhiteSpace(_aiSmartModelBox.Text) ? defaultSmart : _aiSmartModelBox.Text.Trim();

        // Mirror provider choice into the three task routes so any button on
        // this page routes through the same backend.
        secrets.TaskRoutes.Layout    = providerId;
        secrets.TaskRoutes.Proofread = providerId;
        secrets.TaskRoutes.Image     = providerId;
        secrets.TaskRoutes.Table     = providerId;
        secrets.TaskRoutes.Code      = providerId;
        _api.UpdateSecrets(secrets);
    }

    private Task<bool> AskWarningAsync(UsageWarning warning)
    {
        // We're called from the engine's async path on a thread-pool thread;
        // hop to the UI thread before showing the MessageBox.
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            BeginInvoke(new Action(() =>
            {
                var result = MessageBox.Show(
                    FindForm() ?? (IWin32Window)this,
                    warning.Message,
                    Strings.T("ai.warning.title"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                tcs.TrySetResult(result == DialogResult.Yes);
            }));
        }
        catch
        {
            tcs.TrySetResult(true); // can't show a dialog — fall through
        }
        return tcs.Task;
    }

    private Button MakeQuickButton(string text, Color color, string? estimateKey = null)
    {
        var btn = new Button
        {
            Width = 230,
            Height = 44,
            Margin = new Padding(0, 0, 12, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = color,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 60, 0),
            Cursor = Cursors.Hand,
            Text = text,
            AccessibleName = text,
        };
        btn.FlatAppearance.BorderSize = 0;
        if (estimateKey is not null)
        {
            // Tugmaning o'ng burchagidagi kichik chip — taxminiy token sonini
            // ko'rsatadi: "~12k", "lokal" yoki bo'sh.
            var est = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
                ForeColor = Color.FromArgb(0xF0, 0xF0, 0xFF),
                BackColor = Color.Transparent,
                AutoSize = false,
                Width = 56,
                Height = 20,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(btn.Width - 60, (btn.Height - 20) / 2),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
            };
            btn.Controls.Add(est);
            _estimateLabels[estimateKey] = est;
        }
        return btn;
    }

    private Button MakeActionButton(string text, string subtitle, Color color, string? estimateKey = null)
    {
        var btn = new Button
        {
            Width = 260,
            Height = 110,
            Margin = new Padding(0, 0, 12, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = color,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            TextAlign = ContentAlignment.TopLeft,
            Padding = new Padding(14, 14, 10, 10),
            Cursor = Cursors.Hand,
            Text = text,
            AccessibleName = $"{text} — {subtitle}",
        };
        btn.FlatAppearance.BorderSize = 0;

        var sub = new Label
        {
            Text = subtitle,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0xEE, 0xEE, 0xFF),
            BackColor = Color.Transparent,
            Location = new Point(14, 50),
            Size = new Size(232, 38),
        };
        btn.Controls.Add(sub);

        if (estimateKey is not null)
        {
            var est = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
                ForeColor = Color.FromArgb(0xF0, 0xF0, 0xFF),
                BackColor = Color.Transparent,
                AutoSize = false,
                Width = 240,
                Height = 16,
                TextAlign = ContentAlignment.BottomLeft,
                Location = new Point(14, 88),
            };
            btn.Controls.Add(est);
            _estimateLabels[estimateKey] = est;
        }
        return btn;
    }

    private void UpdateDocLabel()
    {
        if (_state.ActiveDocument is { } doc)
        {
            _docLabel.Text = $"{Strings.T("processing.active_prefix")}{doc.Filename}   ({doc.MimeType})";
            _docLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        else
        {
            _docLabel.Text = Strings.T("processing.no_file");
            _docLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
        // Hujjat o'zgargach taxminiy tokenlarni qayta hisoblaymiz —
        // fire-and-forget, foydalanuvchi kutmasligi kerak.
        _ = RefreshEstimatesAsync();
    }

    /// <summary>
    /// LocalEngine'dan har tugma uchun taxminiy token sonini olib, tugma
    /// burchagidagi kichik label'ga yozadi. Hujjat yo'q bo'lsa hammasini
    /// tozalaydi. Xato bo'lsa jim — label bo'sh qoladi.
    /// </summary>
    private async Task RefreshEstimatesAsync()
    {
        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            foreach (var lbl in _estimateLabels.Values) lbl.Text = "";
            return;
        }
        try
        {
            var est = await _api.EstimateAsync(doc.Id);
            if (est is null) return;
            SetEst("extract",     est.ExtractTokens);
            SetEst("convert",     est.ConvertTokens);
            SetEst("package",     est.PackageTokens);
            SetEst("tables",      est.QuickTableTokens);
            SetEst("images",      est.QuickImageTokens);
            SetEst("codes",       est.QuickCodeTokens);
            SetEst("brailleDocx", est.BrailleDocxTokens);
        }
        catch { /* taxminiy hisob — xato bo'lsa shunchaki tozalanadi */ }
    }

    private void SetEst(string key, int tokens)
    {
        if (!_estimateLabels.TryGetValue(key, out var lbl)) return;
        lbl.Text = FormatTokenChip(tokens);
    }

    /// <summary>
    /// "~12k tok", "~340 tok" yoki "lokal" — UI'da o'qishga oson format.
    /// </summary>
    private static string FormatTokenChip(int tokens)
    {
        if (tokens <= 0) return Strings.T("processing.estimate.local");
        if (tokens >= 1000)
            return string.Format(Strings.T("processing.estimate.kilo"), tokens / 1000);
        return string.Format(Strings.T("processing.estimate.few"), tokens);
    }

    private void Log(string msg) =>
        _logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");

    private void SetBusy(bool busy)
    {
        foreach (var b in _actionButtons) b.Enabled = !busy;
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
    }

    /// <summary>
    /// Returns the active document, or — when none is open — pops the Open File
    /// dialog so a click on any action immediately lets the user pick a file.
    /// Returns null only if the user cancels or the upload fails.
    /// </summary>
    private async Task<DotMind.Core.DocumentRead?> EnsureDocumentAsync()
    {
        var doc = _state.ActiveDocument;
        if (doc is not null) return doc;

        var path = FileDialogs.PickOpen(FindForm(), Strings.T("dialog.openfile.title"), FileDialogs.DocumentFilter);
        if (path is null) return null;

        try
        {
            var resp = await _api.UploadDocumentAsync(path);
            if (resp is null) { Log("ERROR: " + Strings.T("processing.no_file")); return null; }

            var uploaded = new DotMind.Core.DocumentRead(
                resp.Id, resp.Filename, resp.MimeType, resp.SizeBytes, null, null, DateTime.UtcNow);
            _state.SetActiveDocument(uploaded);
            return uploaded;
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            return null;
        }
    }

    /// <summary>Open the emboss dialog (raw BRF passthrough / save .brf).</summary>
    private void OpenEmbossDialog()
    {
        using var dlg = new EmbossDialog(_api, documentTitle: _state.ActiveDocument?.Filename);
        dlg.ShowDialog(FindForm());
    }

    /// <summary>
    /// Keyboard shortcuts for the processing window. ProcessCmdKey fires no
    /// matter which child control has focus and no matter whether the page is
    /// hosted in the shell or a standalone FeatureWindow — which is exactly why
    /// the old shell-only KeyPreview hotkeys never worked here.
    /// </summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.O: _ = EnsureDocumentAsync();        return true;
            case Keys.Control | Keys.P: OpenEmbossDialog();               return true;
            case Keys.Control | Keys.E: _ = ExtractOnlyAsync();           return true;
            case Keys.Control | Keys.D: _ = ConvertToDocxAsync();         return true;
            case Keys.Control | Keys.B: _ = PackageBookAsync();           return true;
            case Keys.Control | Keys.U: _ = ConvertDocxToBrailleAsync();  return true;
            case Keys.Control | Keys.T: _ = ExtractTablesAsync();         return true;
            case Keys.Control | Keys.I: _ = ExtractImagesAsync();         return true;
            case Keys.Control | Keys.K: _ = ExtractCodesAsync();          return true;
            case Keys.Control | Keys.D1: NavigateRequested?.Invoke(typeof(DashboardPage));     return true;
            case Keys.Control | Keys.D2: NavigateRequested?.Invoke(typeof(OcrProcessingPage)); return true;
            case Keys.Control | Keys.D3: NavigateRequested?.Invoke(typeof(ExportPage));        return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private (CancellationTokenSource cts, IProgress<ProgressReport> reporter) StartProgress(ProgressPlan plan)
    {
        var cts = new CancellationTokenSource();
        _progress.Start(plan, cts);
        EventHandler? handler = null;
        handler = (_, _) =>
        {
            _progress.Cancelled -= handler!;
            try { cts.Cancel(); } catch { /* already disposed */ }
        };
        _progress.Cancelled += handler;
        var reporter = new Progress<ProgressReport>(_progress.Report);
        return (cts, reporter);
    }

    // -- 1) Extract text only ------------------------------------------------

    private async Task ExtractOnlyAsync()
    {
        var doc = await EnsureDocumentAsync();
        if (doc is null) return;

        _logBox.Clear();
        Log($"{Strings.T("processing.log.file")}: {doc.Filename}");
        SetBusy(true);

        var plan = Plans.For(ProgressAction.Extract, doc.MimeType);
        var (cts, reporter) = StartProgress(plan);
        try
        {
            // ExtractTextAsync runs on the thread pool so the UI stays responsive
            // even when MinimalPdfText is chewing through a multi-megabyte PDF.
            var result = await _api.ExtractTextAsync(doc.Id, reporter, cts.Token);
            if (result is null)
            {
                Log("ERROR: " + Strings.T("processing.error.no_doc"));
                _progress.Finish(false, "processing.error.no_doc");
                return;
            }
            Log($"OCR: {result.Engine}  |  pages: {result.Pages}  |  chars: {result.Text.Length}");
            Log("");
            _logBox.AppendText(result.Text);
            _progress.Finish(true,
                FormatDone("processing.status.done.extract", result.Pages, result.Text.Length));
        }
        catch (OperationCanceledException)
        {
            Log("Cancelled.");
            _progress.Finish(false, "progress.cancelled");
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _progress.Finish(false, "processing.error.generic");
        }
        finally
        {
            cts.Dispose();
            SetBusy(false);
        }
    }

    // -- 2) Convert to DOCX --------------------------------------------------

    private async Task ConvertToDocxAsync()
    {
        var doc = await EnsureDocumentAsync();
        if (doc is null) return;

        _logBox.Clear();
        Log($"{Strings.T("processing.log.file")}: {doc.Filename}");
        SetBusy(true);

        var plan = Plans.For(ProgressAction.Convert, doc.MimeType);
        var (cts, reporter) = StartProgress(plan);
        try
        {
            var layout = await _api.ExtractLayoutAsync(
                doc.Id, reporter, progressStepIndex: 0, ct: cts.Token);
            if (layout is null)
            {
                Log("ERROR: " + Strings.T("processing.error.no_doc"));
                _progress.Finish(false, "processing.error.no_doc");
                return;
            }
            Log($"{layout.ExtractedBy}  |  " + string.Format(Strings.T("processing.log.blocks"), layout.Blocks.Count, layout.Images.Count));
            if (layout.Title is not null) Log($"Title: {layout.Title}");

            // Step 1: DOCX export. The builder itself is synchronous and fast,
            // but emit step boundaries so the bar visibly advances.
            reporter.Report(new ProgressReport(1, 0));
            var baseName = Path.GetFileNameWithoutExtension(doc.Filename);
            var path = _api.ExportLayoutDocx(layout, baseName);
            reporter.Report(new ProgressReport(1, 1));

            Log($"DOCX: {path}");
            // Cache the produced DOCX so the next "Braille book bundle" run
            // skips the (paid, slow) Claude vision call and reads from this
            // file instead — and picks up any edits the user makes in Word.
            _state.SetConvertedDocx(doc.Id, path);
            _progress.Finish(true, "processing.status.done.docx");

            try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); }
            catch { /* ignore */ }
        }
        catch (OperationCanceledException)
        {
            Log("Cancelled.");
            _progress.Finish(false, "progress.cancelled");
        }
        catch (DotMind.Desktop.Engine.Cloud.AiApiException ex)
        {
            Log($"{ex.ProviderId} API error ({ex.StatusCode}): {ex.Message}");
            _progress.Finish(false, ex.StatusCode == 0 ? "processing.error.no_key" : "processing.error.api");
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _progress.Finish(false, "processing.error.generic");
        }
        finally
        {
            cts.Dispose();
            SetBusy(false);
        }
    }

    // -- 3) Package book (DOCX only) -----------------------------------------

    private async Task PackageBookAsync()
    {
        var doc = await EnsureDocumentAsync();
        if (doc is null) return;

        const string docxMime = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        var isDocx = string.Equals(doc.MimeType, docxMime, StringComparison.OrdinalIgnoreCase);
        var cachedDocx = _state.GetConvertedDocxFor(doc.Id);

        if (!isDocx && cachedDocx is null)
        {
            MessageBox.Show(
                FindForm(),
                Strings.T("processing.error.package_needs_docx.body"),
                Strings.T("processing.error.package_needs_docx.title"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        _logBox.Clear();
        Log($"{Strings.T("processing.log.file")}: {doc.Filename}");
        SetBusy(true);

        var plan = Plans.For(ProgressAction.Package, docxMime);
        var (cts, reporter) = StartProgress(plan);
        try
        {
            // Step 0: layout from DOCX — no Claude vision call.
            LayoutDocument? layout;
            if (cachedDocx is not null)
            {
                Log(Strings.T("processing.log.step.layout_from_docx"));
                Log($"     {Path.GetFileName(cachedDocx)}");
                layout = await _api.ReadDocxAsLayoutAsync(
                    cachedDocx, reporter, progressStepIndex: 0, ct: cts.Token);
            }
            else
            {
                Log(Strings.T("processing.log.step.layout_from_docx"));
                layout = await _api.ExtractLayoutAsync(
                    doc.Id, reporter, progressStepIndex: 0, ct: cts.Token);
            }
            if (layout is null)
            {
                Log("ERROR: " + Strings.T("processing.error.no_doc"));
                _progress.Finish(false, "processing.error.no_doc");
                return;
            }
            Log("     " + string.Format(Strings.T("processing.log.blocks"), layout.Blocks.Count, layout.Images.Count));

            var refinedPlan = Plans.For(ProgressAction.Package, docxMime, layout.Images.Count);
            _progress.Rebase(refinedPlan, completedStepIndex: 1);

            Log(Strings.T("processing.log.step.proofread"));
            var (fixedLayout, report) = await _api.ProofreadAsync(
                layout, autoApply: null, reporter, progressStepIndex: 1, ct: cts.Token);
            Log("     " + string.Format(Strings.T("processing.log.issues"), report.Issues.Count, report.AutoApplied));

            Log(Strings.T("processing.log.step.write"));
            var bookTitle = fixedLayout.Title ?? Path.GetFileNameWithoutExtension(doc.Filename);
            var result = await _api.PackageBookAsync(
                fixedLayout, bookTitle, describeImages: true,
                progress: reporter, progressBaseStepIndex: 2, ct: cts.Token);

            Log(string.Format(Strings.T("processing.log.package_done"), result.RootDir));
            Log($"  DOCX: {Path.GetFileName(result.BookDocxPath)}");
            if (result.BookBrlPath is not null) Log($"  BRL:  {Path.GetFileName(result.BookBrlPath)}");
            Log($"  Images: {result.Images.Count}");

            _progress.Finish(true, "processing.status.done.package");
            try { System.Diagnostics.Process.Start("explorer.exe", result.RootDir); }
            catch { /* ignore */ }
        }
        catch (OperationCanceledException)
        {
            Log("Cancelled.");
            _progress.Finish(false, "progress.cancelled");
        }
        catch (DotMind.Desktop.Engine.Cloud.AiApiException ex)
        {
            Log($"{ex.ProviderId} API error ({ex.StatusCode}): {ex.Message}");
            _progress.Finish(false, ex.StatusCode == 0 ? "processing.error.no_key" : "processing.error.api");
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _progress.Finish(false, "processing.error.generic");
        }
        finally
        {
            cts.Dispose();
            SetBusy(false);
        }
    }

    // -- 4-6) Quick extract: tables / images / codes ------------------------

    private async Task ExtractTablesAsync() =>
        await RunQuickExtractAsync(QuickKind.Tables);

    private async Task ExtractImagesAsync() =>
        await RunQuickExtractAsync(QuickKind.Images);

    private async Task ExtractCodesAsync() =>
        await RunQuickExtractAsync(QuickKind.Codes);

    private enum QuickKind { Tables, Images, Codes }

    private async Task RunQuickExtractAsync(QuickKind kind)
    {
        var doc = await EnsureDocumentAsync();
        if (doc is null) return;

        _logBox.Clear();
        Log($"{Strings.T("processing.log.file")}: {doc.Filename}");
        SetBusy(true);

        // Centralised plan (mime-aware: DOCX skips the vision call). Uses the
        // same Plans.For factory as the other three primary actions so the
        // ProgressPanel renders an identical step list.
        var action = kind switch
        {
            QuickKind.Tables => ProgressAction.QuickTables,
            QuickKind.Images => ProgressAction.QuickImages,
            QuickKind.Codes  => ProgressAction.QuickCodes,
            _ => ProgressAction.QuickTables,
        };
        var plan = Plans.For(action, doc.MimeType);
        var (cts, reporter) = StartProgress(plan);

        try
        {
            // Reuse the cached DOCX if the user already converted; otherwise
            // pay for vision once. The same caching trick the package flow uses.
            var cachedDocx = _state.GetConvertedDocxFor(doc.Id);
            LayoutDocument? layout;
            if (cachedDocx is not null)
            {
                Log(Strings.T("processing.log.step.layout_from_docx"));
                layout = await _api.ReadDocxAsLayoutAsync(
                    cachedDocx, reporter, progressStepIndex: 0, ct: cts.Token);
            }
            else
            {
                Log(Strings.T("processing.log.step.layout_from_docx"));
                layout = await _api.ExtractLayoutAsync(
                    doc.Id, reporter, progressStepIndex: 0, ct: cts.Token);
            }
            if (layout is null)
            {
                Log("ERROR: " + Strings.T("processing.error.no_doc"));
                _progress.Finish(false, "processing.error.no_doc");
                return;
            }
            Log("     " + string.Format(Strings.T("processing.log.blocks"), layout.Blocks.Count, layout.Images.Count));

            var bookTitle = layout.Title ?? Path.GetFileNameWithoutExtension(doc.Filename);
            string outDir = kind switch
            {
                QuickKind.Tables => await _api.ExtractTablesAsync(layout, bookTitle, explain: true, progress: reporter, progressStepIndex: 1, ct: cts.Token),
                QuickKind.Images => await _api.ExtractImagesAsync(layout, bookTitle, describe: true, progress: reporter, progressStepIndex: 1, ct: cts.Token),
                QuickKind.Codes  => await _api.ExtractCodesAsync(layout, bookTitle, explain: true, progress: reporter, progressStepIndex: 1, ct: cts.Token),
                _ => string.Empty,
            };

            Log(string.Format(Strings.T("processing.quick.done"), outDir));
            _progress.Finish(true, "processing.quick.done.status");

            try { System.Diagnostics.Process.Start("explorer.exe", outDir); }
            catch { /* ignore */ }
        }
        catch (OperationCanceledException)
        {
            Log("Cancelled.");
            _progress.Finish(false, "progress.cancelled");
        }
        catch (DotMind.Desktop.Engine.Cloud.AiApiException ex)
        {
            Log($"{ex.ProviderId} API error ({ex.StatusCode}): {ex.Message}");
            _progress.Finish(false, ex.StatusCode == 0 ? "processing.error.no_key" : "processing.error.api");
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _progress.Finish(false, "processing.error.generic");
        }
        finally
        {
            cts.Dispose();
            SetBusy(false);
        }
    }

    // -- 7) DOCX → brayl unicode (offline) ----------------------------------

    /// <summary>
    /// Lokal (AI'siz) konvertatsiya — kiruvchi DOCXning shaklini saqlab,
    /// matnini brayl unicode'ga aylantiradi. Tugma faqat DOCX hujjatlar uchun
    /// ishlaydi; boshqasini tanlasa, foydalanuvchini ogohlantiramiz.
    /// </summary>
    private async Task ConvertDocxToBrailleAsync()
    {
        var doc = await EnsureDocumentAsync();
        if (doc is null) return;

        const string docxMime = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        if (!string.Equals(doc.MimeType, docxMime, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(
                this,
                Strings.T("processing.quick.brailleUnicodeDocx.docxonly.body"),
                Strings.T("processing.quick.brailleUnicodeDocx.docxonly.title"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        // Brayl jadvalini har konvertatsiyadan oldin tanlash imkonini beramiz.
        // Standart — Settings → Brayl tabidagi saqlangan tanlov.
        var userSettings = await _api.GetSettingsAsync();
        var defaultLang  = userSettings?.DefaultLanguage ?? "uz-latn";
        var defaultGrade = userSettings?.DefaultGrade    ?? 1;

        string language;
        int grade;
        // Sozlamalardagi Liblouis o'rnatma papkasi (root) — agar foydalanuvchi
        // tizimda alohida liblouis o'rnatgan bo'lsa, o'sha yerdagi jadvallar
        // ham picker'da paydo bo'ladi.
        var extraLiblouisRoot = _api.GetSecrets().LiblouisDir;
        using (var picker = new BrailleTablePickerDialog(defaultLang, defaultGrade, extraLiblouisRoot))
        {
            if (picker.ShowDialog(this) != DialogResult.OK)
            {
                // Foydalanuvchi bekor qildi — hech narsa qilmaymiz.
                return;
            }
            language = picker.PickedLanguage;
            grade    = picker.PickedGrade;
        }

        _logBox.Clear();
        Log($"{Strings.T("processing.log.file")}: {doc.Filename}");
        Log(string.Format(Strings.T("brailleDocx.picker.using"), language, grade));
        SetBusy(true);

        var plan = Plans.For(ProgressAction.BrailleUnicodeDocx, doc.MimeType);
        var (cts, reporter) = StartProgress(plan);

        try
        {
            var outPath = await _api.ConvertDocxToBrailleAsync(
                doc.Id, language, grade, reporter, progressBaseStepIndex: 0, ct: cts.Token);

            Log(string.Format(Strings.T("processing.quick.brailleUnicodeDocx.done"), outPath));
            _progress.Finish(true, "processing.quick.done.status");

            // Yangi faylni Explorer'da ko'rsatish (parent papkasi).
            try
            {
                System.Diagnostics.Process.Start("explorer.exe",
                    "/select,\"" + outPath + "\"");
            }
            catch { /* ignore */ }
        }
        catch (OperationCanceledException)
        {
            Log("Cancelled.");
            _progress.Finish(false, "progress.cancelled");
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _progress.Finish(false, "processing.error.generic");
        }
        finally
        {
            cts.Dispose();
            SetBusy(false);
        }
    }

    private static string FormatDone(string key, params object[] args)
    {
        try { return string.Format(Strings.T(key), args); }
        catch { return Strings.T(key); }
    }
}
