using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class TablePage : UserControl
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;
    private readonly FlowLayoutPanel _tableCards;
    private readonly Label _statusLabel;

    public TablePage(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;
        Padding = new Padding(32);
        AutoScroll = true;

        var title = new Label
        {
            Text = "Table Detection",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        var detectBtn = new Button
        {
            Text = "Detect Tables",
            Dock = DockStyle.Top,
            Height = 44,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        detectBtn.FlatAppearance.BorderSize = 0;
        detectBtn.Click += async (_, _) => await DetectAsync();
        Controls.Add(detectBtn);

        _statusLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x66, 0x66, 0x88),
        };
        Controls.Add(_statusLabel);

        _tableCards = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 0),
        };
        Controls.Add(_tableCards);
    }

    private async Task DetectAsync()
    {
        var doc = _state.ActiveDocument;
        if (doc is null) { _statusLabel.Text = "No document selected."; return; }

        _statusLabel.Text = "Detecting tables...";
        _tableCards.Controls.Clear();

        try
        {
            var resp = await _api.DetectTablesAsync(doc.Id);
            if (resp is null || resp.Tables.Length == 0)
            {
                _statusLabel.Text = "No tables found.";
                return;
            }

            _statusLabel.Text = $"{resp.Tables.Length} table(s) found";
            for (int i = 0; i < resp.Tables.Length; i++)
            {
                var table = resp.Tables[i];
                var card = new GroupBox
                {
                    Text = $"Table {i + 1} ({table.Headers.Length} columns, {table.Rows.Length} rows)",
                    Width = _tableCards.Width - 32,
                    Height = 200,
                    Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                    Padding = new Padding(8),
                };

                var linearized = new TextBox
                {
                    Text = table.Linearized,
                    Dock = DockStyle.Top,
                    Height = 60,
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Font = new Font("Segoe UI", 9f),
                    BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE),
                };
                card.Controls.Add(linearized);

                card.Controls.Add(new Label { Text = "Braille:", Dock = DockStyle.Top, Height = 22, Font = new Font("Segoe UI", 9f, FontStyle.Bold) });

                var brailleBox = new TextBox
                {
                    Text = table.BrailleUnicode,
                    Dock = DockStyle.Fill,
                    Multiline = true,
                    ReadOnly = true,
                    Font = new Font("Segoe UI Symbol", 18f),
                    BackColor = Color.White,
                };
                card.Controls.Add(brailleBox);

                _tableCards.Controls.Add(card);
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
    }
}
