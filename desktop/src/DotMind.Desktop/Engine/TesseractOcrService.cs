// Lokal OCR — tesseract.exe'ni shell orqali chaqiradi.
//
// Yondashuv: dasturni portativ tutish uchun NuGet native paketlar
// (Tesseract Wrapper + leptonica DLL'lar) o'rniga foydalanuvchining
// tesseract.exe binarini ishlatamiz. Joylashuvi: <exe>/tesseract/tesseract.exe
// (+ <exe>/tesseract/tessdata/uzb.traineddata, eng.traineddata, rus.traineddata).
//
// Foydalanuvchi bu papkani USB'ga ko'chirib istalgan kompyuterga qo'yib
// ishlata oladi — ilova bilan birga ko'chadi, qayta o'rnatish kerak emas.
//
// Agar tesseract topilmasa, IsAvailable=false bo'ladi va OcrService Cloud
// AI / Windows.Media.Ocr / stub yo'liga tushadi.

using System.Diagnostics;
using System.Text;

namespace DotMind.Desktop.Engine;

public sealed class TesseractOcrService
{
    private readonly string? _exePath;
    private readonly string? _tessdataDir;

    public TesseractOcrService()
    {
        // 1) <exe>/tesseract/tesseract.exe — portativ holat
        var baseDir = AppContext.BaseDirectory;
        var portableExe = Path.Combine(baseDir, "tesseract", "tesseract.exe");
        if (File.Exists(portableExe))
        {
            _exePath = portableExe;
            var data = Path.Combine(baseDir, "tesseract", "tessdata");
            if (Directory.Exists(data)) _tessdataDir = data;
        }
        else
        {
            // 2) PATH'da tesseract — tizim bo'yicha o'rnatilgan bo'lsa
            try
            {
                var which = new ProcessStartInfo("where", "tesseract")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using var proc = Process.Start(which);
                if (proc is not null)
                {
                    proc.WaitForExit(3000);
                    var line = proc.StandardOutput.ReadLine();
                    if (!string.IsNullOrWhiteSpace(line) && File.Exists(line)) _exePath = line.Trim();
                }
            }
            catch { /* PATH izlash xatolari — fall through */ }
        }
    }

    public bool IsAvailable => _exePath is not null;
    public string? ExePath => _exePath;
    public string? TessdataDir => _tessdataDir;

    /// <summary>
    /// Rasmni Tesseract'ga jo'natadi va matnni qaytaradi. Til kodi 3-belgili
    /// ISO 639-2 (masalan "uzb", "eng", "rus") — bir nechta tilni "+" bilan
    /// birlashtirishingiz mumkin ("uzb+rus").
    /// </summary>
    public async Task<string> RecognizeAsync(
        string imagePath,
        string language = "uzb+eng",
        CancellationToken ct = default)
    {
        if (!IsAvailable)
            throw new InvalidOperationException(
                "Tesseract o'rnatilmagan. <exe>/tesseract/tesseract.exe joylashtiring yoki tizimga o'rnating.");

        var psi = new ProcessStartInfo
        {
            FileName = _exePath!,
            RedirectStandardOutput = true,
            RedirectStandardError  = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(imagePath);
        psi.ArgumentList.Add("stdout");
        psi.ArgumentList.Add("-l");
        psi.ArgumentList.Add(language);
        if (_tessdataDir is not null)
        {
            psi.ArgumentList.Add("--tessdata-dir");
            psi.ArgumentList.Add(_tessdataDir);
        }

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("Tesseract'ni ishga tushirib bo'lmadi.");

        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        var stdout = await outTask;
        var stderr = await errTask;

        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Tesseract qaytar kod {proc.ExitCode}: {stderr.Trim()}");
        }

        return stdout.Trim();
    }

    /// <summary>UI/health'da ko'rsatish uchun qisqa nom: "tesseract" yoki "—".</summary>
    public string EngineName => _exePath is not null ? "tesseract" : "tesseract (yo'q)";
}
