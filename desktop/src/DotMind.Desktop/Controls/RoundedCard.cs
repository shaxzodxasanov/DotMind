// Simple rounded-card surface — same border across the whole app, takes any
// content via the ContentControl contract.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DotMind.Desktop.Controls;

public sealed class RoundedCard : ContentControl
{
    public static readonly DependencyProperty CornerRadiusProperty =
        DependencyProperty.Register(nameof(CornerRadius), typeof(CornerRadius),
            typeof(RoundedCard), new PropertyMetadata(new CornerRadius(16)));

    public static readonly DependencyProperty PaddingThicknessProperty =
        DependencyProperty.Register(nameof(PaddingThickness), typeof(Thickness),
            typeof(RoundedCard), new PropertyMetadata(new Thickness(20)));

    public static readonly DependencyProperty ElevatedProperty =
        DependencyProperty.Register(nameof(Elevated), typeof(bool),
            typeof(RoundedCard), new PropertyMetadata(true));

    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public Thickness PaddingThickness
    {
        get => (Thickness)GetValue(PaddingThicknessProperty);
        set => SetValue(PaddingThicknessProperty, value);
    }

    public bool Elevated
    {
        get => (bool)GetValue(ElevatedProperty);
        set => SetValue(ElevatedProperty, value);
    }

    static RoundedCard()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(RoundedCard),
            new FrameworkPropertyMetadata(typeof(RoundedCard)));
    }
}
