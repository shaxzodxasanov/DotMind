using DotMind.Desktop.Localization;
using DotMind.Desktop.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DotMind.Desktop.Forms;

public sealed class ShellForm : Form
{
    private readonly LocalEngine _api;
    private readonly AppStateService _state;

    // Layout
    private readonly Panel _sidebar;
    private readonly Panel _contentPanel;
    private readonly Label _titleLabel;
    private readonly Label _statusLabel;
    private readonly Panel _statusDot;
    private readonly Label _activeDocLabel;
    private readonly MenuStrip _menu;

    // Navigation
    private readonly Button[] _navButtons;
    private readonly NavEntry[] _entries;
    private readonly Dictionary<Type, FeatureWindow> _openWindows = new();

    private DashboardPage? _dashboard;

    private sealed record NavEntry(string Name, Type PageType, Keys Shortcut, string ShortcutLabel);

    public ShellForm(LocalEngine api, AppStateService state)
    {
        _api = api;
        _state = state;

        Text = Strings.T("app.title");
        Size = new Size(1200, 800);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 10f);
        KeyPreview = true;
        AllowDrop = true;

        _entries =
        [
            new(Strings.T("nav.dashboard"),  typeof(DashboardPage),     Keys.Control | Keys.D1, "Ctrl+1"),
            new(Strings.T("nav.processing"), typeof(OcrProcessingPage), Keys.Control | Keys.D2, "Ctrl+2"),
            new(Strings.T("nav.braille"),    typeof(BrailleReaderPage), Keys.Control | Keys.D3, "Ctrl+3"),
            new(Strings.T("nav.image"),      typeof(ImageDescribePage), Keys.Control | Keys.D4, "Ctrl+4"),
            new(Strings.T("nav.tables"),     typeof(TablePage),         Keys.Control | Keys.D5, "Ctrl+5"),
            new(Strings.T("nav.export"),     typeof(ExportPage),        Keys.Control | Keys.D6, "Ctrl+6"),
            new(Strings.T("nav.settings"),   typeof(SettingsPage),      Keys.Control | Keys.Oemcomma, "Ctrl+,"),
        ];

        // --- Menu strip ---
        _menu = BuildMenu();
        MainMenuStrip = _menu;
        Controls.Add(_menu);

