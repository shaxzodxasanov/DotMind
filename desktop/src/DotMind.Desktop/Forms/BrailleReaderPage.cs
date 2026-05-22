using DotMind.Core;
using DotMind.Desktop.Controls;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class BrailleReaderPage : UserControl
{
    private readonly DotMindApiClient _api;
    private readonly SpeechService _speech;
    private readonly TextBox _inputBox;
    private readonly ComboBox _langCombo;
    private readonly Label _brailleLabel;
    private readonly DotMatrixPanel _dotMatrix;
    private readonly Label _infoLabel;
    private float _brailleFontSize = 36f;

    public BrailleReaderPage(DotMindApiClient api, SpeechService speech)
    {
        _api = api;
        _speech = speech;
        Padding = new Padding(32);
        AutoScroll = true;

        var title = new Label
        {
            Text = "Braille Reader",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        // Input area
        var inputPanel = new Panel { Dock = DockStyle.Top, Height = 80, Padding = new Padding(0, 8, 0, 8) };
        _inputBox = new TextBox
        {
            PlaceholderText = "Enter text to translate to Braille...",
            Font = new Font("Segoe UI", 12f),
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
        };
        inputPanel.Controls.Add(_inputBox);

        var langPanel = new Panel { Dock = DockStyle.Right, Width = 180, Padding = new Padding(8, 0, 0, 0) };
        _langCombo = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, Height = 32 };
        _langCombo.Items.AddRange(["uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math"]);
        _langCombo.SelectedIndex = 0;
        langPanel.Controls.Add(_langCombo);
        inputPanel.Controls.Add(langPanel);
        Controls.Add(inputPanel);

        // Buttons
        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 50, WrapContents = false, Padding = new Padding(0, 4, 0, 4) };

        var translateBtn = CreateButton("Translate", Color.FromArgb(0x6E, 0x48, 0xF0));
        translateBtn.Click += async (_, _) => await TranslateAsync();
        btnPanel.Controls.Add(translateBtn);

        var speakBtn = CreateButton("Speak", Color.FromArgb(0x5B, 0xB8, 0xF5));
        speakBtn.Click += (_, _) => _speech.Speak(_brailleLabel.AccessibleDescription ?? _inputBox.Text);
        btnPanel.Controls.Add(speakBtn);

        var stopBtn = CreateButton("Stop", Color.FromArgb(0xEF, 0x44, 0x44));
        stopBtn.Click += (_, _) => _speech.Stop();
        btnPanel.Controls.Add(stopBtn);

        var biggerBtn = CreateButton("A+", Color.FromArgb(0x44, 0x44, 0x66));
        biggerBtn.Click += (_, _) => { _brailleFontSize = Math.Min(72, _brailleFontSize + 4); _brailleLabel.Font = new Font("Segoe UI Symbol", _brailleFontSize); };
        btnPanel.Controls.Add(biggerBtn);

        var smallerBtn = CreateButton("A-", Color.FromArgb(0x44, 0x44, 0x66));
        smallerBtn.Click += (_, _) => { _brailleFontSize = Math.Max(16, _brailleFontSize - 4); _brailleLabel.Font = new Font("Segoe UI Symbol", _brailleFontSize); };
        btnPanel.Controls.Add(smallerBtn);

        Controls.Add(btnPanel);

        _infoLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x66, 0x66, 0x88),
        };
        Controls.Add(_infoLabel);

        // Braille output
        _brailleLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            AutoSize = true,
            MinimumSize = new Size(100, 60),
            Font = new Font("Segoe UI Symbol", _brailleFontSize),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Padding = new Padding(8),
            BackColor = Color.White,
        };
        Controls.Add(_brailleLabel);

        // Dot matrix
        _dotMatrix = new DotMatrixPanel
        {
            Dock = DockStyle.Top,
            Height = 120,
            BackColor = Color.White,
        };
        Controls.Add(_dotMatrix);

        // Ctrl+Enter shortcut
        _inputBox.KeyDown += async (_, e) =>
        {
            if (e is { Control: true, KeyCode: Keys.Enter })
            {
                await TranslateAsync();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };
    }

    private async Task TranslateAsync()
    {
        var text = _inputBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;

        try
        {
            var resp = await _api.TranslateAsync(new BrailleTranslateRequest(text, _langCombo.Text));
            if (resp is not null)
            {
                _brailleLabel.Text = resp.Unicode;
                _brailleLabel.AccessibleName = resp.Unicode;
                _brailleLabel.AccessibleDescription = text;
                _infoLabel.Text = $"Table: {resp.TableUsed} | Cells: {resp.CellCount} | BRF: {resp.Brf}";
                _dotMatrix.BrailleText = resp.Unicode;
            }
        }
        catch (Exception ex)
        {
            _infoLabel.Text = $"Error: {ex.Message}";
            _infoLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }

    private static Button CreateButton(string text, Color bgColor)
    {
        var btn = new Button
        {
            Text = text,
            Width = 90,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = bgColor,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0),
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }
}
