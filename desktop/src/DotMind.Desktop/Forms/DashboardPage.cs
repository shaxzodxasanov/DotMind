// New dashboard: a single drop-zone at the top, a row of task cards below,
// then a compact "recent files" list. The user opens a file (via drag-drop,
// the drop-zone button, or Ctrl+O), then clicks one of the four cards to
// run that task. Everything that used to be scattered across pages is now
// reachable from one place.

using System.Drawing.Drawing2D;
using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class DashboardPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;

    private readonly Label _activeDocLabel;
    private readonly Label _hintLabel;
    private readonly Panel _dropZone;
    private readonly ListView _recentList;

    private Action<Type>? _navigate;

    public DashboardPage(LocalEngine api, AppStateService state)
    {
        _api = api;
        _state = state;
        AutoScroll = true;
        Padding = new Padding(24);
        BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE);

        // -- Title row -------------------------------------------------------
        var title = new Label
        {
            Text = "DotMind",
            Font = new Font("Segoe UI", 22f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 44,
        };
        Controls.Add(title);

        var subtitle = new Label
        {
            Text = "Kitobni brayl yozuviga aylantiruvchi vosita",
            Font = new Font("Segoe UI", 10f),
            ForeColor = Color.FromArgb(0x66, 0x66, 0x88),
            Dock = DockStyle.Top,
            Height = 28,
        };
        Controls.Add(subtitle);

        // -- Drop zone -------------------------------------------------------
        _dropZone = new Panel
        {
            Dock = DockStyle.Top,
            Height = 140,
            Margin = new Padding(0, 12, 0, 12),
            BackColor = Color.White,
            Cursor = Cursors.Hand,
            AllowDrop = true,
            AccessibleName = "Faylni shu yerga tashlang yoki ochish uchun bosing",
        };
        _dropZone.Paint += DrawDropZone;
        _dropZone.Click += (_, _) => OpenFileDialogAndUpload();
        _dropZone.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        };
        _dropZone.DragDrop += async (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                await UploadAsync(files[0]);
        };

        var dropIcon = new Label
        {
            Text = "📄",
            Font = new Font("Segoe UI Emoji", 28f),
            Dock = DockStyle.Top,
            Height = 50,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent,
        };
        _dropZone.Controls.Add(dropIcon);

        _hintLabel = new Label
        {
            Text = "Faylni shu yerga sudrab tashlang yoki bosing\n(PDF, DOCX, PNG, JPG)",
            Font = new Font("Segoe UI", 11f),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x66),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopCenter,
            BackColor = Color.Transparent,
        };
        _dropZone.Controls.Add(_hintLabel);
        Controls.Add(_dropZone);

        // -- Active document banner ------------------------------------------
        _activeDocLabel = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E),
            Dock = DockStyle.Top,
            Height = 28,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        Controls.Add(_activeDocLabel);

        // -- Task cards ------------------------------------------------------
        var cardsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 180,
            Padding = new Padding(0, 12, 0, 12),
            WrapContents = false,
            AutoScroll = true,
        };
        AddCard(cardsPanel, "📝", "Matn ajratib olish",
            "PDF yoki rasmdan matnni o'qib chiqarish",
            typeof(OcrProcessingPage));
        AddCard(cardsPanel, "📘", "Word'ga aylantirish",
            "Sarlavhalar, jadval, rasm bilan formatlangan DOCX",
            typeof(OcrProcessingPage));
        AddCard(cardsPanel, "⠿", "Brayl kitob to'plami",
            "Bob/bo'lim papkalari, rasm tasviri, nuqtali grafika",
            typeof(OcrProcessingPage));
        AddCard(cardsPanel, "🖨", "Brayl printerga chop etish",
            "Mavjud BRF faylni printerga yuborish",
            typeof(ExportPage));
        Controls.Add(cardsPanel);

        // -- Recent files ----------------------------------------------------
        var recentHeader = new Label
        {
            Text = "So'nggi fayllar",
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 32,
            Padding = new Padding(4, 8, 0, 0),
        };
        Controls.Add(recentHeader);

        _recentList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = false,
            Font = new Font("Segoe UI", 10f),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
            MinimumSize = new Size(0, 180),
        };
        _recentList.Columns.Add("Fayl nomi", 320);
        _recentList.Columns.Add("Hajmi", 100);
        _recentList.Columns.Add("Yuklangan", 160);
        _recentList.DoubleClick += (_, _) => OpenSelectedRecent();
        Controls.Add(_recentList);

        Load += async (_, _) => await RefreshAsync();
        _state.StateChanged += UpdateActiveDoc;
    }

    /// <summary>Wire navigation from ShellForm so the cards can switch pages.</summary>
    public void BindNavigation(Action<Type> navigate) => _navigate = navigate;

    // -- task cards ----------------------------------------------------------

    private void AddCard(FlowLayoutPanel parent, string icon, string title, string subtitle, Type targetPage)
    {
        var card = new Panel
        {
            Width = 240,
            Height = 150,
            Margin = new Padding(0, 0, 12, 0),
            BackColor = Color.White,
            Cursor = Cursors.Hand,
            Padding = new Padding(14, 12, 14, 12),
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(0xE0, 0xDD, 0xEE), 1);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        var iconLbl = new Label
        {
            Text = icon,
            Font = new Font("Segoe UI Emoji", 22f),
            ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            Dock = DockStyle.Top,
            Height = 38,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        var titleLbl = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 26,
        };
        var subLbl = new Label
        {
            Text = subtitle,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x66, 0x66, 0x88),
            Dock = DockStyle.Fill,
        };

        void Open()
        {
            if (_state.ActiveDocument is null)
            {
                MessageBox.Show(this,
                    "Avval faylni oching (yuqoridagi maydonga tashlang yoki Ctrl+O).",
                    "Fayl tanlanmagan",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            _navigate?.Invoke(targetPage);
        }

        card.Click += (_, _) => Open();
        foreach (Control c in new Control[] { iconLbl, titleLbl, subLbl })
        {
            c.Cursor = Cursors.Hand;
            c.Click += (_, _) => Open();
        }
        card.Controls.Add(subLbl);
        card.Controls.Add(titleLbl);
        card.Controls.Add(iconLbl);
        parent.Controls.Add(card);
    }

    private void DrawDropZone(object? sender, PaintEventArgs e)
    {
        var rect = _dropZone.ClientRectangle;
        using var pen = new Pen(Color.FromArgb(0x6E, 0x48, 0xF0), 2)
        {
            DashStyle = DashStyle.Dash,
        };
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawRectangle(pen, 4, 4, rect.Width - 9, rect.Height - 9);
    }

    // -- file ops ------------------------------------------------------------

    private void OpenFileDialogAndUpload()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Faylni oching",
            Filter = "Hujjatlar|*.pdf;*.docx;*.txt;*.md;*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tiff|Barchasi|*.*",
        };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            _ = UploadAsync(dlg.FileName);
    }

    private async Task UploadAsync(string path)
    {
        try
        {
            var resp = await _api.UploadDocumentAsync(path);
            if (resp is null) return;
            _state.SetActiveDocument(new DocumentRead(
                resp.Id, resp.Filename, resp.MimeType, resp.SizeBytes,
                null, null, DateTime.UtcNow));
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Faylni yuklab bo'lmadi: {ex.Message}",
                "Xato", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenSelectedRecent()
    {
        if (_recentList.SelectedItems.Count == 0) return;
        var item = _recentList.SelectedItems[0];
        if (item.Tag is DocumentRead doc)
        {
            _state.SetActiveDocument(doc);
            UpdateActiveDoc();
        }
    }

    private async Task RefreshAsync()
    {
        try
        {
            var docs = await _api.ListDocumentsAsync();
            _recentList.Items.Clear();
            foreach (var d in docs.Take(20))
            {
                var item = new ListViewItem(new[]
                {
                    d.Filename,
                    FormatSize(d.SizeBytes),
                    d.UploadedAt.ToLocalTime().ToString("g"),
                })
                {
                    Tag = d,
                };
                _recentList.Items.Add(item);
            }
            UpdateActiveDoc();
        }
        catch { /* ignore */ }
    }

    private void UpdateActiveDoc()
    {
        if (_state.ActiveDocument is { } doc)
        {
            _activeDocLabel.Text = $"  ✓  Faol fayl: {doc.Filename}";
            _activeDocLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        else
        {
            _activeDocLabel.Text = "";
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / 1024.0 / 1024.0:F1} MB";
    }
}
