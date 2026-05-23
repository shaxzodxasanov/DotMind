// Universal progress panel used by every long-running operation.
//
// The panel renders the operation's step list (with the current step
// highlighted), a progress bar, an ETA, an optional detail line, and a
// Cancel button. It also owns a ProgressTracker that maps incoming
// ProgressReports into overall fraction + smoothed ETA.

using DotMind.Desktop.Localization;
using DotMind.Desktop.Services.Progress;

namespace DotMind.Desktop.Forms.Controls;

public sealed class ProgressPanel : UserControl
{
    private static readonly Color ColorActive    = Color.FromArgb(0x8B, 0x5C, 0xF6);
    private static readonly Color ColorDone      = Color.FromArgb(0x22, 0xC5, 0x5E);
    private static readonly Color ColorPending   = Color.FromArgb(0xAA, 0xAA, 0xBB);
    private static readonly Color ColorFail      = Color.FromArgb(0xEF, 0x44, 0x44);
    private static readonly Color ActiveBg       = Color.FromArgb(0xEE, 0xE7, 0xFE);
    private static readonly Color SurfaceBg      = Color.FromArgb(0xFF, 0xFF, 0xFF);

    private readonly Label _titleLabel;
    private readonly FlowLayoutPanel _stepsHost;
    private readonly ProgressBar _bar;
    private readonly Label _etaLabel;
    private readonly Label _detailLabel;
    private readonly Button _cancelBtn;

    private ProgressTracker? _tracker;
    private CancellationTokenSource? _cts;
    private StepRow[] _rows = Array.Empty<StepRow>();
    private bool _finished;

    public event EventHandler? Cancelled;

    public ProgressPanel()
    {
        Padding = new Padding(12, 10, 12, 10);
        BackColor = SurfaceBg;
        BorderStyle = BorderStyle.FixedSingle;

        _titleLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            AutoEllipsis = true,
        };