        // --- Sidebar ---
        _sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 220,
            BackColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Padding = new Padding(0, 12, 0, 12),
        };

        _titleLabel = new Label
        {
            Text = "DotMind",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            Dock = DockStyle.Top,
            Height = 56,
            TextAlign = ContentAlignment.MiddleCenter,
            Padding = new Padding(0, 8, 0, 0),
        };
        _sidebar.Controls.Add(_titleLabel);

        // Active document indicator
        var docPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            Padding = new Padding(12, 4, 12, 4),
        };
        docPanel.Controls.Add(new Label
        {
            Text = Strings.T("nav.active_doc"),
            ForeColor = Color.FromArgb(0x77, 0x77, 0x99),
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Dock = DockStyle.Top,
            Height = 18,
            TextAlign = ContentAlignment.MiddleLeft,
        });
        _activeDocLabel = new Label
        {
            Text = Strings.T("nav.active_doc.none"),
            ForeColor = Color.FromArgb(0xDD, 0xDD, 0xEE),
            Font = new Font("Segoe UI", 9f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
        };
        docPanel.Controls.Add(_activeDocLabel);
        _sidebar.Controls.Add(docPanel);

        // Status indicator
        var statusPanel = new Panel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(16, 4, 8, 4) };
        _statusDot = new Panel
        {
            Size = new Size(10, 10),
            Location = new Point(16, 10),
            BackColor = Color.Gray,
        };
        _statusDot.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(_statusDot.BackColor);
            e.Graphics.FillEllipse(brush, 0, 0, 9, 9);
        };
        _statusLabel = new Label
        {
            Text = Strings.T("nav.status.checking"),
            ForeColor = Color.FromArgb(0x99, 0x99, 0xAA),
            Font = new Font("Segoe UI", 8f),
            Location = new Point(32, 6),
            AutoSize = true,
        };
        statusPanel.Controls.Add(_statusDot);
        statusPanel.Controls.Add(_statusLabel);
        _sidebar.Controls.Add(statusPanel);

        // Nav buttons
        var navPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8, 16, 8, 8) };
        _navButtons = new Button[_entries.Length];
        for (int i = _entries.Length - 1; i >= 0; i--)
        {
            var idx = i;
            var entry = _entries[i];
            var btn = new Button
            {
                Text = $"  {entry.Name}",
                Dock = DockStyle.Top,
                Height = 40,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.FromArgb(0xCC, 0xCC, 0xDD),
                Font = new Font("Segoe UI", 10f),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 0, 0),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 2),
                AccessibleName = $"{entry.Name} ({entry.ShortcutLabel})",
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(0x1E, 0x1B, 0x3F);

            var hint = new Label
            {
                Text = entry.ShortcutLabel,
                ForeColor = Color.FromArgb(0x77, 0x77, 0x99),
                Font = new Font("Segoe UI", 8f),
                Dock = DockStyle.Right,
                Width = 56,
                TextAlign = ContentAlignment.MiddleRight,
                Padding = new Padding(0, 0, 8, 0),
            };
            btn.Controls.Add(hint);

            btn.Click += (_, _) => NavigateTo(idx);
            navPanel.Controls.Add(btn);
            _navButtons[i] = btn;
        }
        _sidebar.Controls.Add(navPanel);
        Controls.Add(_sidebar);

        // --- Content area (Dashboard home) ---
        _contentPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE),
            Padding = new Padding(0),
            AllowDrop = true,
        };
        Controls.Add(_contentPanel);

        // Drag-drop: dropping a file anywhere on the shell acts like Ctrl+O.
        WireDragDrop(this);
        WireDragDrop(_contentPanel);

        Shown += async (_, _) =>
        {
            ShowDashboard();
            UpdateActiveDocLabel();
            await CheckHealthAsync();
        };

        _state.StateChanged += UpdateActiveDocLabel;

        KeyDown += OnShellKeyDown;
    }

    private void WireDragDrop(Control c)
    {
        c.AllowDrop = true;
        c.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        };
        c.DragDrop += async (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                await UploadFileAsync(files[0]);
        };
    }

    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip
        {
            BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE),
            Font = new Font("Segoe UI", 9f),
        };

        // Fayl
        var fileMenu = new ToolStripMenuItem(Strings.T("menu.file"));
        fileMenu.DropDownItems.Add(new ToolStripMenuItem(Strings.T("menu.file.open"), null, (_, _) => OpenFileAndUpload())
        {
            ShortcutKeys = Keys.Control | Keys.O,
            ShowShortcutKeys = true,
        });
        fileMenu.DropDownItems.Add(new ToolStripSeparator());
        fileMenu.DropDownItems.Add(new ToolStripMenuItem(Strings.T("menu.file.exit"), null, (_, _) => Close()));
        menu.Items.Add(fileMenu);

        // Ko'rinish
        var viewMenu = new ToolStripMenuItem(Strings.T("menu.view"));
        foreach (var entry in _entries)
        {
            var item = new ToolStripMenuItem(entry.Name, null, (_, _) =>
            {
                if (entry.PageType == typeof(DashboardPage)) ShowDashboard();
                else OpenFeature(entry.PageType);
            })
            {
                ShortcutKeys = entry.Shortcut,
                ShowShortcutKeys = true,
            };
            viewMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(viewMenu);

        // Oyna
        var windowMenu = new ToolStripMenuItem(Strings.T("menu.window"));
        windowMenu.DropDownItems.Add(new ToolStripMenuItem(Strings.T("menu.window.close_all"), null,
            (_, _) => CloseAllFeatureWindows())
        {
            ShortcutKeys = Keys.Control | Keys.W,
            ShowShortcutKeys = true,
        });
        menu.Items.Add(windowMenu);

        // Yordam
        var helpMenu = new ToolStripMenuItem(Strings.T("menu.help"));
        helpMenu.DropDownItems.Add(new ToolStripMenuItem(Strings.T("menu.help.shortcuts"), null, (_, _) => ShowShortcutsDialog())
        {
            ShortcutKeys = Keys.F2,
            ShowShortcutKeys = true,
        });
        helpMenu.DropDownItems.Add(new ToolStripMenuItem(Strings.T("menu.help.about"), null, (_, _) => ShowAboutDialog()));
        menu.Items.Add(helpMenu);

        return menu;
    }

    private void OnShellKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && !e.Alt && !e.Shift && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9)
        {
            var idx = e.KeyCode - Keys.D1;
            if (idx < _entries.Length)
            {
                NavigateTo(idx);
                e.Handled = true;
            }
        }
    }

    private void NavigateTo(int index)
    {
        var entry = _entries[index];
        HighlightNav(index);
        if (entry.PageType == typeof(DashboardPage))
            ShowDashboard();
        else
            OpenFeature(entry.PageType);
    }

    private void HighlightNav(int index)
    {
        for (int i = 0; i < _navButtons.Length; i++)
        {
            if (i == index)
            {
                _navButtons[i].BackColor = Color.FromArgb(0x6E, 0x48, 0xF0);
                _navButtons[i].ForeColor = Color.White;
            }
            else
            {
                _navButtons[i].BackColor = Color.Transparent;
                _navButtons[i].ForeColor = Color.FromArgb(0xCC, 0xCC, 0xDD);
            }
        }
    }

    private void ShowDashboard()
    {
        if (_dashboard is null)
        {
            _dashboard = Program.Services.GetRequiredService<DashboardPage>();
            _dashboard.BindNavigation(OpenFeature);
            _dashboard.Dock = DockStyle.Fill;
            _contentPanel.Controls.Add(_dashboard);
        }
        AccessibleName = "DotMind — Bosh sahifa";
        Activate();
    }

    private void OpenFeature(Type pageType)
    {
        if (_openWindows.TryGetValue(pageType, out var existing) && !existing.IsDisposed)
        {
            if (existing.WindowState == FormWindowState.Minimized)
                existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            existing.BringToFront();
            return;
        }

        var entry = _entries.FirstOrDefault(e => e.PageType == pageType);
        var title = entry?.Name ?? pageType.Name;

        var content = (UserControl)Program.Services.GetRequiredService(pageType);
        var window = new FeatureWindow(title, content, SuggestSizeFor(pageType))
        {
            Owner = this,
        };
        window.FormClosed += (_, _) => _openWindows.Remove(pageType);
        _openWindows[pageType] = window;
        window.Show(this);
    }

    private static Size SuggestSizeFor(Type pageType)
    {
        if (pageType == typeof(ImageDescribePage)) return new Size(1100, 720);
        if (pageType == typeof(OcrProcessingPage)) return new Size(900, 700);
        if (pageType == typeof(BrailleReaderPage)) return new Size(960, 680);
        if (pageType == typeof(TablePage)) return new Size(900, 700);
        if (pageType == typeof(SettingsPage)) return new Size(820, 640);
        if (pageType == typeof(AccessibilityPage)) return new Size(720, 620);
        if (pageType == typeof(ExportPage)) return new Size(640, 560);
        if (pageType == typeof(AudioPlayerPage)) return new Size(720, 560);
        return new Size(820, 640);
    }

    private void OpenFileAndUpload()
    {
        using var dlg = new OpenFileDialog
        {
            Filter = $"{Strings.T("filter.docs")}|*.pdf;*.docx;*.txt;*.md;*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tiff|{Strings.T("filter.all")}|*.*",
            Title = Strings.T("dialog.openfile.title"),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _ = UploadFileAsync(dlg.FileName);
    }

    private async Task UploadFileAsync(string path)
    {
        SetStatus($"Yuklanmoqda: {Path.GetFileName(path)}…", Color.FromArgb(0x6E, 0x48, 0xF0));
        try
        {
            var resp = await _api.UploadDocumentAsync(path);
            if (resp is null)
            {
                SetStatus("Yuklab bo'lmadi", Color.FromArgb(0xEF, 0x44, 0x44));
                return;
            }

            var doc = new DotMind.Core.DocumentRead(
                resp.Id, resp.Filename, resp.MimeType, resp.SizeBytes,
                null, null, DateTime.UtcNow);
            _state.SetActiveDocument(doc);
            SetStatus($"Yuklandi: {resp.Filename}", Color.FromArgb(0x22, 0xC5, 0x5E));
        }
        catch (Exception ex)
        {
            SetStatus($"Xato: {ex.Message}", Color.FromArgb(0xEF, 0x44, 0x44));
        }
    }

    private void SetStatus(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
        _statusDot.BackColor = color;
        _statusDot.Invalidate();
    }

    private void UpdateActiveDocLabel()
    {
        if (_state.ActiveDocument is { } doc)
        {
            _activeDocLabel.Text = doc.Filename;
            _activeDocLabel.ForeColor = Color.FromArgb(0xFF, 0xFF, 0xFF);
        }
        else
        {
            _activeDocLabel.Text = Strings.T("nav.active_doc.none");
            _activeDocLabel.ForeColor = Color.FromArgb(0xDD, 0xDD, 0xEE);
        }
    }

    private void CloseAllFeatureWindows()
    {
        foreach (var win in _openWindows.Values.ToArray())
        {
            try { win.Close(); } catch { /* ignore */ }
        }
        _openWindows.Clear();
    }

    private void ShowShortcutsDialog()
    {
        var lines = new List<string>
        {
            "Ctrl+O          Faylni ochish",
            "Ctrl+W          Barcha qo'shimcha oynalarni yopish",
            "F2              Ushbu oyna",
            "",
            "Navigatsiya:",
        };
        foreach (var e in _entries)
            lines.Add($"{e.ShortcutLabel,-15} {e.Name}");
        lines.Add("");
        lines.Add("Ctrl+1..6       Tezkor o'tish");
        lines.Add("Esc             Joriy oynani yopish");
        lines.Add("");
        lines.Add("Faylni oynaga sudrab tashlasangiz ham yuklanadi.");

        using var dlg = new Form
        {
            Text = "Tugmalar yorlig'i",
            Size = new Size(420, 480),
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            Font = new Font("Segoe UI", 10f),
        };
        var box = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 10f),
            Text = string.Join(Environment.NewLine, lines),
            BorderStyle = BorderStyle.None,
        };
        dlg.Controls.Add(box);
        dlg.ShowDialog(this);
    }

    private void ShowAboutDialog()
    {
        MessageBox.Show(this,
            Strings.T("app.about.body"),
            Strings.T("app.about.title"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private async Task CheckHealthAsync()
    {
        try
        {
            var health = await _api.GetHealthAsync();
            _state.BackendHealth = health;
            SetStatus(Strings.T("nav.status.ready"), Color.FromArgb(0x22, 0xC5, 0x5E));
        }
        catch
        {
            SetStatus(Strings.T("nav.status.degraded"), Color.FromArgb(0xF5, 0x9E, 0x0B));
        }
    }
}
