// Raw byte passthrough to a Windows print queue.
//
// Braille embossers in text mode consume BRF bytes (Braille ASCII + CR/LF +
// form feed) verbatim — they must NOT go through the GDI rendering path, which
// would draw glyphs as ink. We open the spooler with datatype "RAW" and stream
// the formatted BRF straight to the device via WritePrinter.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Drawing.Printing;

namespace DotMind.Desktop.Engine.Emboss;

[SupportedOSPlatform("windows")]
public static class RawPrinterHelper
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DocInfo
    {
        public string DocName;
        public string? OutputFile;
        public string DataType;
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool OpenPrinter(string src, out IntPtr hPrinter, IntPtr pd);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool StartDocPrinter(IntPtr hPrinter, int level, ref DocInfo di);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndDocPrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool StartPagePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndPagePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool WritePrinter(IntPtr hPrinter, IntPtr buf, int count, out int written);

    /// <summary>Installed Windows printer names (embossers show up here too).</summary>
    public static IReadOnlyList<string> InstalledPrinters() =>
        PrinterSettings.InstalledPrinters.Cast<string>().ToArray();

    /// <summary>Send raw bytes to a named printer queue. Throws on any spooler error.</summary>
    public static void SendBytes(string printerName, byte[] data, string docName = "DotMind BRF")
    {
        if (string.IsNullOrWhiteSpace(printerName))
            throw new ArgumentException("Printer nomi bo'sh.", nameof(printerName));

        if (!OpenPrinter(printerName, out var hPrinter, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"OpenPrinter '{printerName}' xato.");

        try
        {
            var di = new DocInfo { DocName = docName, DataType = "RAW" };
            if (!StartDocPrinter(hPrinter, 1, ref di))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "StartDocPrinter xato.");
            try
            {
                if (!StartPagePrinter(hPrinter))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "StartPagePrinter xato.");

                var ptr = Marshal.AllocHGlobal(data.Length);
                try
                {
                    Marshal.Copy(data, 0, ptr, data.Length);
                    if (!WritePrinter(hPrinter, ptr, data.Length, out var written) || written != data.Length)
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "WritePrinter xato.");
                }
                finally { Marshal.FreeHGlobal(ptr); }

                EndPagePrinter(hPrinter);
            }
            finally { EndDocPrinter(hPrinter); }
        }
        finally { ClosePrinter(hPrinter); }
    }
}