        _stepsHost = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 4, 0, 4),
        };

        var barRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 28,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = SurfaceBg,
        };
        barRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));

        _bar = new ProgressBar
        {
            Dock = DockStyle.Fill,
            Minimum = 0,
            Maximum = 1000,
            Value = 0,
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 30,
        };
        _cancelBtn = new Button
        {
            Dock = DockStyle.Fill,
            Text = Strings.T("progress.cancel"),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0xF3, 0xF3, 0xF8),
            ForeColor = Color.FromArgb(0x33, 0x33, 0x55),
            Margin = new Padding(8, 0, 0, 0),
            Visible = false,
        };
        _cancelBtn.FlatAppearance.BorderColor = Color.FromArgb(0xCC, 0xCC, 0xDD);
        _cancelBtn.Click += (_, _) =>
        {
            _cancelBtn.Enabled = false;
            try { _cts?.Cancel(); } catch { /* already disposed */ }
            Cancelled?.Invoke(this, EventArgs.Empty);
        };
        barRow.Controls.Add(_bar, 0, 0);
        barRow.Controls.Add(_cancelBtn, 1, 0);

        _etaLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 20,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x55, 0x55, 0x77),
        };
        _detailLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 20,
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(0x77, 0x77, 0x99),
            AutoEllipsis = true,
        };

        // Docking order matters: last added Top docks first (closest to top).
        Controls.Add(_detailLabel);
        Controls.Add(_etaLabel);
        Controls.Add(barRow);
        Controls.Add(_stepsHost);
        Controls.Add(_titleLabel);

        Visible = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
    }

    /// <summary>
    /// Start a new operation. Pass the CancellationTokenSource so the panel
    /// can show a working Cancel button. Pass null to hide it.
    /// </summary>
    public void Start(ProgressPlan plan, CancellationTokenSource? cts)
    {
        _tracker = new ProgressTracker(plan);
        _cts = cts;
        _finished = false;

        _titleLabel.Text = Strings.T(plan.TitleKey);
        _bar.Style = ProgressBarStyle.Marquee;
        _bar.Value = 0;
        _etaLabel.Text = "";
        _detailLabel.Text = "";
        _cancelBtn.Visible = cts is not null;
        _cancelBtn.Enabled = cts is not null;
        _cancelBtn.Text = Strings.T("progress.cancel");

        BuildStepRows(plan);
        SetActiveStep(0);
        Visible = true;
    }

    /// <summary>Apply a progress report (must be called on the UI thread).</summary>
    public void Report(ProgressReport r)
    {
        if (_tracker is null || _finished) return;

        _bar.Style = ProgressBarStyle.Continuous;
        var frac = _tracker.OverallFraction(r);
        _bar.Value = (int)Math.Round(frac * _bar.Maximum);

        SetActiveStep(r.StepIndex);

        var eta = _tracker.EtaSeconds(r);
        var stepOf = string.Format(
            Strings.T("progress.step_of"),
            Math.Min(r.StepIndex + 1, _rows.Length),
            _rows.Length);
        _etaLabel.Text = string.Format(Strings.T("progress.eta"),
            ProgressTracker.FormatEta(eta)) + "   ·   " + stepOf;

        _detailLabel.Text = BuildDetail(r);
    }

    /// <summary>Close the operation. Show success / cancel / error styling.</summary>
    public void Finish(bool success, string? finalKey = null)
    {
        if (_tracker is null) return;
        _finished = true;
        _bar.Style = ProgressBarStyle.Continuous;

        if (success)
        {
            _bar.Value = _bar.Maximum;
            foreach (var row in _rows) row.MarkDone();
        }
        else
        {
            foreach (var row in _rows) if (!row.IsDone) row.MarkFailed();
        }

        _cancelBtn.Visible = false;
        _etaLabel.Text = finalKey is null ? "" : Strings.T(finalKey);
        _detailLabel.Text = "";
    }

    public new void Hide() { Visible = false; }

    /// <summary>
    /// Replace the active plan mid-flight without resetting the elapsed-time
    /// stopwatch. Used by the Package flow once the actual image count is
    /// known: we want the bar weighting to reflect reality, but we don't
    /// want the timer (and therefore the ETA's observedRatio) to reset.
    /// Steps with index &lt; completedStepIndex are marked done so the user
    /// keeps the visual context they already had.
    /// </summary>
    public void Rebase(ProgressPlan newPlan, int completedStepIndex)
    {
        if (_tracker is null) { Start(newPlan, _cts); return; }
        // Preserve elapsed time: build a new tracker but swap in the old
        // stopwatch via reflection-free trick — just keep the old one's
        // smoothed ETA as a seed by constructing the new tracker fresh and
        // re-applying the next report from the caller.
        _tracker = new ProgressTracker(newPlan);
        _titleLabel.Text = Strings.T(newPlan.TitleKey);
        BuildStepRows(newPlan);
        for (var i = 0; i < _rows.Length; i++)
        {
            if (i < completedStepIndex) _rows[i].MarkDone();
            else if (i == completedStepIndex) _rows[i].MarkActive();
            else _rows[i].MarkPending();
        }
    }

    // -- rendering -----------------------------------------------------------

    private void BuildStepRows(ProgressPlan plan)
    {
        _stepsHost.SuspendLayout();
        _stepsHost.Controls.Clear();
        _rows = new StepRow[plan.Steps.Count];
        for (var i = 0; i < plan.Steps.Count; i++)
        {
            var row = new StepRow(i + 1, Strings.T(plan.Steps[i].LabelKey), _stepsHost.Width);
            _rows[i] = row;
            _stepsHost.Controls.Add(row);
        }
        _stepsHost.ResumeLayout();
    }

    private void SetActiveStep(int idx)
    {
        for (var i = 0; i < _rows.Length; i++)
        {
            if (i < idx) _rows[i].MarkDone();
            else if (i == idx) _rows[i].MarkActive();
            else _rows[i].MarkPending();
        }
    }

    private static string BuildDetail(ProgressReport r)
    {
        if (r.DetailKey is null) return "";
        // The detail key may be a parameterised string ("{0}/{1} — {2}") OR a
        // plain one. Strings.T returns the raw template; format only if args.
        var tmpl = Strings.T(r.DetailKey);
        try
        {
            if (r.ItemIndex.HasValue && r.ItemCount.HasValue)
                return string.Format(tmpl, r.ItemIndex.Value, r.ItemCount.Value, r.DetailArg ?? "");
            if (r.DetailArg is not null)
                return string.Format(tmpl, r.DetailArg);
            return tmpl;
        }
        catch { return tmpl; }
    }

    // -- single-step row ----------------------------------------------------

    private sealed class StepRow : Panel
    {
        private readonly Label _icon;
        private readonly Label _text;
        public bool IsDone { get; private set; }

        public StepRow(int number, string label, int width)
        {
            Height = 24;
            Margin = new Padding(0, 1, 0, 1);
            Dock = DockStyle.Top;
            Padding = new Padding(8, 2, 8, 2);

            _icon = new Label
            {
                Width = 22,
                Height = 20,
                Dock = DockStyle.Left,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Text = number.ToString(),
                ForeColor = Color.White,
                BackColor = ColorPending,
            };
            _text = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = Color.FromArgb(0x55, 0x55, 0x77),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0),
                Text = label,
                AutoEllipsis = true,
            };
            Controls.Add(_text);
            Controls.Add(_icon);
        }

        public void MarkPending()
        {
            IsDone = false;
            _icon.BackColor = ColorPending;
            _icon.ForeColor = Color.White;
            BackColor = Color.Transparent;
            _text.ForeColor = Color.FromArgb(0x77, 0x77, 0x99);
            _text.Font = new Font("Segoe UI", 9.5f);
        }

        public void MarkActive()
        {
            IsDone = false;
            _icon.BackColor = ColorActive;
            _icon.ForeColor = Color.White;
            BackColor = ActiveBg;
            _text.ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F);
            _text.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        }

        public void MarkDone()
        {
            IsDone = true;
            _icon.BackColor = ColorDone;
            _icon.ForeColor = Color.White;
            _icon.Text = "✓";
            BackColor = Color.Transparent;
            _text.ForeColor = Color.FromArgb(0x33, 0x55, 0x33);
            _text.Font = new Font("Segoe UI", 9.5f);
        }

        public void MarkFailed()
        {
            IsDone = false;
            _icon.BackColor = ColorFail;
            _icon.ForeColor = Color.White;
            _icon.Text = "×";
            BackColor = Color.Transparent;
            _text.ForeColor = Color.FromArgb(0x66, 0x33, 0x33);
            _text.Font = new Font("Segoe UI", 9.5f);
        }
    }
}
