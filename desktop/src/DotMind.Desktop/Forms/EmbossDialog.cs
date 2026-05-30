// Emboss dialog: pick a braille source, choose embosser model + page layout
// (A4/A3 double-sided or booklet), page range and copies, then either stream
// raw BRF to the printer queue or save the formatted .brf file.
//
// All inputs carry an AccessibleName so screen readers (NVDA) announce them.
// The heavy work (load → format → send/save) runs off the UI thread; the
// buttons disable and a status line reports the outcome.

using System.Runtime.Versioning;
using DotMind.Desktop.Engine.Emboss;
using DotMind.Desktop.Localization;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

[SupportedOSPlatform("windows")]
public sealed class EmbossDialog : Form
{
    private static readonly EmbossFormat[] Formats =
        { EmbossFormat.A4Duplex, EmbossFormat.A3Duplex, EmbossFormat.Booklet, EmbossFormat.A4Simplex };

    private readonly LocalEngine _api;
    private readonly string? _documentTitle;
    private string? _sourcePath;

    private readonly TextBox _sourceBox;
    private readonly ComboBox _modelCombo;
    private readonly ComboBox _printerCombo;
    private readonly ComboBox _formatCombo;
    private readonly NumericUpDown _cells, _lines, _top, _bottom, _binding, _gutter, _sheets, _copies;
    private readonly TextBox _pagesBox;
    private readonly Label _hintLabel;
    private readonly CheckBox _interpoint, _banner, _pageNumbers;
    private readonly Button _embossBtn, _saveBtn;
    private readonly Label _statusLabel;

