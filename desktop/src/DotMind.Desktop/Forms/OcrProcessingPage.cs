using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.Forms;

public sealed class OcrProcessingPage : UserControl
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;
    private readonly ComboBox _langCombo;
    private readonly NumericUpDown _gradeNum;
    private readonly CheckBox _aiCleanCheck;
    private readonly CheckBox _formulaCheck;
    private readonly CheckBox _tableCheck;
    private readonly TextBox _logBox;
    private readonly Label _statusLabel;

    public OcrProcessingPage(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;
        Padding = new Padding(32);

        var title = new Label
        {
            Text = "OCR Processing Pipeline",
            Font = new Font("Segoe UI", 18f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x0E, 0x0B, 0x1F),
            Dock = DockStyle.Top,
            Height = 48,
        };
        Controls.Add(title);

        // Options panel
        var optPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 120,
            WrapContents = true,
            Padding = new Padding(0, 8, 0, 8),
        };

        optPanel.Controls.Add(new Label { Text = "Language:", Width = 70, Height = 30, TextAlign = ContentAlignment.MiddleLeft });
        _langCombo = new ComboBox { Width = 130, DropDownStyle = ComboBoxStyle.DropDownList };
        _langCombo.Items.AddRange(["uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math"]);
        _langCombo.SelectedIndex = 0;
        optPanel.Controls.Add(_langCombo);

        optPanel.Controls.Add(new Label { Text = "  Grade:", Width = 60, Height = 30, TextAlign = ContentAlignment.MiddleLeft });
        _gradeNum = new NumericUpDown { Width = 60, Minimum = 1, Maximum = 3, Value = 1 };
        optPanel.Controls.Add(_gradeNum);

        optPanel.Controls.Add(new Label { Width = 400, Height = 1 }); // line break
        _aiCleanCheck = new CheckBox { Text = "AI Text Cleanup", Checked = true, Width = 140, Height = 28 };
        _formulaCheck = new CheckBox { Text = "Detect Formulas", Checked = true, Width = 140, Height = 28 };
        _tableCheck = new CheckBox { Text = "Detect Tables", Checked = true, Width = 140, Height = 28 };
        optPanel.Controls.AddRange([_aiCleanCheck, _formulaCheck, _tableCheck]);
        Controls.Add(optPanel);

        var runBtn = new Button
        {
            Text = "Run Pipeline",
            Dock = DockStyle.Top,
            Height = 44,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6E, 0x48, 0xF0),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        runBtn.FlatAppearance.BorderSize = 0;
        runBtn.Click += async (_, _) => await RunAsync();
        Controls.Add(runBtn);

        _statusLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font("Segoe UI", 10f),
            ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0),
        };
        Controls.Add(_statusLabel);

        _logBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(0x1E, 0x1B, 0x2F),
            ForeColor = Color.FromArgb(0x88, 0xFF, 0x88),
            Font = new Font("Consolas", 10f),
            BorderStyle = BorderStyle.None,
        };
        Controls.Add(_logBox);
    }

    private void Log(string msg) =>
        _logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");

    private async Task RunAsync()
    {
        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            _statusLabel.Text = "No document selected. Upload one first.";
            _statusLabel.ForeColor = Color.Orange;
            return;
        }

        _logBox.Clear();
        _statusLabel.Text = "Running pipeline...";
        _statusLabel.ForeColor = Color.FromArgb(0x6E, 0x48, 0xF0);
        Log($"Starting pipeline for: {doc.Filename}");
        Log($"Language: {_langCombo.Text}, Grade: {_gradeNum.Value}");

        try
        {
            var req = new PipelineRunRequest(
                _langCombo.Text,
                (int)_gradeNum.Value,
                _aiCleanCheck.Checked,
                _formulaCheck.Checked,
                _tableCheck.Checked);

            Log("Sending request to backend...");
            var job = await _api.RunPipelineAsync(doc.Id, req);
            if (job is null) { Log("ERROR: No response from backend."); return; }

            Log($"Job created: {job.Id}");
            _state.ActiveJob = job;
            _state.NotifyChanged();

            // Poll for completion
            while (job.Status is "queued" or "running")
            {
                await Task.Delay(1000);
                job = await _api.GetJobAsync(job.Id);
                if (job is null) break;
                Log($"  Stage: {job.Stage} | Status: {job.Status}");
                _state.ActiveJob = job;
            }

            if (job?.Status == "done")
            {
                Log("Pipeline completed successfully!");
                _statusLabel.Text = "Done!";
                _statusLabel.ForeColor = Color.FromArgb(0x22, 0xC5, 0x5E);
                if (job.ResultUnicode is not null)
                    Log($"Braille output ({job.ResultUnicode.Length} chars)");
            }
            else
            {
                Log($"Pipeline failed: {job?.Error ?? "unknown error"}");
                _statusLabel.Text = "Failed";
                _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
            }
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _statusLabel.Text = "Error";
            _statusLabel.ForeColor = Color.FromArgb(0xEF, 0x44, 0x44);
        }
    }
}
