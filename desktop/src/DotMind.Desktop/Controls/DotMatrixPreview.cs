// Renders a tactile-style preview of Unicode Braille: each cell drawn as a
// 2x3 dot pattern. Useful for sighted reviewers and for the "tactile preview"
// surface in the Braille Reader screen.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DotMind.Desktop.Controls;

public sealed class DotMatrixPreview : FrameworkElement
{
    public static readonly DependencyProperty BrailleProperty =
        DependencyProperty.Register(nameof(Braille), typeof(string), typeof(DotMatrixPreview),
            new FrameworkPropertyMetadata(string.Empty,
                FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CellSizeProperty =
        DependencyProperty.Register(nameof(CellSize), typeof(double), typeof(DotMatrixPreview),
            new FrameworkPropertyMetadata(28.0,
                FrameworkPropertyMetadataOptions.AffectsRender |
                FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty DotBrushProperty =
        DependencyProperty.Register(nameof(DotBrush), typeof(Brush), typeof(DotMatrixPreview),
            new FrameworkPropertyMetadata(Brushes.SlateGray,
                FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EmptyBrushProperty =
        DependencyProperty.Register(nameof(EmptyBrush), typeof(Brush), typeof(DotMatrixPreview),
            new FrameworkPropertyMetadata(Brushes.Gainsboro,
                FrameworkPropertyMetadataOptions.AffectsRender));

    public string Braille
    {
        get => (string)GetValue(BrailleProperty);
        set => SetValue(BrailleProperty, value);
    }

    public double CellSize
    {
        get => (double)GetValue(CellSizeProperty);
        set => SetValue(CellSizeProperty, value);
    }

    public Brush DotBrush
    {
        get => (Brush)GetValue(DotBrushProperty);
        set => SetValue(DotBrushProperty, value);
    }

    public Brush EmptyBrush
    {
        get => (Brush)GetValue(EmptyBrushProperty);
        set => SetValue(EmptyBrushProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = availableSize.Width;
        if (double.IsInfinity(width)) width = 800;
        var cellWidth = CellSize * 0.75;
        var cellHeight = CellSize;
        var perRow = Math.Max(1, (int)(width / cellWidth));
        var visibleCells = (Braille ?? string.Empty).Length;
        var rows = (int)Math.Ceiling(visibleCells / (double)perRow);
        return new Size(width, Math.Max(cellHeight, rows * cellHeight + 8));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var text = Braille ?? string.Empty;
        if (string.IsNullOrEmpty(text)) return;

        var cellWidth = CellSize * 0.75;
        var cellHeight = CellSize;
        var dotRadius = CellSize * 0.07;
        var spacingX = CellSize * 0.22;
        var spacingY = CellSize * 0.22;

        double x = 0, y = 4;
        foreach (var ch in text)
        {
            if (ch == '\n')
            {
                x = 0;
                y += cellHeight + 4;
                continue;
            }
            var cp = (int)ch;
            int dots = cp >= 0x2800 && cp <= 0x28FF ? cp - 0x2800 : 0;

            // Dot positions: 1=tl, 2=ml, 3=bl, 4=tr, 5=mr, 6=br, (7/8 not rendered here)
            for (int i = 0; i < 6; i++)
            {
                int col = i < 3 ? 0 : 1;
                int row = i % 3;
                double cx = x + col * (spacingX * 2 + dotRadius * 2) + dotRadius * 2;
                double cy = y + row * (spacingY * 2 + dotRadius * 2) + dotRadius * 2;
                bool on = (dots & (1 << i)) != 0;
                dc.DrawEllipse(on ? DotBrush : EmptyBrush, null, new Point(cx, cy), dotRadius, dotRadius);
            }

            x += cellWidth;
            if (x + cellWidth > ActualWidth)
            {
                x = 0;
                y += cellHeight + 4;
            }
        }
    }
}
