using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class AccessibilityPage : UserControl
{
    private readonly DotMindApiClient _api;
    private readonly TrackBar _fontScaleSlider;
    private readonly Label _fontScaleLabel;
    private readonly ComboBox _contrastCombo;
    private readonly TrackBar _voiceSpeedSlider;
    private readonly Label _voiceSpeedLabel;
    private readonly ComboBox _voiceNameCombo;
    private readonly ComboBox _defaultLangCombo;
    private readonly NumericUpDown _defaultGradeNum;
    private readonly Label _statusLabel;

    public AccessibilityPage(DotMindApiClient api, SpeechService speech)
    {
        _api = api;
        Padding = new Padding(32);
        AutoScroll = true;

        var title = new Label
        {
            Text = "Accessibility Settings",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Padding = new Padding(0, 8, 0, 8),
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Font scale
        table.Controls.Add(new Label { Text = "Font Scale:", TextAlign = ContentAlignment.MiddleLeft, Height = 36 }, 0, 0);
        var fontPanel = new FlowLayoutPanel { Height = 36, WrapContents = false, AutoSize = true };
        _fontScaleSlider = new TrackBar { Width = 200, Minimum = 5, Maximum = 30, Value = 10, TickFrequency = 5 };
        _fontScaleSlider.ValueChanged += (_, _) => _fontScaleLabel.Text = $"{_fontScaleSlider.Value / 10.0:0.0}x";
        fontPanel.Controls.Add(_fontScaleSlider);
        _fontScaleLabel = new Label { Text = "1.0x", Width = 40, Height = 28, TextAlign = ContentAlignment.MiddleLeft };
        fontPanel.Controls.Add(_fontScaleLabel);
        table.Controls.Add(fontPanel, 1, 0);

        // Contrast mode
        table.Controls.Add(new Label { Text = "Contrast:", TextAlign = ContentAlignment.MiddleLeft, Height = 32 }, 0, 1);
        _contrastCombo = new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
        _contrastCombo.Items.AddRange(["Normal", "High", "Dark"]);
        _contrastCombo.SelectedIndex = 0;
        table.Controls.Add(_contrastCombo, 1, 1);

        // Voice speed
        table.Controls.Add(new Label { Text = "Voice Speed:", TextAlign = ContentAlignment.MiddleLeft, Height = 36 }, 0, 2);
        var speedPanel = new FlowLayoutPanel { Height = 36, WrapContents = false, AutoSize = true };
        _voiceSpeedSlider = new TrackBar { Width = 200, Minimum = 5, Maximum = 20, Value = 10, TickFrequency = 5 };
        _voiceSpeedSlider.ValueChanged += (_, _) => _voiceSpeedLabel.Text = $"{_voiceSpeedSlider.Value / 10.0:0.0}x";
        speedPanel.Controls.Add(_voiceSpeedSlider);
        _voiceSpeedLabel = new Label { Text = "1.0x", Width = 40, Height = 28, TextAlign = ContentAlignment.MiddleLeft };
        speedPanel.Controls.Add(_voiceSpeedLabel);
        table.Controls.Add(speedPanel, 1, 2);

        // Voice name
        table.Controls.Add(new Label { Text = "Voice:", TextAlign = ContentAlignment.MiddleLeft, Height = 32 }, 0, 3);
        _voiceNameCombo = new ComboBox { Width = 250, DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (var v in speech.AvailableVoices)
            _voiceNameCombo.Items.Add(v);
        if (_voiceNameCombo.Items.Count > 0) _voiceNameCombo.SelectedIndex = 0;
        table.Controls.Add(_voiceNameCombo, 1, 3);

        // Default language
        table.Controls.Add(new Label { Text = "Default Language:", TextAlign = ContentAlignment.MiddleLeft, Height = 32 }, 0, 4);
        _defaultLangCombo = new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
        _defaultLangCombo.Items.AddRange(["uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math"]);
        _defaultLangCombo.SelectedIndex = 0;
        table.Controls.Add(_defaultLangCombo, 1, 4);

        // Default grade
        table.Controls.Add(new Label { Text = "Default Grade:", TextAlign = ContentAlignment.MiddleLeft, Height = 32 }, 0, 5);
        _defaultGradeNum = new NumericUpDown { Width = 80, Minimum = 1, Maximum = 3, Value = 1 };
        table.Controls.Add(_defaultGradeNum, 1, 5);

        Controls.Add(table);

        // Buttons
        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 50, WrapContents = false, Padding = new Padding(0, 8, 0, 8) };

        var loadBtn = new Button
        {
            Text = "Load from Server",
            Width = 150,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x5B, 0xB8, 0xF5),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0),
        };
        loadBtn.FlatAppearance.BorderSize = 0;
        loadBtn.Click += async (_, _) => await LoadAsync();
        btnPanel.Controls.Add(loadBtn);

        var saveBtn = new Button
        {
            Text = "Save to Server",
            Width = 150,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        saveBtn.FlatAppearance.BorderSize = 0;
        saveBtn.Click += async (_, _) => await SaveAsync();
        btnPanel.Controls.Add(saveBtn);

        Controls.Add(btnPanel);

        _statusLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E),
        };
        Controls.Add(_statusLabel);

        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var settings = await _api.GetSettingsAsync();
            if (settings is null) { _statusLabel.Text = "Could not load settings."; return; }

            _fontScaleSlider.Value = Math.Clamp((int)(settings.FontScale * 10), 5, 30);
            _contrastCombo.SelectedItem = settings.ContrastMode ?? "Normal";
            _voiceSpeedSlider.Value = Math.Clamp((int)(settings.VoiceSpeed * 10), 5, 20);
            if (settings.VoiceName is not null)
            {
                var idx = _voiceNameCombo.Items.IndexOf(settings.VoiceName);
                if (idx >= 0) _voiceNameCombo.SelectedIndex = idx;
            }
            _defaultLangCombo.SelectedItem = settings.DefaultLanguage ?? "uz-latn";
            _defaultGradeNum.Value = settings.DefaultGrade;
            _statusLabel.Text = "Settings loaded.";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        catch { _statusLabel.Text = "Backend unreachable."; _statusLabel.ForeColor = Color.Orange; }
    }

    private async Task SaveAsync()
    {
        try
        {
            var patch = new UserSettingsUpdate(
                VoiceSpeed: _voiceSpeedSlider.Value / 10.0,
                VoiceName: _voiceNameCombo.SelectedItem?.ToString(),
                ContrastMode: _contrastCombo.SelectedItem?.ToString(),
                FontScale: _fontScaleSlider.Value / 10.0,
                DefaultLanguage: _defaultLangCombo.SelectedItem?.ToString(),
                DefaultGrade: (int)_defaultGradeNum.Value);

            await _api.UpdateSettingsAsync(patch);
            _statusLabel.Text = "Settings saved!";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Save failed: {ex.Message}";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }
}
