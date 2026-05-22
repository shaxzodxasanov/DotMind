using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class UploadPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;
    private readonly Label _statusLabel;
    private readonly Label _fileInfoLabel;
    private readonly Panel _dropZone;
    private string? _selectedFile;

    public UploadPage(LocalEngine api, AppStateService state)
    {
        _api = api;
        _state = state;
        Padding = new Padding(32);

        var title = new Label
        {
            Text = "Upload Document",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        // Drop zone
        _dropZone = new Panel
        {
            Dock = DockStyle.Top,
            Height = 180,
            Margin = new Padding(0, 16, 0, 16),
            AllowDrop = true,
            Cursor = Cursors.Hand,
            BackColor = Color.White,
        };
        _dropZone.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(0x6E, 0x48, 0xF0), 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            e.Graphics.DrawRectangle(pen, 4, 4, _dropZone.Width - 9, _dropZone.Height - 9);
            var text = _selectedFile is not null ? Path.GetFileName(_selectedFile) : "Drop file here, click to browse, or press Ctrl+O";
            using var font = new Font("Segoe UI", 14f);
            var sz = e.Graphics.MeasureString(text, font);
            using var brush = new SolidBrush(Color.FromArgb(0x6E, 0x48, 0xF0));
            e.Graphics.DrawString(text, font, brush, (_dropZone.Width - sz.Width) / 2, (_dropZone.Height - sz.Height) / 2);
        };
        _dropZone.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        };
        _dropZone.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                SetSelectedFile(files[0]);
        };
        _dropZone.Click += (_, _) => PickFile();
        Controls.Add(_dropZone);

        _fileInfoLabel = new Label
        {
            Text = "No file selected",
            Font = new Font("Segoe UI", 10f),
            ForeColor = Color.FromArgb(0x66, 0x66, 0x88),
            Dock = DockStyle.Top,
            Height = 28,
        };
        Controls.Add(_fileInfoLabel);

        var uploadBtn = new Button
        {
            Text = "Upload",
            Dock = DockStyle.Top,
            Height = 44,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 8, 0, 8),
        };
        uploadBtn.FlatAppearance.BorderSize = 0;
        uploadBtn.Click += async (_, _) => await UploadAsync();
        Controls.Add(uploadBtn);

        _statusLabel = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 10f),
            ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E),
            Dock = DockStyle.Top,
            Height = 32,
        };
        Controls.Add(_statusLabel);
    }

    public void PickFile()
    {
        using var dlg = new OpenFileDialog
        {
            Filter = "Documents|*.pdf;*.txt;*.md;*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tiff|All files|*.*",
            Title = "Select document to upload",
        };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            SetSelectedFile(dlg.FileName);
    }

    public void SetSelectedFile(string path)
    {
        _selectedFile = path;
        try
        {
            _fileInfoLabel.Text = $"Selected: {Path.GetFileName(path)} ({new FileInfo(path).Length / 1024} KB)";
        }
        catch
        {
            _fileInfoLabel.Text = $"Selected: {Path.GetFileName(path)}";
        }
        _dropZone.Invalidate();
    }

    private async Task UploadAsync()
    {
        if (_selectedFile is null) { _statusLabel.Text = "Please select a file first."; _statusLabel.ForeColor = Color.Orange; return; }
        _statusLabel.Text = "Uploading...";
        _statusLabel.ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0);
        try
        {
            var resp = await _api.UploadDocumentAsync(_selectedFile);
            if (resp is not null)
            {
                _statusLabel.Text = $"Uploaded: {resp.Filename} (ID: {resp.Id:N})";
                _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
                _state.ActiveDocument = new DotMind.Core.DocumentRead(resp.Id, resp.Filename, resp.MimeType, resp.SizeBytes, null, null, DateTime.UtcNow);
                _state.NotifyChanged();
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Upload failed: {ex.Message}";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }
}
