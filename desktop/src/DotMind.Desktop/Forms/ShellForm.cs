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

        Text = "DotMind - Braille Accessibility Platform";
        Size = new Size(1200, 800);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 10f);
        KeyPreview = true;

        _entries =
        [
            new("Dashboard",      typeof(DashboardPage),       Keys.Control | Keys.D1, "Ctrl+1"),
            new("Upload",         typeof(UploadPage),          Keys.Control | Keys.U,  "Ctrl+U"),
            new("Processing",     typeof(OcrProcessingPage),   Keys.Control | Keys.R,  "Ctrl+R"),
            new("Braille Reader", typeof(BrailleReaderPage),   Keys.Control | Keys.B,  "Ctrl+B"),
            new("Image Describe", typeof(ImageDescribePage),   Keys.Control | Keys.I,  "Ctrl+I"),
            new("Tables",         typeof(TablePage),           Keys.Control | Keys.T,  "Ctrl+T"),
            new("Audio",          typeof(AudioPlayerPage),     Keys.Control | Keys.P,  "Ctrl+P"),
            new("Export",         typeof(ExportPage),          Keys.Control | Keys.E,  "Ctrl+E"),
            new("Accessibility",  typeof(AccessibilityPage),   Keys.F1,                "F1"),
            new("Settings",       typeof(SettingsPage),        Keys.Control | Keys.Oemcomma, "Ctrl+,"),
        ];

        // --- Menu strip (file dialog + view + help) ---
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
            Height = 60,
            TextAlign = ContentAlignment.MiddleCenter,
            Padding = new Padding(0, 8, 0, 0),
        };
        _sidebar.Controls.Add(_titleLabel);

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
            Text = "Checking...",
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

            // Right-aligned shortcut hint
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
        };
        Controls.Add(_contentPanel);

        Shown += async (_, _) =>
        {
            ShowDashboard();
            await CheckHealthAsync();
        };

        // Hotkeys
        KeyDown += OnShellKeyDown;
    }

    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip
        {
            BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE),
            Font = new Font("Segoe UI", 9f),
        };

        // File
        var fileMenu = new ToolStripMenuItem("&File");
        var openItem = new ToolStripMenuItem("&Open file…", null, (_, _) => OpenFileAndUpload())
        {
            ShortcutKeys = Keys.Control | Keys.O,
            ShowShortcutKeys = true,
        };
        var uploadItem = new ToolStripMenuItem("&Upload window", null, (_, _) => OpenFeature(typeof(UploadPage)))
        {
            ShortcutKeys = Keys.Control | Keys.U,
            ShowShortcutKeys = true,
        };
        var exitItem = new ToolStripMenuItem("E&xit", null, (_, _) => Close())
        {
            ShortcutKeys = Keys.Alt | Keys.F4,
            ShowShortcutKeys = false,
        };
        fileMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            openItem,
            uploadItem,
            new ToolStripSeparator(),
            exitItem,
        });
        menu.Items.Add(fileMenu);

        // View — every feature
        var viewMenu = new ToolStripMenuItem("&View");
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

        // Window
        var windowMenu = new ToolStripMenuItem("&Window");
        windowMenu.DropDownItems.Add(new ToolStripMenuItem("Close &all feature windows", null,
            (_, _) => CloseAllFeatureWindows())
        {
            ShortcutKeys = Keys.Control | Keys.W,
            ShowShortcutKeys = true,
        });
        menu.Items.Add(windowMenu);

        // Help
        var helpMenu = new ToolStripMenuItem("&Help");
        helpMenu.DropDownItems.Add(new ToolStripMenuItem("&Keyboard shortcuts…", null, (_, _) => ShowShortcutsDialog())
        {
            ShortcutKeys = Keys.F2,
            ShowShortcutKeys = true,
        });
        helpMenu.DropDownItems.Add(new ToolStripMenuItem("&About DotMind", null, (_, _) => ShowAboutDialog()));
        menu.Items.Add(helpMenu);

        return menu;
    }

    private void OnShellKeyDown(object? sender, KeyEventArgs e)
    {
        // Numeric quick-nav (Ctrl+1..9) — opens whatever the entry at that index is.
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
            _dashboard.Dock = DockStyle.Fill;
            _contentPanel.Controls.Add(_dashboard);
        }
        AccessibleName = "DotMind - Dashboard";
        Activate();
    }

    private void OpenFeature(Type pageType)
    {
        // Refocus if already open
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
            Filter = "Documents|*.pdf;*.txt;*.md;*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tiff|All files|*.*",
            Title = "Open file to upload",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        OpenFeature(typeof(UploadPage));
        if (_openWindows.TryGetValue(typeof(UploadPage), out var win) &&
            win.Content is UploadPage page)
        {
            page.SetSelectedFile(dlg.FileName);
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
            "Ctrl+O          Open file (then upload)",
            "Ctrl+W          Close all feature windows",
            "F2              This dialog",
            "",
            "Navigation:",
        };
        foreach (var e in _entries)
            lines.Add($"{e.ShortcutLabel,-15} {e.Name}");
        lines.Add("");
        lines.Add("Ctrl+1..9       Quick-nav to sidebar item N");
        lines.Add("Esc             Close current feature window");

        using var dlg = new Form
        {
            Text = "Keyboard shortcuts",
            Size = new Size(420, 460),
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
            "DotMind\nBraille Accessibility Platform\n\nLocal engine - no backend required.",
            "About DotMind",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private async Task CheckHealthAsync()
    {
        try
        {
            var health = await _api.GetHealthAsync();
            _state.BackendHealth = health;
            _statusDot.BackColor = Color.FromArgb(0x22, 0xC5, 0x5E);
            _statusLabel.Text = "Local engine ready";
            _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
        }
        catch
        {
            _statusDot.BackColor = Color.FromArgb(0xF5, 0x9E, 0x0B);
            _statusLabel.Text = "Engine degraded";
            _statusLabel.ForeColor = Color.FromArgb(0xF5, 0x9E, 0x0B);
        }
    }
}