    public EmbossDialog(LocalEngine api, string? initialPath = null, string? documentTitle = null)
    {
        _api = api;
        _documentTitle = documentTitle;
        _sourcePath = initialPath;

        Text = Strings.T("emboss.title");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(560, 640);
        BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE);
        AccessibleName = Strings.T("emboss.title");

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(18),
            AutoSize = false,
            AutoScroll = true,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Source row: text + browse button.
        _sourceBox = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Text = initialPath ?? "" };
        _sourceBox.AccessibleName = Strings.T("emboss.source");
        var browse = new Button { Text = Strings.T("emboss.browse"), AutoSize = true };
        browse.Click += (_, _) => OnBrowse();
        var sourcePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        sourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        sourcePanel.Controls.Add(_sourceBox, 0, 0);
        sourcePanel.Controls.Add(browse, 1, 0);
        AddRow(table, Strings.T("emboss.source"), sourcePanel);

        _modelCombo = MakeCombo(Strings.T("emboss.model"));
        foreach (var m in EmbosserModels.All) _modelCombo.Items.Add(m.DisplayName);
        _modelCombo.SelectedIndex = 0;
        _modelCombo.SelectedIndexChanged += (_, _) => SeedFromModel();
        AddRow(table, Strings.T("emboss.model"), _modelCombo);

        _printerCombo = MakeCombo(Strings.T("emboss.printer"));
        foreach (var p in LocalEngine.InstalledPrinters()) _printerCombo.Items.Add(p);
        if (_printerCombo.Items.Count > 0) _printerCombo.SelectedIndex = 0;
        AddRow(table, Strings.T("emboss.printer"), _printerCombo);

        _formatCombo = MakeCombo(Strings.T("emboss.format"));
        _formatCombo.Items.AddRange(new object[]
        {
            Strings.T("emboss.format.a4duplex"), Strings.T("emboss.format.a3duplex"),
            Strings.T("emboss.format.booklet"),  Strings.T("emboss.format.a4simplex"),
        });
        _formatCombo.SelectedIndex = 0;
        _formatCombo.SelectedIndexChanged += (_, _) => { UpdateFormatEnablement(); UpdateHint(); };
        AddRow(table, Strings.T("emboss.format"), _formatCombo);

        _cells   = MakeNum(Strings.T("emboss.cells"), 1, 100, 40);
        AddRow(table, Strings.T("emboss.cells"), _cells);
        _lines   = MakeNum(Strings.T("emboss.lines"), 1, 100, 28);
        AddRow(table, Strings.T("emboss.lines"), _lines);
        _top     = MakeNum(Strings.T("emboss.topmargin"), 0, 20, 0);
        AddRow(table, Strings.T("emboss.topmargin"), _top);
        _bottom  = MakeNum(Strings.T("emboss.bottommargin"), 0, 20, 0);
        AddRow(table, Strings.T("emboss.bottommargin"), _bottom);
        _binding = MakeNum(Strings.T("emboss.binding"), 0, 20, 0);
        AddRow(table, Strings.T("emboss.binding"), _binding);
        _gutter  = MakeNum(Strings.T("emboss.gutter"), 0, 20, 4);
        AddRow(table, Strings.T("emboss.gutter"), _gutter);
        _sheets  = MakeNum(Strings.T("emboss.sheets"), 1, 3, 2);
        AddRow(table, Strings.T("emboss.sheets"), _sheets);

        _pagesBox = new TextBox { Dock = DockStyle.Fill };
        _pagesBox.AccessibleName = Strings.T("emboss.pages");
        _pagesBox.PlaceholderText = Strings.T("emboss.pages.hint");
        _pagesBox.TextChanged += (_, _) => UpdateHint();
        AddRow(table, Strings.T("emboss.pages"), _pagesBox);

        _copies = MakeNum(Strings.T("emboss.copies"), 1, 500, 1);
        AddRow(table, Strings.T("emboss.copies"), _copies);

        _interpoint  = MakeCheck(Strings.T("emboss.interpoint"), true);
        AddRow(table, "", _interpoint);
        _banner      = MakeCheck(Strings.T("emboss.banner"), false);
        AddRow(table, "", _banner);
        _pageNumbers = MakeCheck(Strings.T("emboss.pagenumbers"), false);
        AddRow(table, "", _pageNumbers);

        _hintLabel = new Label
        {
            Dock = DockStyle.Fill, AutoSize = true, ForeColor = Color.FromArgb(0xB4, 0x54, 0x09),
            Text = "", Visible = false,
        };
        AddRow(table, "", _hintLabel);

        Controls.Add(table);

        // Bottom button bar + status.
        _statusLabel = new Label
        {
            Dock = DockStyle.Bottom, Height = 26, Padding = new Padding(18, 2, 18, 2),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x66),
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft,
            Height = 52, Padding = new Padding(12, 8, 12, 8),
        };
        var cancel = new Button { Text = Strings.T("common.cancel"), DialogResult = DialogResult.Cancel, AutoSize = true };
        _saveBtn = new Button { Text = Strings.T("emboss.btn.save"), AutoSize = true };
        _embossBtn = new Button
        {
            Text = Strings.T("emboss.btn.emboss"), AutoSize = true,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0), ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
        };
        _embossBtn.FlatAppearance.BorderSize = 0;
        _embossBtn.Click += async (_, _) => await RunAsync(save: false);
        _saveBtn.Click += async (_, _) => await RunAsync(save: true);
        buttons.Controls.AddRange(new Control[] { _embossBtn, _saveBtn, cancel });
        Controls.Add(buttons);
        Controls.Add(_statusLabel);

        CancelButton = cancel;
        SeedFromModel();
        UpdateFormatEnablement();
    }

    // -- UI construction helpers --------------------------------------------

    private static ComboBox MakeCombo(string name)
    {
        var c = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        c.AccessibleName = name;
        return c;
    }

    private static NumericUpDown MakeNum(string name, int min, int max, int value)
    {
        var n = new NumericUpDown { Minimum = min, Maximum = max, Value = value, Dock = DockStyle.Left, Width = 90 };
        n.AccessibleName = name;
        return n;
    }

    private static CheckBox MakeCheck(string text, bool value)
    {
        var c = new CheckBox { Text = text, Checked = value, AutoSize = true };
        c.AccessibleName = text;
        return c;
    }

    private static void AddRow(TableLayoutPanel table, string label, Control control)
    {
        var row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (!string.IsNullOrEmpty(label))
        {
            table.Controls.Add(new Label
            {
                Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoSize = false,
                Margin = new Padding(0, 4, 8, 4),
            }, 0, row);
            table.Controls.Add(control, 1, row);
        }
        else
        {
            table.Controls.Add(control, 1, row);
        }
    }

    // -- behaviour -----------------------------------------------------------

    private void OnBrowse()
    {
        var path = FileDialogs.PickOpen(this, Strings.T("emboss.source"), FileDialogs.EmbossSourceFilter);
        if (path is null) return;
        _sourcePath = path;
        _sourceBox.Text = path;
    }

    private void SeedFromModel()
    {
        var model = EmbosserModels.ById(EmbosserModels.All[Math.Max(0, _modelCombo.SelectedIndex)].Id);
        _cells.Value = Math.Min(_cells.Maximum, model.DefaultCellsPerLine);
        _lines.Value = Math.Min(_lines.Maximum, model.DefaultLinesPerPage);
        _interpoint.Checked = model.Interpoint;
    }

    private EmbossFormat SelectedFormat() => Formats[Math.Max(0, _formatCombo.SelectedIndex)];

    private void UpdateFormatEnablement()
    {
        _sheets.Enabled = SelectedFormat() == EmbossFormat.Booklet;
    }

    private void UpdateHint()
    {
        var duplex = SelectedFormat() is EmbossFormat.A4Duplex or EmbossFormat.A3Duplex or EmbossFormat.Booklet;
        bool show;
        try { show = duplex && PageRange.NeedsInterpointHint(PageRange.Parse(_pagesBox.Text)); }
        catch (FormatException) { show = false; }
        _hintLabel.Text = show ? Strings.T("emboss.hint.interpoint") : "";
        _hintLabel.Visible = show;
    }

    private EmbossOptions BuildOptions() => new(
        Format: SelectedFormat(),
        Copies: (int)_copies.Value,
        CellsPerLine: (int)_cells.Value,
        LinesPerPage: (int)_lines.Value,
        TopMargin: (int)_top.Value,
        BottomMargin: (int)_bottom.Value,
        BindingMargin: (int)_binding.Value,
        CenterGutter: (int)_gutter.Value,
        SheetsPerSignature: (int)_sheets.Value,
        Interpoint: _interpoint.Checked,
        BannerPage: _banner.Checked,
        PrintPageNumbers: _pageNumbers.Checked,
        Pages: PageRange.Parse(_pagesBox.Text));

    private async Task RunAsync(bool save)
    {
        if (string.IsNullOrWhiteSpace(_sourcePath) || !File.Exists(_sourcePath))
        {
            SetStatus(Strings.T("emboss.error.no_source"), error: true);
            return;
        }
        if (!save && _printerCombo.SelectedItem is null)
        {
            SetStatus(Strings.T("emboss.error.no_printer"), error: true);
            return;
        }

        EmbossOptions opts;
        try { opts = BuildOptions(); }
        catch (FormatException ex) { SetStatus(string.Format(Strings.T("emboss.status.failed"), ex.Message), error: true); return; }

        var path = _sourcePath!;
        var printer = _printerCombo.SelectedItem as string ?? "";
        SetBusy(true);
        SetStatus(Strings.T("emboss.status.working"), error: false);

        try
        {
            var src = await Task.Run(() => _api.LoadEmbossSource(path));
            var bytes = await Task.Run(() => _api.FormatEmboss(src.Brf, opts, _documentTitle ?? src.Title));

            if (save)
            {
                using var dlg = new SaveFileDialog
                {
                    Title = Strings.T("emboss.save.title"),
                    Filter = FileDialogs.BrailleFilter,
                    FileName = Path.GetFileNameWithoutExtension(path) + ".brf",
                };
                if (dlg.ShowDialog(this) != DialogResult.OK) { SetStatus("", error: false); return; }
                var outPath = dlg.FileName;
                await Task.Run(() => _api.SaveEmbossBrf(outPath, bytes));
                SetStatus(string.Format(Strings.T("emboss.status.saved"), outPath), error: false);
            }
            else
            {
                await Task.Run(() => _api.EmbossRaw(printer, bytes));
                SetStatus(string.Format(Strings.T("emboss.status.sent"), printer), error: false);
            }
        }
        catch (EmbossSourceException ex)
        {
            MessageBox.Show(this, Strings.T(ex.MessageKey), Strings.T("emboss.title"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            SetStatus("", error: false);
        }
        catch (Exception ex)
        {
            SetStatus(string.Format(Strings.T("emboss.status.failed"), ex.Message), error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _embossBtn.Enabled = !busy;
        _saveBtn.Enabled = !busy;
        UseWaitCursor = busy;
    }

    private void SetStatus(string text, bool error)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = error
            ? Color.FromArgb(0xEF, 0x44, 0x44)
            : Color.FromArgb(0x22, 0xC5, 0x5E);
    }
}
