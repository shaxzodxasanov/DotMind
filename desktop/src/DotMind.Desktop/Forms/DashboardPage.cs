using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class DashboardPage : UserControl
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;
    private readonly ListView _docsListView;
    private readonly ListView _jobsListView;
    private readonly Label _docCountLabel;
    private readonly Label _jobCountLabel;
    private readonly Label _langCountLabel;

    public DashboardPage(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;
        AutoScroll = true;
        Padding = new Padding(24);

        // Hero banner
        var hero = new Panel
        {
            Dock = DockStyle.Top,
            Height = 100,
            Padding = new Padding(24, 20, 24, 20),
        };
        hero.Paint += (_, e) =>
        {
            using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                hero.ClientRectangle,
                Color.FromArgb(0x6E, 0x48, 0xF0),
                Color.FromArgb(0x5B, 0xB8, 0xF5),
                System.Drawing.Drawing2D.LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(brush, hero.ClientRectangle);
        };
        var heroTitle = new Label
        {
            Text = "DotMind Dashboard",
            Font = new Font("Segoe UI", 22f, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = true,
            BackColor = Color.Transparent,
            Location = new Point(24, 16),
        };
        var heroSub = new Label
        {
            Text = "AI-powered Braille accessibility platform",
            Font = new Font("Segoe UI", 11f),
            ForeColor = Color.FromArgb(0xDD, 0xDD, 0xFF),
            AutoSize = true,
            BackColor = Color.Transparent,
            Location = new Point(24, 56),
        };
        hero.Controls.AddRange([heroTitle, heroSub]);
        Controls.Add(hero);

        // Stats row
        var statsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 90,
            Padding = new Padding(16, 12, 16, 8),
            WrapContents = false,
        };
        _docCountLabel = CreateStatCard(statsPanel, "Documents", "0");
        _jobCountLabel = CreateStatCard(statsPanel, "Jobs", "0");
        _langCountLabel = CreateStatCard(statsPanel, "Languages", "5");
        Controls.Add(statsPanel);

        // Lists
        var listsPanel = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            Panel1MinSize = 100,
            Panel2MinSize = 100,
            BorderStyle = BorderStyle.None,
        };
        listsPanel.SizeChanged += (_, _) =>
        {
            if (listsPanel.Width > 400)
                try { listsPanel.SplitterDistance = listsPanel.Width / 2; } catch { }
        };

        _docsListView = CreateListView("Recent Documents", ["Filename", "Language", "Size", "Uploaded"], listsPanel.Panel1);
        _jobsListView = CreateListView("Pipeline Jobs", ["Status", "Stage", "Language", "Started"], listsPanel.Panel2);

        Controls.Add(listsPanel);

        Load += async (_, _) => await RefreshAsync();
    }

    private static Label CreateStatCard(FlowLayoutPanel parent, string title, string value)
    {
        var card = new Panel
        {
            Width = 180,
            Height = 64,
            Margin = new Padding(8, 4, 8, 4),
            BackColor = Color.White,
            BorderStyle = BorderStyle.None,
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(0xE0, 0xDD, 0xEE), 1);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        var titleLbl = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x66, 0x66, 0x88),
            Location = new Point(12, 8),
            AutoSize = true,
        };
        var valueLbl = new Label
        {
            Text = value,
            Font = new Font("Segoe UI", 20f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            Location = new Point(12, 28),
            AutoSize = true,
        };
        card.Controls.AddRange([titleLbl, valueLbl]);
        parent.Controls.Add(card);
        return valueLbl;
    }

    private static ListView CreateListView(string title, string[] columns, Panel parent)
    {
        var lbl = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 32,
            Padding = new Padding(8, 6, 0, 0),
        };
        parent.Controls.Add(lbl);

        var lv = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            Font = new Font("Segoe UI", 9f),
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
        };
        foreach (var col in columns)
            lv.Columns.Add(col, 150);
        parent.Controls.Add(lv);
        return lv;
    }

    private async Task RefreshAsync()
    {
        try
        {
            var docs = await _api.ListDocumentsAsync();
            var jobs = await _api.ListJobsAsync();

            _docCountLabel.Text = docs.Count.ToString();
            _jobCountLabel.Text = jobs.Count.ToString();

            if (_state.BackendHealth is { } h)
                _langCountLabel.Text = h.Languages.Length.ToString();

            _docsListView.Items.Clear();
            foreach (var d in docs.Take(20))
                _docsListView.Items.Add(new ListViewItem(new[] { d.Filename, d.Language ?? "-", d.SizeBytes.ToString(), d.UploadedAt.ToString("g") }));

            _jobsListView.Items.Clear();
            foreach (var j in jobs.Take(20))
                _jobsListView.Items.Add(new ListViewItem(new[] { j.Status, j.Stage, j.Language, j.StartedAt.ToString("g") }));
        }
        catch { /* backend offline */ }
    }
}
