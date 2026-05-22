using System.ComponentModel;

namespace DotMind.Desktop.Controls;

/// <summary>
/// Renders Unicode Braille (U+2800..U+28FF) as visual 2x3 dot patterns.
/// Each Braille character maps to 6 dots arranged in a 2-column, 3-row grid.
/// </summary>
public sealed class DotMatrixPanel : Panel
{
    private string _brailleText = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BrailleText
    {
        get => _brailleText;
        set { _brailleText = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CellSize { get; set; } = 32;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int DotRadius { get; set; } = 4;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color DotColor { get; set; } = Color.FromArgb(0x6E, 0x48, 0xF0);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color EmptyDotColor { get; set; } = Color.FromArgb(0xE0, 0xDD, 0xEE);

    public DotMatrixPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        using var filledBrush = new SolidBrush(DotColor);
        using var emptyBrush = new SolidBrush(EmptyDotColor);

        int x = 8, y = 8;
        var cellW = CellSize;
        var cellH = (int)(CellSize * 1.5);

        foreach (var ch in _brailleText)
        {
            if (ch == ' ' || ch == '\n')
            {
                if (ch == '\n') { x = 8; y += cellH + 4; }
                else x += cellW / 2;
                continue;
            }

            int cp = ch;
            if (cp < 0x2800 || cp > 0x28FF) { x += cellW; continue; }

            int dots = cp - 0x2800;
            // Braille dot positions: 1(0,0) 4(1,0) / 2(0,1) 5(1,1) / 3(0,2) 6(1,2)
            // Bit layout: 1=bit0, 2=bit1, 3=bit2, 4=bit3, 5=bit4, 6=bit5
            for (int col = 0; col < 2; col++)
            {
                for (int row = 0; row < 3; row++)
                {
                    int bitIndex = col * 3 + row;
                    bool filled = (dots & (1 << bitIndex)) != 0;
                    var brush = filled ? filledBrush : emptyBrush;
                    int dx = x + col * (cellW / 2) + cellW / 6;
                    int dy = y + row * (cellH / 3) + cellH / 8;
                    g.FillEllipse(brush, dx - DotRadius, dy - DotRadius, DotRadius * 2, DotRadius * 2);
                }
            }

            x += cellW;
            if (x + cellW > Width) { x = 8; y += cellH + 4; }
        }
    }
}
