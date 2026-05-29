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

    public BrailleTablePickerDialog(
        string defaultLanguage,
        int defaultGrade,
        string? extraLiblouisRoot = null)
    {
        // Curated 5 ta + <exe>/braille-tables va Sozlamalardagi Liblouis
        // papkasidan topilgan barcha jadvallar. Yagona manba —
        // LiblouisService.GetAllTables, ya'ni picker va Settings bir xil
        // ro'yxat ko'radi (drift bo'lmasligi uchun).
        _tables = LiblouisService.GetAllTables(extraLiblouisRoot).ToArray();

        Text = Strings.T("brailleDocx.picker.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(480, 200);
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

        var countLabel = new Label
        {
            Text = string.Format(Strings.T("brailleDocx.picker.count"), _tables.Length),
            AutoSize = true,
            Location = new Point(180, 22),
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = Color.FromArgb(0x77, 0x77, 0x88),
        };
        Controls.Add(countLabel);

        _combo = new ComboBox
        {
            // DropDown (yozish mumkin) + autocomplete — 450+ jadvaldan
            // kerakli birini foydalanuvchi nomini yozib topishi uchun.
            DropDownStyle = ComboBoxStyle.DropDown,
            AutoCompleteMode = AutoCompleteMode.SuggestAppend,
            AutoCompleteSource = AutoCompleteSource.ListItems,
            Width = 448,
            Location = new Point(16, 50),
            Font = new Font("Segoe UI", 10f),
            DropDownHeight = 360,
        };
        // AddRange + BeginUpdate — per-item Add 450 marta autocomplete indeksini
        // qayta quradi; bu yondashuv bittada qiladi.
        var displays = Array.ConvertAll(_tables, t => (object)t.Display);
        _combo.BeginUpdate();
        try { _combo.Items.AddRange(displays); }
        finally { _combo.EndUpdate(); }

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
            MaximumSize = new Size(448, 0),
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
            Location = new Point(246, 148),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x6D, 0x28, 0xD9),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
        };
        okBtn.FlatAppearance.BorderSize = 0;
        okBtn.Click += (_, _) => CommitSelection();
        Controls.Add(okBtn);

        var cancelBtn = new Button
        {
            Text = Strings.T("common.cancel"),
            DialogResult = DialogResult.Cancel,
            Width = 100,
            Height = 32,
            Location = new Point(364, 148),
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

    /// <summary>
    /// ComboBox tahrirlanadigan rejimda — foydalanuvchi tanlasa ham, yozsa
    /// ham `_combo.Text` qiymatga ega bo'ladi. Shu matn bo'yicha bitta
    /// FindIndex har ikkala holatni qoplaydi. Topilmasa default qiymatlar
    /// saqlanib qoladi.
    /// </summary>
    private void CommitSelection()
    {
        var idx = Array.FindIndex(
            _tables,
            t => string.Equals(t.Display, _combo.Text, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            PickedLanguage = _tables[idx].Code;
            PickedGrade = _tables[idx].Grade;
        }
    }
}
