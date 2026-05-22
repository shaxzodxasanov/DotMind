using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class ImageDescribePage : UserControl
{
    private readonly DotMindApiClient _api;
    private readonly SpeechService _speech;
    private readonly PictureBox _preview;
    private readonly TextBox _descriptionBox;
    private readonly Label _objectsLabel;
    private readonly Label _brailleLabel;
    private readonly Label _statusLabel;
    private string? _selectedImage;

    public ImageDescribePage(DotMindApiClient api, SpeechService speech)
    {
        _api = api;
        _speech = speech;
        Padding = new Padding(32);
        AutoScroll = true;

        var title = new Label
        {
            Text = "Image Description (AI)",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterDistance = 350,
            BorderStyle = BorderStyle.None,
        };

        // Left: image picker + preview
        var pickBtn = new Button
        {
            Text = "Pick Image",
            Dock = DockStyle.Top,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        pickBtn.FlatAppearance.BorderSize = 0;
        pickBtn.Click += (_, _) => PickImage();
        split.Panel1.Controls.Add(pickBtn);

        _preview = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(0xF0, 0xEE, 0xF8),
            BorderStyle = BorderStyle.FixedSingle,
        };
        split.Panel1.Controls.Add(_preview);

        // Right: description + objects + braille
        var rightPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12, 0, 0, 0) };

        var describeBtn = new Button
        {
            Text = "Describe Image",
            Dock = DockStyle.Top,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x5B, 0xB8, 0xF5),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        describeBtn.FlatAppearance.BorderSize = 0;
        describeBtn.Click += async (_, _) => await DescribeAsync();
        rightPanel.Controls.Add(describeBtn);

        _statusLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0),
        };
        rightPanel.Controls.Add(_statusLabel);

        rightPanel.Controls.Add(new Label { Text = "Description:", Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI", 10f, FontStyle.Bold) });

        _descriptionBox = new TextBox
        {
            Dock = DockStyle.Top,
            Height = 120,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Segoe UI", 10f),
            BackColor = Color.White,
        };
        rightPanel.Controls.Add(_descriptionBox);

        rightPanel.Controls.Add(new Label { Text = "Detected Objects:", Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI", 10f, FontStyle.Bold) });

        _objectsLabel = new Label
        {
            Text = "-",
            Dock = DockStyle.Top,
            AutoSize = true,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x66),
        };
        rightPanel.Controls.Add(_objectsLabel);

        rightPanel.Controls.Add(new Label { Text = "Braille:", Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI", 10f, FontStyle.Bold) });

        _brailleLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            AutoSize = true,
            Font = new Font("Segoe UI Symbol", 28f),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            BackColor = Color.White,
            Padding = new Padding(8),
        };
        rightPanel.Controls.Add(_brailleLabel);

        var speakBtn = new Button
        {
            Text = "Speak Description",
            Dock = DockStyle.Top,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x5B, 0xB8, 0xF5),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        speakBtn.FlatAppearance.BorderSize = 0;
        speakBtn.Click += (_, _) => _speech.Speak(_descriptionBox.Text);
        rightPanel.Controls.Add(speakBtn);

        split.Panel2.Controls.Add(rightPanel);
        Controls.Add(split);
    }

    private void PickImage()
    {
        using var dlg = new OpenFileDialog
        {
            Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.tiff|All|*.*",
            Title = "Select image",
        };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            _selectedImage = dlg.FileName;
            _preview.Image = Image.FromFile(_selectedImage);
        }
    }

    private async Task DescribeAsync()
    {
        if (_selectedImage is null) { _statusLabel.Text = "Select an image first."; return; }
        _statusLabel.Text = "Analyzing...";
        try
        {
            var resp = await _api.DescribeImageAsync(_selectedImage);
            if (resp is not null)
            {
                _descriptionBox.Text = resp.Summary + "\n\n" + resp.LongDescription;
                _objectsLabel.Text = resp.Objects.Length > 0
                    ? string.Join(", ", resp.Objects.Select(o => $"{o.Label} ({o.Confidence:P0})"))
                    : "None detected";
                _brailleLabel.Text = resp.BrailleUnicode ?? "";
                _statusLabel.Text = "Done";
                _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }
}
