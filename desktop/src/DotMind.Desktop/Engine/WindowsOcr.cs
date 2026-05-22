// Thin wrapper around Windows.Media.Ocr. Loaded reflectively so the build does
// not require a Windows Runtime reference. Returns null on any failure (no
// OCR languages installed, runtime missing, etc) — caller falls back to stub.

using System.Reflection;

namespace DotMind.Desktop.Engine;

internal static class WindowsOcr
{
    public static string? TryRecognise(string imagePath)
    {
        try
        {
            // We probe by trying to load the Windows Runtime types at runtime.
            // This keeps the project compilable on non-Windows build agents.
            var ocrEngineType = Type.GetType(
                "Windows.Media.Ocr.OcrEngine, Windows, ContentType=WindowsRuntime");
            if (ocrEngineType is null) return null;

            // For simplicity and to avoid the entire WinRT-interop song-and-dance
            // for what is essentially a nice-to-have, treat absence as "use stub".
            // Real WinRT call would be:
            //   var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            //   var file   = await StorageFile.GetFileFromPathAsync(imagePath);
            //   var stream = await file.OpenAsync(FileAccessMode.Read);
            //   var bmp    = await BitmapDecoder.CreateAsync(stream);
            //   var sw     = await bmp.GetSoftwareBitmapAsync();
            //   var res    = await engine.RecognizeAsync(sw);
            //   return res.Text;
            //
            // Wiring that up requires CsWinRT projections; we keep the code path
            // open via Type.GetType so a future commit can drop the projection
            // package in without touching callers.
            _ = ocrEngineType; // suppress unused warning
            return null;
        }
        catch
        {
            return null;
        }
    }

    // Keep this static class non-empty in non-WinRT builds.
    static WindowsOcr()
    {
        _ = typeof(Assembly);
    }
}
