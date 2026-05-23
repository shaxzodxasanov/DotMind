// "Eksport" page is now a single-purpose screen: pick a BRF file and send
// it to a printer (usually a braille embosser). The older "Run pipeline +
// save BRF/DOCX/PDF" flow lived here before, but the simplified UI moved
// document conversion / packaging into the OcrProcessingPage and turned
// this page into a small printer utility.

using DotMind.Desktop.Localization;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class ExportPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly Label _statusLabel;

    public ExportPage(LocalEngine api, AppStateService _)
    {
        _api = api;
        Padding = new Padding(28);
        BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE);

        var title = new Label
        {
            Text = Strings.T("nav.export"),
            Font = new Font("Segoe UI", 20f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        var help = new Label
        {
            Text = Strings.T("export.help"),
            Font = new Font("Segoe UI", 10f),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x66),
            Dock = DockStyle.Top,
            Height = 60,
            Padding = new Padding(0, 4, 0, 8),
        };
        Controls.Add(help);

        var printBtn = new Button
        {
            Text = Strings.T("export.print_brf"),
            Width = 260,
            Height = 48,
            Dock = DockStyle.Top,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 0, 8),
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
    }

    private void PrintBrf()
    {
        using var dlg = new OpenFileDialog
        {
            Title = Strings.T("export.dialog.pick_brf"),
            Filter = $"{Strings.T("filter.braille")}|*.brf;*.brl;*.txt|{Strings.T("filter.all")}|*.*",
        };
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

        try
        {
            var printer = _api.PrintBrfFile(dlg.FileName, FindForm());
            SetStatus(printer is null
                ? Strings.T("export.cancelled")
                : string.Format(Strings.T("export.sent"), printer),
                printer is null ? Color.Orange : Color.FromArgb(0x22, 0xC5, 0x5E));
        }
        catch (Exception ex)
        {
            SetStatus(string.Format(Strings.T("export.failed"), ex.Message), Color.FromArgb(0xEF, 0x44, 0x44));
        }
    }

    private void SetStatus(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
    }
}
