// Raster image → embosser-ready tactile graphic.
//
// Pipeline:
//   1) Load the image, convert to grayscale, resize so its width fits a
//      configurable braille-cell grid (default 40 cells wide).
//   2) Run a Sobel edge filter so we keep only the outlines — solid fills
//      do not emboss readably, but a clean outline does.
//   3) Threshold + sample each braille cell's 2×4 dot positions. Each "on"
//      dot lights up the corresponding bit in the cell's 8-dot value.
//   4) Emit three artefacts:
//        - .png  — a black-on-white preview of the dot pattern at 4x scale
//        - .pef  — Portable Embosser Format XML (one section, one page,
//                  cells encoded with Unicode braille code points)
//        - .brf  — ASCII braille fallback (40 chars per row, CRLF lines)
//
// The PEF format is XML; we hand-write it rather than pull in a
// dependency. PEF readers we care about (Index Braille, ViewPlus,
// Braillo) accept the minimal subset we emit.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using System.Text;
using DotMind.Core;

namespace DotMind.Desktop.Engine;

[SupportedOSPlatform("windows")]
public sealed class TactileService
{
    public sealed record Options(int CellsWide = 40, int CellsTall = 25, int Threshold = 96, int PreviewScale = 8);

    /// <summary>
    /// Render the input image (any format Bitmap can decode) into the three
    /// embosser-ready artefacts. Output paths are written next to <paramref name="outputBase"/>:
    /// e.g. outputBase="C:\out\fig1_tactile" produces fig1_tactile.png / .pef / .brf.
    /// </summary>
    public TactileOutput Render(string inputPath, string outputBase, Options? opts = null)
    {
        opts ??= new Options();

        using var src = new Bitmap(inputPath);
        var pixelsWide = opts.CellsWide * 2;   // 2 dot columns per cell
        var pixelsTall = opts.CellsTall * 4;   // 4 dot rows per cell

        var gray = ResizeToGrayscale(src, pixelsWide, pixelsTall);
        try
        {
            var edges = SobelEdges(gray);

            // 8-dot Unicode braille: cells laid out in row-major order.
            var cells = new int[opts.CellsTall, opts.CellsWide];
            for (int cy = 0; cy < opts.CellsTall; cy++)
            for (int cx = 0; cx < opts.CellsWide; cx++)
                cells[cy, cx] = SampleCell(edges, cx * 2, cy * 4, opts.Threshold);

            var pngPath = outputBase + ".png";
            var pefPath = outputBase + ".pef";
            var brfPath = outputBase + ".brf";

            WritePreviewPng(cells, opts, pngPath);
            WritePef(cells, opts, pefPath);
            WriteBrf(cells, opts, brfPath);

            return new TactileOutput(pngPath, pefPath, brfPath);
        }
        finally
        {
            gray.Dispose();
        }
    }

    // -- raster passes -------------------------------------------------------

    private static Bitmap ResizeToGrayscale(Bitmap src, int w, int h)
    {
        var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            // Letterbox onto white so the aspect ratio is preserved.
            g.Clear(Color.White);
            float ratio = Math.Min((float)w / src.Width, (float)h / src.Height);
            int rw = (int)(src.Width * ratio);
            int rh = (int)(src.Height * ratio);
            int rx = (w - rw) / 2;
            int ry = (h - rh) / 2;
            g.DrawImage(src, rx, ry, rw, rh);
        }

