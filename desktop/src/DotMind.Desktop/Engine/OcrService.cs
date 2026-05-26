// Offline OCR. Tartibi (rasm uchun):
//   1) Tesseract (agar <exe>/tesseract/tesseract.exe topilsa) — eng aniq
//   2) Windows.Media.Ocr — Windows 10+ tilini ishlatadi (reflective)
//   3) Stub — hech qaysisi ishlamasa, demo matn qaytaradi
//
// PDF uchun: minimal text extractor (digital PDF) → bo'lmasa stub.
// Skanerlangan PDFlar uchun cloud AI'ni ishlatish tavsiya etiladi.

using System.Text;

namespace DotMind.Desktop.Engine;

public sealed record OcrResult(string Text, int Pages, string Engine);

public sealed class OcrService
{
    private readonly TesseractOcrService _tesseract = new();

    public string EngineName => _tesseract.IsAvailable
        ? "tesseract+windows-ocr+passthrough"
        : "windows-ocr+passthrough";

    public bool IsLive => true; // Always at least the passthrough path.
    public bool HasTesseract => _tesseract.IsAvailable;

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
        // 1) Tesseract — ko'p tilli, aniq. Sinxron chaqiruv asinx wrapper
        //    ichida — bu metod sinxron interfeysni ushlab turadi.
        if (_tesseract.IsAvailable)
        {
            try
            {
                var text = _tesseract.RecognizeAsync(path).GetAwaiter().GetResult();
                if (!string.IsNullOrWhiteSpace(text))
                    return new OcrResult(text, 1, _tesseract.EngineName);
            }
            catch { /* Tesseract fail — keyingisiga o'tamiz */ }
        }

        // 2) Windows.Media.Ocr — built-in, lekin til paketlari talab qiladi
        var winText = WindowsOcr.TryRecognise(path);
        if (winText is not null)
            return new OcrResult(winText, 1, "windows-ocr");

        // 3) Stub — demo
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
