// New dashboard: a single drop-zone at the top, a row of task cards below,
// then a compact "recent files" list. The user opens a file (via drag-drop,
// the drop-zone button, or Ctrl+O), then clicks one of the four cards to
// run that task. Everything that used to be scattered across pages is now
// reachable from one place.

using System.Drawing.Drawing2D;
using DotMind.Core;
using DotMind.Desktop.Forms.Controls;
using DotMind.Desktop.Localization;
using DotMind.Desktop.Services;
using DotMind.Desktop.Services.Progress;

namespace DotMind.Desktop.Forms;

public sealed class DashboardPage : UserControl
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;

    private readonly Label _activeDocLabel;
    private readonly Label _hintLabel;
    private readonly Panel _dropZone;
    private readonly ProgressPanel _uploadProgress;

    private Action<Type>? _navigate;
    private readonly ListView _recentList;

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
            Text = Strings.T("app.subtitle"),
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
            AccessibleName = Strings.T("dashboard.dropzone"),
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
            Text = Strings.T("dashboard.dropzone"),
            Font = new Font("Segoe UI", 11f),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x66),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopCenter,
            BackColor = Color.Transparent,
        };
        _dropZone.Controls.Add(_hintLabel);
        Controls.Add(_dropZone);

        // -- Upload progress (hidden until an upload starts) -----------------
        _uploadProgress = new ProgressPanel
        {
            Dock = DockStyle.Top,
            Margin = new Padding(0, 6, 0, 6),
        };
        Controls.Add(_uploadProgress);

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
        AddCard(cardsPanel, "📝",
            Strings.T("dashboard.card.extract.title"),
            Strings.T("dashboard.card.extract.sub"),
            typeof(OcrProcessingPage));
        AddCard(cardsPanel, "📘",
            Strings.T("dashboard.card.convert.title"),
            Strings.T("dashboard.card.convert.sub"),
            typeof(OcrProcessingPage));
        AddCard(cardsPanel, "⠿",
            Strings.T("dashboard.card.package.title"),
            Strings.T("dashboard.card.package.sub"),
            typeof(OcrProcessingPage));
        AddCard(cardsPanel, "🖨",
            Strings.T("dashboard.card.print.title"),
            Strings.T("dashboard.card.print.sub"),
            typeof(ExportPage));
        Controls.Add(cardsPanel);

        // -- So'nggi hujjatlar ro'yxati --------------------------------------
        // Eng yangidan eskigacha 10 ta. Bosilganda hujjat faollashtirib
        // OcrProcessingPage'ga o'tadi. State.json'da hammasi saqlangan, qayta
        // ishga tushirgandan keyin ham ko'rinadi.
        var recentHeader = new Label
        {
            Text = Strings.T("dashboard.recent.title"),
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 28,
            Padding = new Padding(0, 4, 0, 4),
        };
        Controls.Add(recentHeader);

        _recentList = new ListView
        {
            Dock = DockStyle.Top,
            Height = 220,
            View = View.Details,
            FullRowSelect = true,
            GridLines = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Font = new Font("Segoe UI", 9.5f),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
        };
        _recentList.Columns.Add(Strings.T("dashboard.recent.col.filename"), 320);
        _recentList.Columns.Add(Strings.T("dashboard.recent.col.type"),      120);
        _recentList.Columns.Add(Strings.T("dashboard.recent.col.size"),      100);
        _recentList.Columns.Add(Strings.T("dashboard.recent.col.uploaded"),  180);
        _recentList.DoubleClick += OnRecentDoubleClick;
        _recentList.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) OnRecentDoubleClick(this, EventArgs.Empty);
        };
        Controls.Add(_recentList);

        Load += async (_, _) => { UpdateActiveDoc(); await RefreshRecentAsync(); };
        _state.StateChanged += async () => { UpdateActiveDoc(); await RefreshRecentAsync(); };
    }

    private void OnRecentDoubleClick(object? sender, EventArgs e)
    {
        if (_recentList.SelectedItems.Count == 0) return;
        var item = _recentList.SelectedItems[0];
        if (item.Tag is not DocumentRead doc) return;
        _state.SetActiveDocument(doc);
        _navigate?.Invoke(typeof(OcrProcessingPage));
    }

    private async Task RefreshRecentAsync()
    {
        try
        {
            var docs = await _api.ListDocumentsAsync();
            _recentList.BeginUpdate();
            _recentList.Items.Clear();
            foreach (var doc in docs.Take(10))
            {
                var li = new ListViewItem(new[]
                {
                    doc.Filename,
                    PrettyMimeType(doc.MimeType),
                    PrettySize(doc.SizeBytes),
                    doc.UploadedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                })
                {
                    Tag = doc,
                };
                _recentList.Items.Add(li);
            }
            _recentList.EndUpdate();
        }
        catch { /* ro'yxat — best effort, xato bo'lsa bo'sh */ }
    }

    private static string PrettyMimeType(string mime) => mime switch
    {
        "application/pdf" => "PDF",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => "DOCX",
        _ when mime.StartsWith("image/") => mime[6..].ToUpperInvariant(),
        _ when mime.StartsWith("text/")  => "TXT",
        _ => mime,
    };

    private static string PrettySize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.##} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):0.##} GB";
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
                    Strings.T("dashboard.nofile.body"),
                    Strings.T("dashboard.nofile.title"),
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
            Title = Strings.T("dialog.openfile.title"),
            Filter = $"{Strings.T("filter.docs")}|*.pdf;*.docx;*.txt;*.md;*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tiff|{Strings.T("filter.all")}|*.*",
        };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            _ = UploadAsync(dlg.FileName);
    }

    private async Task UploadAsync(string path)
    {
        var plan = Plans.For(ProgressAction.Upload);
        var cts = new CancellationTokenSource();
        _uploadProgress.Start(plan, cts);
        EventHandler? handler = null;
        handler = (_, _) =>
        {
            _uploadProgress.Cancelled -= handler!;
            try { cts.Cancel(); } catch { /* already disposed */ }
        };
        _uploadProgress.Cancelled += handler;
        var reporter = new Progress<ProgressReport>(_uploadProgress.Report);
        try
        {
            var resp = await _api.UploadDocumentAsync(path, reporter, cts.Token);
            if (resp is null)
            {
                _uploadProgress.Finish(false, "processing.error.no_doc");
                return;
            }
            _state.SetActiveDocument(new DocumentRead(
                resp.Id, resp.Filename, resp.MimeType, resp.SizeBytes,
                null, null, DateTime.UtcNow));
            _uploadProgress.Finish(true, null);
            await RefreshRecentAsync();
            // Hide the panel after a short delay so the user notices the
            // completion tick, then it gets out of the way of the file list.
            _ = HideProgressSoonAsync();
        }
        catch (OperationCanceledException)
        {
            _uploadProgress.Finish(false, "progress.cancelled");
        }
        catch (Exception ex)
        {
            _uploadProgress.Finish(false, "processing.error.generic");
            MessageBox.Show(this, ex.Message,
                Strings.T("common.error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            cts.Dispose();
        }
    }

    private async Task HideProgressSoonAsync()
    {
        await Task.Delay(1500);
        if (!IsDisposed) _uploadProgress.Hide();
    }

    private void UpdateActiveDoc()
    {
        if (_state.ActiveDocument is { } doc)
        {
            _activeDocLabel.Text = Strings.T("dashboard.active_doc_prefix") + doc.Filename;
            _activeDocLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        else
        {
            _activeDocLabel.Text = "";
        }
    }

}
