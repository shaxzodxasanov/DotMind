using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class OcrProcessingPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;
    private readonly ComboBox _langCombo;
    private readonly NumericUpDown _gradeNum;
    private readonly CheckBox _ocrCheck;
    private readonly CheckBox _aiCleanCheck;
    private readonly CheckBox _formulaCheck;
    private readonly CheckBox _tableCheck;
    private readonly TextBox _logBox;
    private readonly Label _statusLabel;

    public OcrProcessingPage(LocalEngine api, AppStateService state)
    {
        _api = api;
        _state = state;
        Padding = new Padding(32);

        var title = new Label
        {
            Text = "OCR Processing Pipeline",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        // Options panel
        var optPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 130,
            WrapContents = true,
            Padding = new Padding(0, 8, 0, 8),
        };

        optPanel.Controls.Add(new Label { Text = "Language:", Width = 70, Height = 30, TextAlign = ContentAlignment.MiddleLeft });
        _langCombo = new ComboBox { Width = 130, DropDownStyle = ComboBoxStyle.DropDownList };
        _langCombo.Items.AddRange(["uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math"]);
        _langCombo.SelectedIndex = 0;
        optPanel.Controls.Add(_langCombo);

        optPanel.Controls.Add(new Label { Text = "  Grade:", Width = 60, Height = 30, TextAlign = ContentAlignment.MiddleLeft });
        _gradeNum = new NumericUpDown { Width = 60, Minimum = 1, Maximum = 3, Value = 1 };
        optPanel.Controls.Add(_gradeNum);

        optPanel.Controls.Add(new Label { Width = 400, Height = 1 }); // line break

        _ocrCheck = new CheckBox
        {
            Text = "Run OCR (PDF → text)",
            Checked = true,
            Width = 180,
            Height = 28,
            AccessibleName = "Run OCR to extract text from the document",
        };
        _aiCleanCheck = new CheckBox { Text = "AI Text Cleanup", Checked = true, Width = 140, Height = 28 };
        _formulaCheck = new CheckBox { Text = "Detect Formulas", Checked = true, Width = 140, Height = 28 };
        _tableCheck = new CheckBox { Text = "Detect Tables", Checked = true, Width = 140, Height = 28 };
        optPanel.Controls.AddRange([_ocrCheck, _aiCleanCheck, _formulaCheck, _tableCheck]);
        Controls.Add(optPanel);

        // Buttons row
        var btnRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 50,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 4),
        };

        var runBtn = new Button
        {
            Text = "Run Pipeline",
            Width = 180,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0),
        };
        runBtn.FlatAppearance.BorderSize = 0;
        runBtn.Click += async (_, _) => await RunAsync();
        btnRow.Controls.Add(runBtn);

        var extractBtn = new Button
        {
            Text = "Extract text only",
            Width = 160,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x5B, 0xB8, 0xF5),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            AccessibleName = "Extract text from the document without running the full braille pipeline",
        };
        extractBtn.FlatAppearance.BorderSize = 0;
        extractBtn.Click += (_, _) => ExtractOnly();
        btnRow.Controls.Add(extractBtn);

        var convertBtn = new Button
        {
            Text = "Convert to DOCX (Claude)",
            Width = 220,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x22, 0xC5, 0x5E),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(8, 0, 0, 0),
            AccessibleName = "Send the document to Claude vision and save a formatted DOCX",
        };
        convertBtn.FlatAppearance.BorderSize = 0;
        convertBtn.Click += async (_, _) => await ConvertToDocxAsync();
        btnRow.Controls.Add(convertBtn);

        var proofBtn = new Button
        {
            Text = "Proofread + DOCX",
            Width = 180,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0xF5, 0x9E, 0x0B),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(8, 0, 0, 0),
            AccessibleName = "Extract layout, run a Claude proofread pass, then save DOCX",
        };
        proofBtn.FlatAppearance.BorderSize = 0;
        proofBtn.Click += async (_, _) => await ProofreadAndConvertAsync();
        btnRow.Controls.Add(proofBtn);

        var packageBtn = new Button
        {
            Text = "Package Book",
            Width = 160,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x8B, 0x5C, 0xF6),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(8, 0, 0, 0),
            AccessibleName = "Extract layout and emit a chapter/section folder tree with figures and tactile graphics",
        };
        packageBtn.FlatAppearance.BorderSize = 0;
        packageBtn.Click += async (_, _) => await PackageBookAsync();
        btnRow.Controls.Add(packageBtn);

        Controls.Add(btnRow);

        _statusLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font("Segoe UI", 10f),
            ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0),
        };
        Controls.Add(_statusLabel);

        _logBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(0x1E, 0x1B, 0x2F),
            ForeColor = Color.FromArgb(0x88, 0xFF, 0x88),
            Font = new Font("Consolas", 10f),
            BorderStyle = BorderStyle.None,
        };
        Controls.Add(_logBox);
    }

    private void Log(string msg) =>
        _logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");

    private void LogBlock(string label, string text)
    {
        _logBox.AppendText($"--- {label} ---{Environment.NewLine}");
        _logBox.AppendText(text);
        if (!text.EndsWith('\n')) _logBox.AppendText(Environment.NewLine);
        _logBox.AppendText($"--- end {label} ---{Environment.NewLine}");
    }

    private async Task RunAsync()
    {
        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            _statusLabel.Text = "No document selected. Open one with Ctrl+O.";
            _statusLabel.ForeColor = Color.Orange;
            return;
        }

        _logBox.Clear();
        _statusLabel.Text = "Running pipeline...";
        _statusLabel.ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0);
        Log($"Document: {doc.Filename} ({doc.MimeType})");
        Log($"Language: {_langCombo.Text} | Grade: {_gradeNum.Value}");
        Log($"OCR: {_ocrCheck.Checked} | AI Clean: {_aiCleanCheck.Checked} | Formulas: {_formulaCheck.Checked} | Tables: {_tableCheck.Checked}");

        try
        {
            var req = new PipelineRunRequest(
                _langCombo.Text,
                (int)_gradeNum.Value,
                _ocrCheck.Checked,
                _aiCleanCheck.Checked,
                _formulaCheck.Checked,
                _tableCheck.Checked);

            Log("Running pipeline…");
            var job = await _api.RunPipelineAsync(doc.Id, req);
            if (job is null) { Log("ERROR: No response from engine."); return; }

            Log($"Job: {job.Id} | Status: {job.Status}");

            if (job.Status == "done")
            {
                Log($"OCR engine: {job.OcrEngine ?? "(skipped)"} | Pages: {job.OcrPages} | Chars: {job.OcrText?.Length ?? 0}");
                if (!string.IsNullOrWhiteSpace(job.OcrText))
                    LogBlock("OCR text", job.OcrText);

                if (!string.IsNullOrEmpty(job.CleanedText) && job.CleanedText != job.OcrText)
                    LogBlock("Cleaned text", job.CleanedText);

                Log($"Braille output: {job.ResultUnicode?.Length ?? 0} chars");
                _statusLabel.Text = "Done!";
                _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);

                _state.ActiveJob = job;
                _state.NotifyChanged();
            }
            else
            {
                Log($"Pipeline failed: {job.Error ?? "unknown error"}");
                _statusLabel.Text = "Failed";
                _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
            }
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _statusLabel.Text = "Error";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }

    private void ExtractOnly()
    {
        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            _statusLabel.Text = "No document selected. Open one with Ctrl+O.";
            _statusLabel.ForeColor = Color.Orange;
            return;
        }

        _logBox.Clear();
        _statusLabel.Text = "Extracting text…";
        _statusLabel.ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0);
        Log($"Document: {doc.Filename} ({doc.MimeType})");

        try
        {
            var result = _api.ExtractText(doc.Id);
            if (result is null)
            {
                Log("ERROR: Document not found.");
                _statusLabel.Text = "Document not found";
                _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
                return;
            }

            Log($"OCR engine: {result.Engine} | Pages: {result.Pages} | Chars: {result.Text.Length}");
            LogBlock("Extracted text", result.Text);
            _statusLabel.Text = $"Extracted {result.Text.Length} chars from {result.Pages} page(s).";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _statusLabel.Text = "Error";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }

    private async Task ConvertToDocxAsync()
    {
        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            _statusLabel.Text = "No document selected. Open one with Ctrl+O.";
            _statusLabel.ForeColor = Color.Orange;
            return;
        }

        _logBox.Clear();
        _statusLabel.Text = "Extracting layout via Claude…";
        _statusLabel.ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0);
        Log($"Document: {doc.Filename} ({doc.MimeType})");

        try
        {
            var layout = await _api.ExtractLayoutAsync(doc.Id);
            if (layout is null)
            {
                Log("ERROR: Document not found.");
                _statusLabel.Text = "Document not found";
                _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
                return;
            }

            Log($"Extracted by: {layout.ExtractedBy} | Blocks: {layout.Blocks.Count} | Images: {layout.Images.Count}");
            if (layout.Title is not null) Log($"Title: {layout.Title}");

            var baseName = Path.GetFileNameWithoutExtension(doc.Filename);
            var path = _api.ExportLayoutDocx(layout, baseName);
            Log($"Saved DOCX: {path}");
            _statusLabel.Text = "DOCX exported";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);

            // Reveal the file so the user can open it immediately.
            try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); }
            catch { /* ignore */ }
        }
        catch (DotMind.Desktop.Engine.Cloud.ClaudeApiException ex)
        {
            Log($"Claude API error ({ex.StatusCode}): {ex.Message}");
            _statusLabel.Text = ex.StatusCode == 0
                ? "Claude API key missing — open Settings"
                : "Claude API error";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _statusLabel.Text = "Error";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }

    private async Task ProofreadAndConvertAsync()
    {
        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            _statusLabel.Text = "No document selected. Open one with Ctrl+O.";
            _statusLabel.ForeColor = Color.Orange;
            return;
        }

        _logBox.Clear();
        _statusLabel.Text = "Layout → proofread → DOCX…";
        _statusLabel.ForeColor = Color.FromArgb(0xF5, 0x9E, 0x0B);
        Log($"Document: {doc.Filename} ({doc.MimeType})");

        try
        {
            var layout = await _api.ExtractLayoutAsync(doc.Id);
            if (layout is null)
            {
                Log("ERROR: Document not found.");
                _statusLabel.Text = "Document not found";
                _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
                return;
            }

            Log($"Extracted: {layout.Blocks.Count} blocks, {layout.Images.Count} images.");
            Log("Running proofread pass…");

            var (fixedLayout, report) = await _api.ProofreadAsync(layout);
            Log($"Proofread model: {report.Model} | Issues: {report.Issues.Count} | Auto-applied: {report.AutoApplied}");

            foreach (var issue in report.Issues.Take(50))
            {
                Log($"  [{issue.BlockIndex}] {issue.Kind}: \"{Truncate(issue.Original, 60)}\" → \"{Truncate(issue.Suggestion, 60)}\"  ({issue.Explanation})");
            }
            if (report.Issues.Count > 50)
                Log($"  …and {report.Issues.Count - 50} more (full list in the log file).");

            var baseName = Path.GetFileNameWithoutExtension(doc.Filename) + "_proofread";
            var path = _api.ExportLayoutDocx(fixedLayout, baseName);
            Log($"Saved DOCX: {path}");

            _statusLabel.Text = report.AutoApplied
                ? $"Auto-applied {report.Issues.Count} change(s). DOCX saved."
                : $"Found {report.Issues.Count} issue(s). DOCX saved (suggestions not applied — enable Auto-apply in Settings).";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);

            try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); }
            catch { /* ignore */ }
        }
        catch (DotMind.Desktop.Engine.Cloud.ClaudeApiException ex)
        {
            Log($"Claude API error ({ex.StatusCode}): {ex.Message}");
            _statusLabel.Text = ex.StatusCode == 0
                ? "Claude API key missing — open Settings"
                : "Claude API error";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _statusLabel.Text = "Error";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }

    private async Task PackageBookAsync()
    {
        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            _statusLabel.Text = "No document selected. Open one with Ctrl+O.";
            _statusLabel.ForeColor = Color.Orange;
            return;
        }

        _logBox.Clear();
        _statusLabel.Text = "Packaging book…";
        _statusLabel.ForeColor = Color.FromArgb(0x8B, 0x5C, 0xF6);
        Log($"Document: {doc.Filename} ({doc.MimeType})");

        try
        {
            var layout = await _api.ExtractLayoutAsync(doc.Id);
            if (layout is null)
            {
                Log("ERROR: Document not found.");
                _statusLabel.Text = "Document not found";
                _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
                return;
            }

            Log($"Layout: {layout.Blocks.Count} blocks, {layout.Images.Count} images.");
            Log("Writing chapter/section folder tree…");

            var bookTitle = layout.Title ?? Path.GetFileNameWithoutExtension(doc.Filename);
            var result = await _api.PackageBookAsync(layout, bookTitle, describeImages: true,
                language: _langCombo.Text, grade: (int)_gradeNum.Value);

            Log($"Root: {result.RootDir}");
            Log($"Book DOCX: {result.BookDocxPath}");
            if (result.BookBrlPath is not null) Log($"Book BRL:  {result.BookBrlPath}");
            Log($"Packaged {result.Images.Count} image(s).");
            foreach (var img in result.Images.Take(20))
            {
                var label = $"ch {img.ChapterNumber}/sec {img.SectionNumber}/fig {img.FigureNumber}";
                Log($"  [{label}] {Path.GetFileName(img.OriginalPath)}"
                    + (img.DescriptionDocxPath is not null ? "  +tarif" : "")
                    + (img.Tactile is not null ? "  +tactile" : ""));
            }

            _statusLabel.Text = $"Packaged into {result.RootDir}";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);

            try { System.Diagnostics.Process.Start("explorer.exe", result.RootDir); }
            catch { /* ignore */ }
        }
        catch (DotMind.Desktop.Engine.Cloud.ClaudeApiException ex)
        {
            Log($"Claude API error ({ex.StatusCode}): {ex.Message}");
            _statusLabel.Text = ex.StatusCode == 0
                ? "Claude API key missing — open Settings"
                : "Claude API error";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _statusLabel.Text = "Error";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }

    private static string Truncate(string s, int n) =>
        string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n) + "…";
}
