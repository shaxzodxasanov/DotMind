// Renders Unicode Braille at a large, screen-reader-discoverable size.
// Exposes both the visible Braille and a sighted "alt" string via AutomationProperties.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DotMind.Desktop.Controls;

public sealed class BrailleTextBlock : TextBlock
{
    public static readonly DependencyProperty BrailleProperty =
        DependencyProperty.Register(nameof(Braille), typeof(string), typeof(BrailleTextBlock),
            new PropertyMetadata(string.Empty, OnBrailleChanged));

    public static readonly DependencyProperty AlternativeTextProperty =
        DependencyProperty.Register(nameof(AlternativeText), typeof(string), typeof(BrailleTextBlock),
            new PropertyMetadata(string.Empty, OnAlternativeChanged));

    public string Braille
    {
        get => (string)GetValue(BrailleProperty);
        set => SetValue(BrailleProperty, value);
    }

    public string AlternativeText
    {
        get => (string)GetValue(AlternativeTextProperty);
        set => SetValue(AlternativeTextProperty, value);
    }

    public BrailleTextBlock()
    {
        FontSize = 36;
        LineHeight = 48;
        TextWrapping = TextWrapping.Wrap;
        FontFamily = new System.Windows.Media.FontFamily(
            "Segoe UI Symbol, Cambria Math, Arial Unicode MS");
        // Screen readers should announce the alt text, not the raw Braille
        // codepoints (which most TTS engines will say as "dots ...").
        AutomationProperties.SetHelpText(this, "Braille text. Use the audio controls to hear it aloud.");
    }

    private static void OnBrailleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BrailleTextBlock tb)
            tb.Text = (string)e.NewValue;
    }

    private static void OnAlternativeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BrailleTextBlock tb)
            AutomationProperties.SetName(tb, (string)e.NewValue);
    }
}
