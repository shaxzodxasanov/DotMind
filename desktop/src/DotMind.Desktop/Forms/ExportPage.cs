using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class ExportPage : UserControl
{
    private readonly DotMindApiClient _api;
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

    public ExportPage(DotMindApiClient api, AppStateService state)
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
        var job = _state.ActiveJob;
        if (job is null)
        {
            _statusLabel.Text = "No processed job available. Run the pipeline first.";
            _statusLabel.ForeColor = Color.Orange;
            return;
        }

        if (_formatList.SelectedIndex < 0) return;
        var format = Formats[_formatList.SelectedIndex].Value;

        using var dlg = new SaveFileDialog
        {
            Title = "Save exported file",
            FileName = $"dotmind-export.{format}",
            Filter = $"{format.ToUpperInvariant()} files|*.{format}|All files|*.*",
        };

        if (dlg.ShowDialog() != DialogResult.OK) return;

        _statusLabel.Text = "Exporting...";
        _statusLabel.ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0);

        try
        {
            await using var stream = await _api.ExportAsync(job.Id, format);
            await using var fileStream = File.Create(dlg.FileName);
            await stream.CopyToAsync(fileStream);

            _statusLabel.Text = $"Saved to: {dlg.FileName}";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Export failed: {ex.Message}";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }
}
