// Shared file-dialog filters and a small picker helper, so ShellForm,
// DashboardPage, OcrProcessingPage, ExportPage and EmbossDialog all use the
// same localized filter strings instead of duplicating them.

using DotMind.Desktop.Localization;

namespace DotMind.Desktop.Forms;

public static class FileDialogs
{
    /// <summary>Documents the app can ingest (PDF/DOCX/text/images).</summary>
    public static string DocumentFilter =>
        $"{Strings.T("filter.docs")}|*.pdf;*.docx;*.txt;*.md;*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tiff" +
        $"|{Strings.T("filter.all")}|*.*";

    /// <summary>Ready braille files for the simple "print BRF" flow.</summary>
    public static string BrailleFilter =>
        $"{Strings.T("filter.braille")}|*.brf;*.brl;*.txt|{Strings.T("filter.all")}|*.*";

    /// <summary>Emboss sources: BRF/BRL/TXT plus braille-Unicode DOCX.</summary>
    public static string EmbossSourceFilter =>
        $"{Strings.T("filter.emboss_source")}|*.brf;*.brl;*.txt;*.docx|{Strings.T("filter.all")}|*.*";

    /// <summary>Show an Open dialog and return the chosen path, or null if cancelled.</summary>
    public static string? PickOpen(IWin32Window? owner, string title, string filter)
    {
        using var dlg = new OpenFileDialog { Title = title, Filter = filter };
        return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
    }
}
