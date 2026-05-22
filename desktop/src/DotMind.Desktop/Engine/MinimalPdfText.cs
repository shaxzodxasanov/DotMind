// Minimal PDF text extractor. Handles the common "digital PDF" case where the
// page content stream contains plain Tj / TJ text-showing operators with text
// stored in literal-string (`(...)`) operands. Encrypted PDFs, font CMaps,
// content-stream encryption, and OCR for scanned PDFs are out of scope —
// callers fall back to the OCR stub for those.
//
// This is intentionally tiny (~150 LOC) and dependency-free so the desktop can
// at least pull text out of straightforward PDFs without bundling iText/PdfPig.

using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace DotMind.Desktop.Engine;

internal static class MinimalPdfText
{
    public static (string Text, int Pages) Extract(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var text = new StringBuilder();
        var pages = 0;

        // Iterate every stream object: `<<...>>stream\n...endstream`.
        var i = 0;
        while (true)
        {
            var streamStart = IndexOf(bytes, "stream", i);
            if (streamStart < 0) break;
            var dataStart = streamStart + "stream".Length;
            // Skip CRLF or LF after `stream`
            if (dataStart < bytes.Length && bytes[dataStart] == (byte)'\r') dataStart++;
            if (dataStart < bytes.Length && bytes[dataStart] == (byte)'\n') dataStart++;

            var streamEnd = IndexOf(bytes, "endstream", dataStart);
            if (streamEnd < 0) break;

            // Inspect the dictionary just before `stream` to learn the filter.
            var dictStart = FindLastIndex(bytes, "<<", streamStart);
            var dictEnd = IndexOf(bytes, ">>", dictStart);
            var dictBytes = (dictStart >= 0 && dictEnd > dictStart && dictEnd < streamStart)
                ? bytes[dictStart..(dictEnd + 2)]
                : Array.Empty<byte>();
            var dict = Encoding.ASCII.GetString(dictBytes);

            var payload = bytes[dataStart..streamEnd];

            // Trim trailing whitespace before `endstream`
            while (payload.Length > 0 &&
                   (payload[^1] == 0x0A || payload[^1] == 0x0D || payload[^1] == 0x20))
                payload = payload[..^1];

            byte[]? decoded = null;
            if (dict.Contains("/FlateDecode"))
            {
                decoded = TryFlateDecode(payload);
            }
            else if (!dict.Contains("/Filter"))
            {
                decoded = payload;
            }

            if (decoded is not null)
            {
                var extracted = ExtractTextFromContentStream(decoded);
                if (!string.IsNullOrWhiteSpace(extracted))
                {
                    text.Append(extracted);
                    if (!extracted.EndsWith('\n')) text.Append('\n');
                    pages++;
                }
            }

            i = streamEnd + "endstream".Length;
        }

        if (pages == 0)
        {
            // Some PDFs only mark "Pages" count in the catalog; count `/Type /Page` occurrences.
            pages = Math.Max(1, Regex.Matches(Encoding.ASCII.GetString(bytes), @"/Type\s*/Page\b").Count);
        }

        return (text.ToString().Trim(), pages);
    }

    private static byte[]? TryFlateDecode(byte[] data)
    {
        try
        {
            // PDF FlateDecode uses zlib wrapper — skip the 2-byte header.
            if (data.Length < 2) return null;
            using var input = new MemoryStream(data, 2, data.Length - 2);
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            deflate.CopyTo(output);
            return output.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static readonly Regex TjLiteral = new(
        @"\((?<text>(?:\\.|[^\\)])*)\)\s*Tj",
        RegexOptions.Compiled);

    private static readonly Regex TjArray = new(
        @"\[(?<body>(?:\([^)]*\)|[^\]])+)\]\s*TJ",
        RegexOptions.Compiled);

    private static readonly Regex ArrayLiteral = new(
        @"\((?<text>(?:\\.|[^\\)])*)\)",
        RegexOptions.Compiled);

    private static string ExtractTextFromContentStream(byte[] decoded)
    {
        // Latin-1 keeps every byte → char round-trippable, important for `(...)`
        var s = Encoding.Latin1.GetString(decoded);
        var sb = new StringBuilder();

        foreach (Match m in TjLiteral.Matches(s))
            sb.Append(UnescapePdfString(m.Groups["text"].Value));
        foreach (Match m in TjArray.Matches(s))
            foreach (Match lit in ArrayLiteral.Matches(m.Groups["body"].Value))
                sb.Append(UnescapePdfString(lit.Groups["text"].Value));

        return sb.ToString();
    }

    private static string UnescapePdfString(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            var ch = raw[i];
            if (ch == '\\' && i + 1 < raw.Length)
            {
                var next = raw[++i];
                sb.Append(next switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    'b' => '\b',
                    'f' => '\f',
                    '(' => '(',
                    ')' => ')',
                    '\\' => '\\',
                    _ => next,
                });
                continue;
            }
            sb.Append(ch);
        }
        return sb.ToString();
    }

    private static int IndexOf(byte[] haystack, string needle, int from)
    {
        var n = Encoding.ASCII.GetBytes(needle);
        for (int i = Math.Max(0, from); i <= haystack.Length - n.Length; i++)
        {
            bool ok = true;
            for (int j = 0; j < n.Length; j++)
                if (haystack[i + j] != n[j]) { ok = false; break; }
            if (ok) return i;
        }
        return -1;
    }

    private static int FindLastIndex(byte[] haystack, string needle, int before)
    {
        var n = Encoding.ASCII.GetBytes(needle);
        for (int i = Math.Min(before, haystack.Length - n.Length); i >= 0; i--)
        {
            bool ok = true;
            for (int j = 0; j < n.Length; j++)
                if (haystack[i + j] != n[j]) { ok = false; break; }
            if (ok) return i;
        }
        return -1;
    }
}
