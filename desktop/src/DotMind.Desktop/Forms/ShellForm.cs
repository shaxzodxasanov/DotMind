using DotMind.Desktop.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DotMind.Desktop.Forms;

public sealed class ShellForm : Form
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;

    // Layout
    private readonly Panel _sidebar;
    private readonly Panel _contentPanel;
    private readonly Label _titleLabel;
    private readonly Label _statusLabel;
    private readonly Panel _statusDot;

    // Navigation buttons
    private readonly Button[] _navButtons;
    private readonly (string Name, Type PageType)[] _pages;

    private UserControl? _currentPage;
    private int _selectedIndex = -1;

    public ShellForm(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;

        Text = "DotMind - Braille Accessibility Platform";
        Size = new Size(1200, 800);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 10f);

        _pages =
        [
            ("Dashboard", typeof(DashboardPage)),
            ("Upload", typeof(UploadPage)),
            ("Processing", typeof(OcrProcessingPage)),
            ("Braille Reader", typeof(BrailleReaderPage)),
            ("Image Describe", typeof(ImageDescribePage)),
            ("Tables", typeof(TablePage)),
            ("Audio", typeof(AudioPlayerPage)),
            ("Export", typeof(ExportPage)),
            ("Accessibility", typeof(AccessibilityPage)),
            ("Settings", typeof(SettingsPage)),
        ];

        // --- Sidebar ---
        _sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 220,
            BackColor = Color.FromArgb(0x0E, 0x0B, 0x1F), // NightDeep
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
        _navButtons = new Button[_pages.Length];
        for (int i = _pages.Length - 1; i >= 0; i--)
        {
            var idx = i;
            var btn = new Button
            {
                Text = "  " + _pages[i].Name,
                Dock = DockStyle.Top,
                Height = 40,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.FromArgb(0xCC, 0xCC, 0xDD),
                Font = new Font("Segoe UI", 10f),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 0, 0),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 2),
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(0x1E, 0x1B, 0x3F);
            btn.Click += (_, _) => NavigateTo(idx);
            navPanel.Controls.Add(btn);
            _navButtons[i] = btn;
        }
        _sidebar.Controls.Add(navPanel);
        Controls.Add(_sidebar);

        // --- Content area ---
        _contentPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE), // SurfaceLight
            Padding = new Padding(0),
        };
        Controls.Add(_contentPanel);

        // Default page
        Shown += async (_, _) =>
        {
            NavigateTo(0);
            await CheckHealthAsync();
        };

        // Keyboard nav
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9)
            {
                var idx = e.KeyCode - Keys.D1;
                if (idx < _pages.Length) NavigateTo(idx);
                e.Handled = true;
            }
        };
    }

    private void NavigateTo(int index)
    {
        if (index == _selectedIndex) return;

        // Update button styles
        if (_selectedIndex >= 0 && _selectedIndex < _navButtons.Length)
        {
            _navButtons[_selectedIndex].BackColor = Color.Transparent;
            _navButtons[_selectedIndex].ForeColor = Color.FromArgb(0xCC, 0xCC, 0xDD);
        }

        _selectedIndex = index;
        _navButtons[index].BackColor = Color.FromArgb(0x6E, 0x48, 0xF0); // BrandPurple
        _navButtons[index].ForeColor = Color.White;

        // Load page
        _currentPage?.Dispose();
        _contentPanel.Controls.Clear();

        var page = (UserControl)Program.Services.GetRequiredService(_pages[index].PageType);
        page.Dock = DockStyle.Fill;
        _contentPanel.Controls.Add(page);
        _currentPage = page;

        // Accessibility
        AccessibleName = $"DotMind - {_pages[index].Name}";
    }

    private async Task CheckHealthAsync()
    {
        try
        {
            var health = await _api.GetHealthAsync();
            _state.BackendHealth = health;
            if (health is not null)
            {
                _statusDot.BackColor = Color.FromArgb(0x22, 0xC5, 0x5E); // green
                _statusLabel.Text = "Backend online";
                _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
            }
            else
            {
                _statusDot.BackColor = Color.FromArgb(0xEF, 0x44, 0x44);
                _statusLabel.Text = "Backend offline";
                _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
            }
        }
        catch
        {
            _statusDot.BackColor = Color.FromArgb(0xEF, 0x44, 0x44);
            _statusLabel.Text = "Backend offline";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }
}
