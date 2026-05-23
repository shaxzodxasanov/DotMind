// P/Invoke wrapper for liblouis. Liblouis Windows builds default to
// widechar = uint16_t, so the C# `char` (UTF-16) lines up 1:1 with `widechar`.
//
// We do NOT bundle liblouis.dll in the repo. The user points us at a folder
// containing liblouis.dll and the tables/ directory via Settings → LiblouisDir.
// The first call to TryLoad() resolves the DLL from that directory; if it fails
// (missing DLL, missing tables, ABI mismatch), the higher-level LiblouisService
// transparently falls back to the pure-C# BrailleService.

using System.Runtime.InteropServices;

namespace DotMind.Desktop.Engine.Liblouis;

internal static class LiblouisNative
{
    private const string Dll = "liblouis";

    [DllImport(Dll, EntryPoint = "lou_version", CallingConvention = CallingConvention.Cdecl,
        CharSet = CharSet.Ansi)]
    private static extern IntPtr lou_version_native();

    [DllImport(Dll, EntryPoint = "lou_setDataPath", CallingConvention = CallingConvention.Cdecl,
        CharSet = CharSet.Ansi)]
    private static extern IntPtr lou_setDataPath_native(string path);

    [DllImport(Dll, EntryPoint = "lou_free", CallingConvention = CallingConvention.Cdecl)]
    private static extern void lou_free_native();

    [DllImport(Dll, EntryPoint = "lou_translateString", CallingConvention = CallingConvention.Cdecl,
        CharSet = CharSet.Unicode)]
    private static extern int lou_translateString_native(
        string tableList,
        [MarshalAs(UnmanagedType.LPWStr)] string inbuf,
        ref int inlen,
        [Out] char[] outbuf,
        ref int outlen,
        IntPtr typeform,
        IntPtr spacing,
        int mode);

    [DllImport(Dll, EntryPoint = "lou_backTranslateString", CallingConvention = CallingConvention.Cdecl,
        CharSet = CharSet.Unicode)]
    private static extern int lou_backTranslateString_native(
        string tableList,
        [MarshalAs(UnmanagedType.LPWStr)] string inbuf,
        ref int inlen,
        [Out] char[] outbuf,
        ref int outlen,
        IntPtr typeform,
        IntPtr spacing,
        int mode);

    private static bool _resolverInstalled;
    private static string? _dllDir;

    /// <summary>
    /// Configure the directory containing liblouis.dll and the tables/ folder.
    /// Subsequent native calls will resolve the DLL from this directory.
    /// </summary>
    public static void Configure(string libraryDir, string tablesDir)
    {
        _dllDir = libraryDir;
        if (!_resolverInstalled)
        {
            NativeLibrary.SetDllImportResolver(
                typeof(LiblouisNative).Assembly, ResolveDll);
            _resolverInstalled = true;
        }
        lou_setDataPath_native(tablesDir);
    }

    private static IntPtr ResolveDll(string name, System.Reflection.Assembly _, DllImportSearchPath? __)
    {
        if (name != Dll || _dllDir is null) return IntPtr.Zero;
        foreach (var candidate in new[] { "liblouis.dll", "liblouis-19.dll", "liblouis-20.dll" })
        {
            var p = Path.Combine(_dllDir, candidate);
            if (File.Exists(p) && NativeLibrary.TryLoad(p, out var handle))
                return handle;
        }
        return IntPtr.Zero;
    }

    public static string? GetVersion()
    {
        try
        {
            var ptr = lou_version_native();
            return ptr == IntPtr.Zero ? null : Marshal.PtrToStringAnsi(ptr);
        }
        catch (DllNotFoundException) { return null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    public static void Free()
    {
        try { lou_free_native(); } catch { /* ignored */ }
    }

    /// <summary>
    /// Forward translate: plain text → unicode braille (U+2800..U+28FF).
    /// </summary>
    public static string Translate(string tableList, string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var inlen = text.Length;
        // Liblouis can emit dot indicators, capital marks, number prefix, etc. —
        // worst-case growth observed in practice is ~3x. We allocate 4x + headroom.
        var outbuf = new char[(inlen * 4) + 32];
        var outlen = outbuf.Length;
        var rc = lou_translateString_native(
            tableList, text, ref inlen, outbuf, ref outlen,
            IntPtr.Zero, IntPtr.Zero, 0);
        if (rc == 0) throw new LiblouisException($"lou_translateString failed for table '{tableList}'");
        return new string(outbuf, 0, outlen);
    }

    /// <summary>
    /// Back-translate: unicode braille → plain text. Useful for round-trip QA.
    /// </summary>
    public static string BackTranslate(string tableList, string braille)
    {
        if (string.IsNullOrEmpty(braille)) return "";
        var inlen = braille.Length;
        var outbuf = new char[(inlen * 4) + 32];
        var outlen = outbuf.Length;
        var rc = lou_backTranslateString_native(
            tableList, braille, ref inlen, outbuf, ref outlen,
            IntPtr.Zero, IntPtr.Zero, 0);
        if (rc == 0) throw new LiblouisException($"lou_backTranslateString failed for table '{tableList}'");
        return new string(outbuf, 0, outlen);
    }
}

public sealed class LiblouisException : Exception
{
    public LiblouisException(string message) : base(message) { }
}
