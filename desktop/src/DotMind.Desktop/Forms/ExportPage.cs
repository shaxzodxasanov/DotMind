using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class ExportPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;
    private readonly ListBox _formatList;
    private readonly Label _statusLabel;

    private static readonly (string Label, string Value)[] Formats =
    [
        ("BRF  (ASCII Braille)", "brf"),
        ("BRL  (Unicode Braille)", "brl"),
        ("TXT  (Plain text)", "txt"),
        ("DOCX (Word document)", "docx"),
        ("PDF  (Portable Document)", "pdf"),
        ("MP3  (Audio)", "mp3"),
    ];

    public ExportPage(LocalEngine api, AppStateService state)
    {
        _api = api;
        _state = state;
        Padding = new Padding(32);

        var title = new Label
        {
            Text = "Export",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        Controls.Add(new Label
        {
            Text = "Select export format:",
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
        });

        _formatList = new ListBox
        {
            Dock = DockStyle.Top,
            Height = 180,
            Font = new Font("Segoe UI", 11f),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
        };
        foreach (var (label, _) in Formats)
            _formatList.Items.Add(label);
        _formatList.SelectedIndex = 0;
        Controls.Add(_formatList);

        var exportBtn = new Button
        {
            Text = "Export & Save",
            Dock = DockStyle.Top,
            Height = 44,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 12, 0, 8),
        };
        exportBtn.FlatAppearance.BorderSize = 0;
        exportBtn.Click += async (_, _) => await ExportAsync();
        Controls.Add(exportBtn);

        var printBtn = new Button
        {
            Text = "Print BRF to embosser…",
            Dock = DockStyle.Top,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x44, 0x44, 0x66),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 0, 8),
            AccessibleName = "Send an existing BRF file straight to a Windows printer (typically a braille embosser)",
        };
        printBtn.FlatAppearance.BorderSize = 0;
        printBtn.Click += (_, _) => PrintBrf();
        Controls.Add(printBtn);

        _statusLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font("Segoe UI", 10f),
            ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E),
        };
        Controls.Add(_statusLabel);

        Controls.Add(new Label
        {
            Text = "For physical embossing, export as BRF and import into your embosser software (e.g. DBT, Tiger).",
            Dock = DockStyle.Top,
            Height = 40,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x66, 0x66, 0x88),
            Padding = new Padding(0, 8, 0, 0),
        });
    }

    private async Task ExportAsync()
    {
        if (_formatList.SelectedIndex < 0) return;
        var format = Formats[_formatList.SelectedIndex].Value;

        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            SetStatus("Open a file first (Ctrl+O).", Color.Orange);
            return;
        }

        // Auto-run OCR pipeline if we don't yet have a successful job for the
        // currently-loaded document. Without this, Export would silently emit
        // empty content (or stale output from a previous document).
        var job = _state.ActiveJob;
        if (job is null || job.DocumentId != doc.Id || job.Status != "done")
        {
            SetStatus("Running OCR pipeline…", Color.FromArgb(0x6E, 0x48, 0xF0));
            job = await RunPipelineWithDefaultsAsync(doc.Id);
            if (job is null || job.Status != "done")
            {
                SetStatus($"OCR failed: {job?.Error ?? "no result"}", Color.FromArgb(0xEF, 0x44, 0x44));
                return;
            }
            _state.ActiveJob = job;
            _state.NotifyChanged();
        }

        using var dlg = new SaveFileDialog
        {
            Title = "Save exported file",
            FileName = $"{Path.GetFileNameWithoutExtension(doc.Filename)}.{format}",
            Filter = $"{format.ToUpperInvariant()} files|*.{format}|All files|*.*",
        };

        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

        SetStatus("Exporting…", Color.FromArgb(0x6E, 0x48, 0xF0));

        try
        {
            await using var stream = await _api.ExportAsync(job.Id, format);
            await using var fileStream = File.Create(dlg.FileName);
            await stream.CopyToAsync(fileStream);

            SetStatus($"Saved to: {dlg.FileName}", Color.FromArgb(0x22, 0xC5, 0x5E));
        }
        catch (Exception ex)
        {
            SetStatus($"Export failed: {ex.Message}", Color.FromArgb(0xEF, 0x44, 0x44));
        }
    }

    private async Task<BrailleJobRead?> RunPipelineWithDefaultsAsync(Guid documentId)
    {
        var settings = await _api.GetSettingsAsync();
        var language = settings?.DefaultLanguage ?? "uz-latn";
        var grade = settings?.DefaultGrade ?? 1;

        var req = new PipelineRunRequest(
            Language: language,
            Grade: grade,
            RunAiClean: true,
            DetectFormulas: true,
            DetectTables: true);

        try
        {
            return await _api.RunPipelineAsync(documentId, req);
        }
        catch
        {
            return null;
        }
    }

    private void PrintBrf()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Select BRF file to print",
            Filter = "Braille files|*.brf;*.brl;*.txt|All files|*.*",
        };
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

        try
        {
            var printer = _api.PrintBrfFile(dlg.FileName, FindForm());
            SetStatus(printer is null ? "Print cancelled." : $"Sent to {printer}.",
                printer is null ? Color.Orange : Color.FromArgb(0x22, 0xC5, 0x5E));
        }
        catch (Exception ex)
        {
            SetStatus($"Print failed: {ex.Message}", Color.FromArgb(0xEF, 0x44, 0x44));
        }
    }

    private void SetStatus(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
    }
}
