// Workflow page: three clear actions for the active document.
//
//   1) Matn ajratib olish   — OCR / DOCX read, shows plain text
//   2) Word'ga aylantirish  — full Claude layout + DocxBuilder
//   3) Brayl kitob to'plami — layout + proofread + image describe + tactile,
//                             packaged into chapter/section folders
//
// Each action runs end-to-end; user does not have to choose engines, options,
// or sub-flags. Status and log appear in a single panel below the buttons.
// Language / grade are picked from settings; the buttons handle defaults.

using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class OcrProcessingPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;
    private readonly Label _docLabel;
    private readonly Label _statusLabel;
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
            Text = "Ishlov berish",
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
            "📝  Matn ajratib olish",
            "PDF/DOCX/rasmdan oddiy matnni tezkor o'qib chiqarish",
            Color.FromArgb(0x5B, 0xB8, 0xF5));
        extractBtn.Click += (_, _) => ExtractOnly();

        var convertBtn = MakeActionButton(
            "📘  Word'ga aylantirish",
            "Sarlavhalar, jadval, rasm bilan formatlangan DOCX (Claude vision)",
            Color.FromArgb(0x22, 0xC5, 0x5E));
        convertBtn.Click += async (_, _) => await ConvertToDocxAsync();

        var packageBtn = MakeActionButton(
            "⠿  Brayl kitob to'plami",
            "Bob/bo'lim papkalar, rasm tasviri, nuqtali grafika, brayl matn",
            Color.FromArgb(0x8B, 0x5C, 0xF6));
        packageBtn.Click += async (_, _) => await PackageBookAsync();

        actions.Controls.AddRange([extractBtn, convertBtn, packageBtn]);
        Controls.Add(actions);
        _actionButtons = [extractBtn, convertBtn, packageBtn];

        // Status line
        _statusLabel = new Label
        {
            Text = "Tayyor.",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x66, 0x66, 0x88),
            Dock = DockStyle.Top,
            Height = 30,
            Padding = new Padding(0, 6, 0, 0),
        };
        Controls.Add(_statusLabel);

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
            _docLabel.Text = $"Faol fayl:  {doc.Filename}   ({doc.MimeType})";
            _docLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        else
        {
            _docLabel.Text = "Fayl tanlanmagan. Dashboard sahifasidan oching yoki Ctrl+O bosing.";
            _docLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }

    private void SetStatus(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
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
            SetStatus("Fayl tanlanmagan.", Color.FromArgb(0xEF, 0x44, 0x44));
        }
        return doc;
    }

    // -- 1) Extract text only ------------------------------------------------

    private void ExtractOnly()
    {
        var doc = RequireDoc();
        if (doc is null) return;

        _logBox.Clear();
        SetStatus("Matn ajratib olinmoqda…", Color.FromArgb(0x5B, 0xB8, 0xF5));
        Log($"Fayl: {doc.Filename}");
        SetBusy(true);
        try
        {
            var result = _api.ExtractText(doc.Id);
            if (result is null)
            {
                Log("XATO: hujjat topilmadi.");
                SetStatus("Hujjat topilmadi.", Color.FromArgb(0xEF, 0x44, 0x44));
                return;
            }
            Log($"OCR vositasi: {result.Engine}  |  Sahifalar: {result.Pages}  |  Belgilar: {result.Text.Length}");
            Log("");
            _logBox.AppendText(result.Text);
            SetStatus($"Tayyor — {result.Pages} sahifa, {result.Text.Length} belgi.",
                Color.FromArgb(0x22, 0xC5, 0x5E));
        }
        catch (Exception ex)
        {
            Log($"XATO: {ex.Message}");
            SetStatus("Xato yuz berdi.", Color.FromArgb(0xEF, 0x44, 0x44));
        }
        finally
        {
            SetBusy(false);
        }
    }

    // -- 2) Convert to DOCX --------------------------------------------------

    private async Task ConvertToDocxAsync()
    {
        var doc = RequireDoc();
        if (doc is null) return;

        _logBox.Clear();
        SetStatus("Word'ga aylantirilmoqda… (Claude vision)", Color.FromArgb(0x22, 0xC5, 0x5E));
        Log($"Fayl: {doc.Filename}");
        SetBusy(true);
        try
        {
            var layout = await _api.ExtractLayoutAsync(doc.Id);
            if (layout is null)
            {
                Log("XATO: hujjat topilmadi.");
                SetStatus("Hujjat topilmadi.", Color.FromArgb(0xEF, 0x44, 0x44));
                return;
            }
            Log($"Vosita: {layout.ExtractedBy}  |  Bloklar: {layout.Blocks.Count}  |  Rasmlar: {layout.Images.Count}");
            if (layout.Title is not null) Log($"Sarlavha: {layout.Title}");

            var baseName = Path.GetFileNameWithoutExtension(doc.Filename);
            var path = _api.ExportLayoutDocx(layout, baseName);
            Log($"DOCX saqlandi: {path}");
            SetStatus("DOCX tayyor.", Color.FromArgb(0x22, 0xC5, 0x5E));

            try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); }
            catch { /* ignore */ }
        }
        catch (DotMind.Desktop.Engine.Cloud.ClaudeApiException ex)
        {
            Log($"Claude API xatosi ({ex.StatusCode}): {ex.Message}");
            SetStatus(ex.StatusCode == 0
                ? "Claude API kaliti kiritilmagan — Sozlamalar."
                : "Claude API xatosi.", Color.FromArgb(0xEF, 0x44, 0x44));
        }
        catch (Exception ex)
        {
            Log($"XATO: {ex.Message}");
            SetStatus("Xato yuz berdi.", Color.FromArgb(0xEF, 0x44, 0x44));
        }
        finally
        {
            SetBusy(false);
        }
    }

    // -- 3) Package book -----------------------------------------------------

    private async Task PackageBookAsync()
    {
        var doc = RequireDoc();
        if (doc is null) return;

        _logBox.Clear();
        SetStatus("Brayl kitob to'plami yaratilmoqda…", Color.FromArgb(0x8B, 0x5C, 0xF6));
        Log($"Fayl: {doc.Filename}");
        SetBusy(true);
        try
        {
            Log("1/3  Maket aniqlanmoqda…");
            var layout = await _api.ExtractLayoutAsync(doc.Id);
            if (layout is null)
            {
                Log("XATO: hujjat topilmadi.");
                SetStatus("Hujjat topilmadi.", Color.FromArgb(0xEF, 0x44, 0x44));
                return;
            }
            Log($"     Bloklar: {layout.Blocks.Count}, rasmlar: {layout.Images.Count}");

            Log("2/3  Tahrir tekshiruvi (Claude)…");
            var (fixedLayout, report) = await _api.ProofreadAsync(layout);
            Log($"     Topilgan xatoliklar: {report.Issues.Count}  |  Avto-qabul: {report.AutoApplied}");

            Log("3/3  Bob/bo'lim papkalari, brayl, rasm tasviri va nuqtali grafika yozilmoqda…");
            var bookTitle = fixedLayout.Title ?? Path.GetFileNameWithoutExtension(doc.Filename);
            var result = await _api.PackageBookAsync(fixedLayout, bookTitle, describeImages: true);

            Log($"To'plam yaratildi: {result.RootDir}");
            Log($"  Kitob DOCX: {Path.GetFileName(result.BookDocxPath)}");
            if (result.BookBrlPath is not null) Log($"  Kitob BRL:  {Path.GetFileName(result.BookBrlPath)}");
            Log($"  Rasm to'plamlari: {result.Images.Count} ta");

            SetStatus("Brayl kitob to'plami tayyor.", Color.FromArgb(0x22, 0xC5, 0x5E));
            try { System.Diagnostics.Process.Start("explorer.exe", result.RootDir); }
            catch { /* ignore */ }
        }
        catch (DotMind.Desktop.Engine.Cloud.ClaudeApiException ex)
        {
            Log($"Claude API xatosi ({ex.StatusCode}): {ex.Message}");
            SetStatus(ex.StatusCode == 0
                ? "Claude API kaliti kiritilmagan — Sozlamalar."
                : "Claude API xatosi.", Color.FromArgb(0xEF, 0x44, 0x44));
        }
        catch (Exception ex)
        {
            Log($"XATO: {ex.Message}");
            SetStatus("Xato yuz berdi.", Color.FromArgb(0xEF, 0x44, 0x44));
        }
        finally
        {
            SetBusy(false);
        }
    }
}