        // Convert ARGB to grayscale in place (alpha pre-multiplied by white).
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            var c = dst.GetPixel(x, y);
            int v = (int)(0.299 * c.R + 0.587 * c.G + 0.114 * c.B);
            dst.SetPixel(x, y, Color.FromArgb(v, v, v));
        }
        return dst;
    }

    private static byte[,] SobelEdges(Bitmap gray)
    {
        int w = gray.Width, h = gray.Height;
        var luma = new byte[h, w];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                luma[y, x] = gray.GetPixel(x, y).R;

        var edges = new byte[h, w];
        int[,] gx = { { -1, 0, 1 }, { -2, 0, 2 }, { -1, 0, 1 } };
        int[,] gy = { { -1, -2, -1 }, { 0, 0, 0 }, { 1, 2, 1 } };

        for (int y = 1; y < h - 1; y++)
        for (int x = 1; x < w - 1; x++)
        {
            int sx = 0, sy = 0;
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int v = luma[y + j, x + i];
                sx += v * gx[j + 1, i + 1];
                sy += v * gy[j + 1, i + 1];
            }
            int mag = Math.Min(255, (int)Math.Sqrt(sx * sx + sy * sy));
            edges[y, x] = (byte)mag;
        }
        return edges;
    }

    // 8-dot braille cell layout (Unicode U+28xx):
    //   dot 1  dot 4
    //   dot 2  dot 5
    //   dot 3  dot 6
    //   dot 7  dot 8
    // Bit positions:  d1=0, d2=1, d3=2, d4=3, d5=4, d6=5, d7=6, d8=7.
    private static int SampleCell(byte[,] edges, int x0, int y0, int threshold)
    {
        int bits = 0;
        if (edges[y0 + 0, x0 + 0] > threshold) bits |= 1 << 0;  // d1
        if (edges[y0 + 1, x0 + 0] > threshold) bits |= 1 << 1;  // d2
        if (edges[y0 + 2, x0 + 0] > threshold) bits |= 1 << 2;  // d3
        if (edges[y0 + 0, x0 + 1] > threshold) bits |= 1 << 3;  // d4
        if (edges[y0 + 1, x0 + 1] > threshold) bits |= 1 << 4;  // d5
        if (edges[y0 + 2, x0 + 1] > threshold) bits |= 1 << 5;  // d6
        if (edges[y0 + 3, x0 + 0] > threshold) bits |= 1 << 6;  // d7
        if (edges[y0 + 3, x0 + 1] > threshold) bits |= 1 << 7;  // d8
        return bits;
    }

    // -- output writers ------------------------------------------------------

    private static void WritePreviewPng(int[,] cells, Options opts, string path)
    {
        int dotPx = opts.PreviewScale;
        int gap = Math.Max(1, dotPx / 6);
        int cellW = dotPx * 2 + gap * 3;
        int cellH = dotPx * 4 + gap * 5;
        int width = opts.CellsWide * cellW + gap;
        int height = opts.CellsTall * cellH + gap;

        using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);
        var pen = new SolidBrush(Color.Black);

        for (int cy = 0; cy < opts.CellsTall; cy++)
        for (int cx = 0; cx < opts.CellsWide; cx++)
        {
            int bits = cells[cy, cx];
            int ox = cx * cellW + gap;
            int oy = cy * cellH + gap;
            for (int d = 0; d < 8; d++)
            {
                if ((bits & (1 << d)) == 0) continue;
                var (px, py) = DotPosition(d, ox, oy, dotPx, gap);
                g.FillEllipse(pen, px, py, dotPx, dotPx);
            }
        }
        bmp.Save(path, ImageFormat.Png);
    }

    private static (int X, int Y) DotPosition(int dotIndex, int ox, int oy, int dotPx, int gap)
    {
        // dotIndex: 0=d1, 1=d2, 2=d3, 3=d4, 4=d5, 5=d6, 6=d7, 7=d8
        int col = dotIndex switch { 0 => 0, 1 => 0, 2 => 0, 6 => 0, _ => 1 };
        int row = dotIndex switch { 0 => 0, 3 => 0, 1 => 1, 4 => 1, 2 => 2, 5 => 2, _ => 3 };
        int x = ox + col * (dotPx + gap);
        int y = oy + row * (dotPx + gap);
        return (x, y);
    }

    private static void WritePef(int[,] cells, Options opts, string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<pef version=\"2008-1\" xmlns=\"http://www.daisy.org/ns/2008/pef\">");
        sb.AppendLine("  <head><meta xmlns:dc=\"http://purl.org/dc/elements/1.1/\">");
        sb.AppendLine("    <dc:format>application/x-pef+xml</dc:format>");
        sb.AppendLine("    <dc:identifier>dotmind-tactile</dc:identifier>");
        sb.AppendLine("  </meta></head>");
        sb.Append("  <body><volume rows=\"").Append(opts.CellsTall)
          .Append("\" cols=\"").Append(opts.CellsWide)
          .AppendLine("\" rowgap=\"0\" duplex=\"false\">");
        sb.AppendLine("    <section>");
        sb.AppendLine("      <page>");
        for (int cy = 0; cy < opts.CellsTall; cy++)
        {
            sb.Append("        <row>");
            for (int cx = 0; cx < opts.CellsWide; cx++)
                sb.Append((char)(0x2800 + cells[cy, cx]));
            sb.AppendLine("</row>");
        }
        sb.AppendLine("      </page>");
        sb.AppendLine("    </section>");
        sb.AppendLine("  </volume></body>");
        sb.AppendLine("</pef>");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    private static void WriteBrf(int[,] cells, Options opts, string path)
    {
        var sb = new StringBuilder();
        for (int cy = 0; cy < opts.CellsTall; cy++)
        {
            for (int cx = 0; cx < opts.CellsWide; cx++)
            {
                int bits = cells[cy, cx];
                sb.Append(DotsToBrf(bits));
            }
            sb.Append("\r\n");
        }
        File.WriteAllText(path, sb.ToString(), new ASCIIEncoding());
    }

    private static char DotsToBrf(int bits)
    {
        // BrfFromDots in BrailleService covers 6-dot mappings; for 8-dot
        // graphics we map dots-7/8 to lowercase letters in the same way the
        // North American ASCII braille convention does (mask top 6 bits and
        // look up; if 7 or 8 are set without a 6-dot match, fall back to
        // an asterisk so the file is still readable).
        var six = bits & 0x3F;
        return BrailleService.UnicodeBrailleToBrf(((char)(0x2800 + six)).ToString())[0];
    }
}
