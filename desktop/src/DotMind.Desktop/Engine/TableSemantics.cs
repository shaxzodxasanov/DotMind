// Semantic table linearisation — turns a 2-D grid into a paragraph a blind
// reader can follow without losing the row/column relationships.
//
// Three strategies, picked by shape:
//   1) Single row              → "Header1 — value1. Header2 — value2."
//   2) Single column           → "Header. value1. value2. value3."
//   3) Regular MxN grid        → per-row "Qator N: Header1 — value1; Header2 — value2."
// Cell text is trimmed and empty cells are read as "(bo'sh)" so the reader
// knows the position rather than silently skipping it.
//
// LayoutBlock.Table (the Claude path) and the legacy regex-detected matrix
// (string headers + string rows) both feed in via FromLayout/FromGrid.

using System.Globalization;
using System.Text;
using DotMind.Core;

namespace DotMind.Desktop.Engine;

public static class TableSemantics
{
    /// <summary>
    /// Render a layout-document table block in semantic form. Returns null
    /// when the block has no rows or is not actually a table.
    /// </summary>
    public static string? Linearise(LayoutBlock block, int tableNumber = 1)
    {
        if (block.Type != BlockType.Table || block.TableRows is null || block.TableRows.Count == 0)
            return null;

        var rows = block.TableRows
            .Select(row => row.Select(cell => SpansToString(cell)).ToList())
            .ToList();

        var headers = ExtractHeaders(rows);
        if (headers is not null) rows.RemoveAt(0);

        return Render(headers, rows, tableNumber);
    }

    /// <summary>
    /// Render a plain string grid (e.g. from the regex-based TableService).
    /// </summary>
    public static string Linearise(
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows,
        int tableNumber = 1)
    {
        var rowList = rows.Select(r => r.ToList()).ToList();
        return Render(headers.Count == 0 ? null : headers.ToList(), rowList, tableNumber);
    }

    private static string Render(List<string>? headers, List<List<string>> rows, int tableNumber)
    {
        if (rows.Count == 0 && (headers is null || headers.Count == 0))
            return "";

        var width = Math.Max(
            headers?.Count ?? 0,
            rows.Count == 0 ? 0 : rows.Max(r => r.Count));
        var height = rows.Count;

        var sb = new StringBuilder();
        sb.Append(tableNumber.ToString(CultureInfo.InvariantCulture))
          .Append("-jadval. ")
          .Append(width).Append(" ta ustun va ")
          .Append(height).AppendLine(" ta qator.");

        // 1-row shape → "Header — value." sequence on one line.
        if (height == 1 && headers is { Count: > 0 })
        {
            var only = rows[0];
            var parts = new List<string>();
            for (int c = 0; c < headers.Count; c++)
            {
                var v = c < only.Count ? only[c] : "";
                parts.Add($"{Norm(headers[c])} — {Norm(v)}");
            }
            sb.Append(string.Join(". ", parts)).Append('.');
            return sb.ToString();
        }

        // 1-column shape → header is the column name, rows are bare values.
        if (width == 1 && headers is { Count: 1 })
        {
            sb.Append(Norm(headers[0])).AppendLine(":");
            for (int i = 0; i < rows.Count; i++)
            {
                var v = rows[i].Count > 0 ? rows[i][0] : "";
                sb.Append("  ").Append(i + 1).Append(") ").AppendLine(Norm(v));
            }
            return sb.ToString().TrimEnd();
        }

        if (headers is { Count: > 0 })
        {
            sb.Append("Sarlavhalar: ")
              .Append(string.Join(", ", headers.Select(Norm)))
              .Append('.').AppendLine();
        }

        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            sb.Append(r + 1).Append("-qator");
            if (headers is { Count: > 0 } && row.Count > 0)
            {
                var rowLabel = Norm(row[0]);
                if (!string.IsNullOrEmpty(rowLabel)) sb.Append(" (").Append(rowLabel).Append(')');
            }
            sb.Append(": ");

            var parts = new List<string>();
            for (int c = 0; c < row.Count; c++)
            {
                var header = headers is not null && c < headers.Count ? Norm(headers[c]) : $"ustun {c + 1}";
                parts.Add($"{header} — {Norm(row[c])}");
            }
            sb.Append(string.Join("; ", parts)).Append('.').AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    // -- helpers -------------------------------------------------------------

    private static string SpansToString(IReadOnlyList<TextSpan> spans)
    {
        var sb = new StringBuilder();
        foreach (var s in spans) sb.Append(s.Text);
        return sb.ToString();
    }

    /// <summary>
    /// If the first row looks like a header (every cell non-empty, mostly
    /// short tokens, no digits-only cells), treat it as the header row.
    /// Otherwise return null and treat all rows as body.
    /// </summary>
    private static List<string>? ExtractHeaders(List<List<string>> rows)
    {
        if (rows.Count == 0) return null;
        var first = rows[0];
        if (first.Count == 0) return null;

        bool allFilled = first.All(c => !string.IsNullOrWhiteSpace(c));
        bool anyDigitsOnly = first.Any(c => c.All(ch => char.IsDigit(ch) || ch == '.' || ch == ','));
        if (allFilled && !anyDigitsOnly) return first.Select(Norm).ToList();
        return null;
    }

    private static string Norm(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "(bo'sh)";
        return s.Trim().Replace('\n', ' ').Replace('\r', ' ');
    }
}
