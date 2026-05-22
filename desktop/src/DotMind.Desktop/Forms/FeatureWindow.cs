namespace DotMind.Desktop.Forms;

public sealed class FeatureWindow : Form
{
    public UserControl Content { get; }

    public FeatureWindow(string title, UserControl content, Size? size = null)
    {
        Content = content;
        Text = $"DotMind - {title}";
        Size = size ?? new Size(1000, 720);
        MinimumSize = new Size(560, 400);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(0xF6, 0xF4, 0xFE);
        Font = new Font("Segoe UI", 10f);
        ShowInTaskbar = true;
        KeyPreview = true;

        content.Dock = DockStyle.Fill;
        Controls.Add(content);

        AccessibleName = $"DotMind - {title}";

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
    }
}
