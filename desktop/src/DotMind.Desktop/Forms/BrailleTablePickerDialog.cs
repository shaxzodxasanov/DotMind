// Modal Liblouis jadval tanlovchi — "DOCX → Brayl Unicode" tugmasi bosilganda
// chiqadi. Foydalanuvchi shu yerdan brayl tili + darajasini bir martalik
// tanlaydi. Standart tanlov — Settings → Brayl tabidagi saqlangan til/daraja
// (LocalEngine.GetSettingsAsync orqali keladi).
//
// Dialog faqat (Code, Grade) ni qaytaradi — saqlash yo'q. Foydalanuvchi har
// safar konvertatsiya boshlanganda boshqa jadval tanlay olishi mumkin.

using DotMind.Desktop.Engine.Liblouis;
using DotMind.Desktop.Localization;

namespace DotMind.Desktop.Forms;

internal sealed class BrailleTablePickerDialog : Form
{
    private readonly (string Code, int Grade, string Display)[] _tables;
    private readonly ComboBox _combo;

    public string PickedLanguage { get; private set; } = "uz-latn";
    public int PickedGrade { get; private set; } = 1;

    public BrailleTablePickerDialog(string defaultLanguage, int defaultGrade)
    {
        _tables = LiblouisService.AvailableTables.ToArray();

        Text = Strings.T("brailleDocx.picker.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(440, 160);
        BackColor = Color.White;
        Padding = new Padding(16);
        Font = new Font("Segoe UI", 9.5f);

        var label = new Label
        {
            Text = Strings.T("brailleDocx.picker.label"),
            AutoSize = true,
            Location = new Point(16, 22),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x33, 0x33, 0x55),
        };
        Controls.Add(label);

        _combo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 408,
            Location = new Point(16, 50),
            Font = new Font("Segoe UI", 10f),
        };
        foreach (var (_, _, display) in _tables) _combo.Items.Add(display);

        // Saqlangan tanlovni topib, default qilamiz; topilmasa — birinchi element.
        var defaultIdx = Array.FindIndex(
            _tables,
            t => string.Equals(t.Code, defaultLanguage, StringComparison.OrdinalIgnoreCase)
                 && t.Grade == defaultGrade);
        _combo.SelectedIndex = defaultIdx >= 0 ? defaultIdx : 0;
        Controls.Add(_combo);

        var hint = new Label
        {
            Text = Strings.T("brailleDocx.picker.hint"),
            AutoSize = true,
            MaximumSize = new Size(408, 0),
            Location = new Point(16, 84),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
            ForeColor = Color.FromArgb(0x66, 0x66, 0x88),
        };
        Controls.Add(hint);

        var okBtn = new Button
        {
            Text = Strings.T("common.ok"),
            DialogResult = DialogResult.OK,
            Width = 110,
            Height = 32,
            Location = new Point(218, 116),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6D, 0x28, 0xD9),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
        };
        okBtn.FlatAppearance.BorderSize = 0;
        okBtn.Click += (_, _) =>
        {
            var idx = _combo.SelectedIndex;
            if (idx >= 0 && idx < _tables.Length)
            {
                PickedLanguage = _tables[idx].Code;
                PickedGrade = _tables[idx].Grade;
            }
        };
        Controls.Add(okBtn);

        var cancelBtn = new Button
        {
            Text = Strings.T("common.cancel"),
            DialogResult = DialogResult.Cancel,
            Width = 100,
            Height = 32,
            Location = new Point(334, 116),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0xEE, 0xEE, 0xF2),
            ForeColor = Color.FromArgb(0x33, 0x33, 0x55),
            Font = new Font("Segoe UI", 9.5f),
        };
        cancelBtn.FlatAppearance.BorderSize = 0;
        Controls.Add(cancelBtn);

        AcceptButton = okBtn;
        CancelButton = cancelBtn;
    }
}
