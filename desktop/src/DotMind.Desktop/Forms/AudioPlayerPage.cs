using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class AudioPlayerPage : UserControl
{
    private readonly SpeechService _speech;
    private readonly TextBox _textBox;
    private readonly TrackBar _speedSlider;
    private readonly Label _speedLabel;
    private readonly ComboBox _voiceCombo;

    public AudioPlayerPage(SpeechService speech)
    {
        _speech = speech;
        Padding = new Padding(32);
        AutoScroll = true;

        var title = new Label
        {
            Text = "Audio Player (TTS)",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        // Text input
        Controls.Add(new Label { Text = "Text to speak:", Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI", 10f, FontStyle.Bold) });
        _textBox = new TextBox
        {
            Dock = DockStyle.Top,
            Height = 140,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Segoe UI", 11f),
            PlaceholderText = "Enter text here...",
        };
        Controls.Add(_textBox);

        // Voice selection
        var voicePanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 4),
        };
        voicePanel.Controls.Add(new Label { Text = "Voice:", Width = 50, Height = 28, TextAlign = ContentAlignment.MiddleLeft });
        _voiceCombo = new ComboBox { Width = 250, DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (var v in _speech.AvailableVoices)
            _voiceCombo.Items.Add(v);
        if (_voiceCombo.Items.Count > 0) _voiceCombo.SelectedIndex = 0;
        voicePanel.Controls.Add(_voiceCombo);
        Controls.Add(voicePanel);

        // Speed slider
        var speedPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 8),
        };
        speedPanel.Controls.Add(new Label { Text = "Speed:", Width = 50, Height = 28, TextAlign = ContentAlignment.MiddleLeft });
        _speedSlider = new TrackBar
        {
            Width = 250,
            Minimum = 5,
            Maximum = 20,
            Value = 10,
            TickFrequency = 5,
            SmallChange = 1,
            LargeChange = 5,
        };
        _speedSlider.ValueChanged += (_, _) => _speedLabel.Text = $"{_speedSlider.Value / 10.0:0.0}x";
        speedPanel.Controls.Add(_speedSlider);
        _speedLabel = new Label { Text = "1.0x", Width = 50, Height = 28, TextAlign = ContentAlignment.MiddleLeft };
        speedPanel.Controls.Add(_speedLabel);
        Controls.Add(speedPanel);

        // Play/Stop buttons
        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 50, WrapContents = false };

        var playBtn = new Button
        {
            Text = "Play",
            Width = 120,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x22, 0xC5, 0x5E),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0),
        };
        playBtn.FlatAppearance.BorderSize = 0;
        playBtn.Click += (_, _) => _speech.Speak(_textBox.Text, _speedSlider.Value / 10.0);
        btnPanel.Controls.Add(playBtn);

        var stopBtn = new Button
        {
            Text = "Stop",
            Width = 120,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0xEF, 0x44, 0x44),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        stopBtn.FlatAppearance.BorderSize = 0;
        stopBtn.Click += (_, _) => _speech.Stop();
        btnPanel.Controls.Add(stopBtn);

        Controls.Add(btnPanel);

        if (!_speech.IsAvailable)
        {
            Controls.Add(new Label
            {
                Text = "System.Speech not available on this machine.",
                Dock = DockStyle.Top,
                Height = 28,
                ForeColor = Color.Orange,
                Font = new Font("Segoe UI", 9f),
            });
        }
    }
}
