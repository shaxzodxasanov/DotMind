// Offline OCR. Uses Windows.Media.Ocr (built into Windows 10+) when available,
// otherwise falls back to a deterministic stub so the rest of the pipeline can
// still run end-to-end against any document type.
//
// We intentionally avoid Tesseract / pdf2image since those require native deps;
// the goal is a zero-install desktop binary. PDF text extraction reads stream
// objects directly — good enough for digital PDFs; scanned PDFs fall through
// to the stub with a note for the user.

using System.Text;

namespace DotMind.Desktop.Engine;

public sealed record OcrResult(string Text, int Pages, string Engine);

public sealed class OcrService
{
    public string EngineName => "windows-ocr+passthrough";
    public bool IsLive => true; // Always at least the passthrough path.

    public OcrResult Extract(string path, string mimeType)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();

        if (mimeType == "application/pdf" || ext == ".pdf")
            return ExtractPdf(path);

        if (mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tiff" or ".tif" or ".webp")
            return ExtractImage(path);

        if (mimeType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || ext is ".txt" or ".md")
            return new OcrResult(SafeReadText(path), 1, "text-passthrough");

        try
        {
            return new OcrResult(SafeReadText(path), 1, "text-passthrough");
        }
        catch
        {
            return new OcrResult("", 0, "stub");
        }
    }

    private static string SafeReadText(string path)
    {
        try { return File.ReadAllText(path, Encoding.UTF8); }
        catch { return File.ReadAllText(path); }
    }

    private OcrResult ExtractImage(string path)
    {
        var text = WindowsOcr.TryRecognise(path);
        if (text is not null)
            return new OcrResult(text, 1, "windows-ocr");
        return Stub(path);
    }

    private OcrResult ExtractPdf(string path)
    {
        // Try minimal PDF text extraction (digital PDFs only — no native deps).
        try
        {
            var (text, pages) = MinimalPdfText.Extract(path);
            if (!string.IsNullOrWhiteSpace(text))
                return new OcrResult(text, pages, "pdf-text");
        }
        catch
        {
            // Fall through to stub
        }
        return Stub(path);
    }

    private static OcrResult Stub(string path)
    {
        var sample =
            "[OCR stub output — Windows OCR or digital text not available for this file]\n" +
            $"This is a placeholder for the document {Path.GetFileName(path)}.\n" +
            "The DotMind pipeline will still run end-to-end against this text so you " +
            "can verify the Braille engine and UI flow without an OCR engine.\n" +
            "Salom Dunyo. E=mc^2.";
        return new OcrResult(sample, 1, "stub");
    }
}
