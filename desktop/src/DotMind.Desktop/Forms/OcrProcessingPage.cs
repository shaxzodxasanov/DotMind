// Workflow page: three clear actions for the active document.
//
//   1) Matn ajratib olish   — OCR / DOCX read, shows plain text
//   2) Word'ga aylantirish  — full Claude layout + DocxBuilder
//   3) Brayl kitob to'plami — layout + proofread + image describe + tactile,
//                             packaged into chapter/section folders
//
// Each action runs end-to-end; user does not have to choose engines, options,
// or sub-flags. A ProgressPanel above the log shows the operation's step
// plan (with the current step highlighted), an overall progress bar, an
// estimated time remaining, and a Cancel button. The Package flow auto-routes
// DOCX inputs through the local DocxReader (no Claude call) and PDFs through
// Claude vision; the first step label reflects the chosen path.

using DotMind.Core;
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

        // Three big action cards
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
            Color.FromArgb(0x5B, 0xB8, 0xF5));
        extractBtn.Click += async (_, _) => await ExtractOnlyAsync();

        var convertBtn = MakeActionButton(
            Strings.T("processing.action.convert"),
            Strings.T("processing.action.convert.sub"),
            Color.FromArgb(0x22, 0xC5, 0x5E));
        convertBtn.Click += async (_, _) => await ConvertToDocxAsync();

        var packageBtn = MakeActionButton(
            Strings.T("processing.action.package"),
            Strings.T("processing.action.package.sub"),
            Color.FromArgb(0x8B, 0x5C, 0xF6));
        packageBtn.Click += async (_, _) => await PackageBookAsync();

        actions.Controls.AddRange([extractBtn, convertBtn, packageBtn]);
        Controls.Add(actions);
        _actionButtons = [extractBtn, convertBtn, packageBtn];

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

        VisibleChanged += (_, _) => { if (Visible) UpdateDocLabel(); };
        _state.StateChanged += UpdateDocLabel;
    }

    private static Button MakeActionButton(string text, string subtitle, Color color)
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
            Size = new Size(232, 48),
        };
        btn.Controls.Add(sub);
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
    }

    private void Log(string msg) =>
        _logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");

    private void SetBusy(bool busy)
    {
        foreach (var b in _actionButtons) b.Enabled = !busy;
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
    }

    private DotMind.Core.DocumentRead? RequireDoc()
    {
        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            _logBox.AppendText(Strings.T("processing.no_file") + Environment.NewLine);
        }
        return doc;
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
        var doc = RequireDoc();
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
        var doc = RequireDoc();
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
        catch (DotMind.Desktop.Engine.Cloud.ClaudeApiException ex)
        {
            Log($"Claude API error ({ex.StatusCode}): {ex.Message}");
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

    // -- 3) Package book -----------------------------------------------------

    private async Task PackageBookAsync()
    {
        var doc = RequireDoc();
        if (doc is null) return;

        _logBox.Clear();
        Log($"{Strings.T("processing.log.file")}: {doc.Filename}");
        SetBusy(true);

        // The package plan has 6 steps. We don't yet know the image count
        // before the layout is extracted, so the plan factory is called twice:
        // once with imageCount=0 (initial UI), then re-Started once we know
        // the real count. This is a small hack but keeps the ETA honest.
        var cachedDocx = _state.GetConvertedDocxFor(doc.Id);
        var sourceMime = cachedDocx is not null
            ? "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
            : doc.MimeType;
        var plan = Plans.For(ProgressAction.Package, sourceMime);
        var (cts, reporter) = StartProgress(plan);
        try
        {
            // Step 0: layout — prefer cached DOCX over re-calling Claude.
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
                Log(Strings.T("processing.log.step.layout"));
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

            // Now that we know the actual image count, rebase the plan so the
            // bar weighting reflects reality. Rebase keeps the running plan
            // visible (no flicker) and just swaps the weights / labels.
            var refinedPlan = Plans.For(ProgressAction.Package, sourceMime, layout.Images.Count);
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
        catch (DotMind.Desktop.Engine.Cloud.ClaudeApiException ex)
        {
            Log($"Claude API error ({ex.StatusCode}): {ex.Message}");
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

    private static string FormatDone(string key, params object[] args)
    {
        try { return string.Format(Strings.T(key), args); }
        catch { return Strings.T(key); }
    }
}
