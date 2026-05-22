// Pipe/tab table detection + screen-reader-friendly linearisation.
// Port of backend table_service.py.

using System.Text;
using System.Text.RegularExpressions;

namespace DotMind.Desktop.Engine;

public sealed class ParsedTable
{
    public IReadOnlyList<string> Headers { get; init; } = Array.Empty<string>();
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = Array.Empty<IReadOnlyList<string>>();

    public string Linearise()
    {
        var sb = new StringBuilder();
        sb.Append("Table with ").Append(Headers.Count)
          .Append(" columns and ").Append(Rows.Count).AppendLine(" rows.");
        for (int i = 0; i < Rows.Count; i++)
        {
            var row = Rows[i];
            var cells = new List<string>(row.Count);
            for (int c = 0; c < row.Count && c < Headers.Count; c++)
                cells.Add($"{Headers[c]}: {row[c]}".Trim());
            sb.Append("Row ").Append(i + 1).Append(". ")
              .Append(string.Join("; ", cells)).AppendLine(".");
        }
        return sb.ToString().TrimEnd();
    }
}

public sealed class TableService
{
    private static readonly Regex PipeLine = new(@"^\s*\|?(?:[^|\n]+\|){2,}[^|\n]*\|?\s*$", RegexOptions.Compiled);
    private static readonly Regex TabLine = new(@"^[^\t\n]+(\t[^\t\n]+){2,}$", RegexOptions.Compiled);
    private static readonly Regex MdSeparator = new(@"^\s*\|?\s*:?-+:?(?:\s*\|\s*:?-+:?)+\s*\|?\s*$", RegexOptions.Compiled);

    public IReadOnlyList<ParsedTable> Detect(string text)
    {
        var lines = text.Split('\n');
        var tables = new List<ParsedTable>();
        var i = 0;
        while (i < lines.Length)
        {
            if (PipeLine.IsMatch(lines[i]))
            {
                var start = i;
                while (i < lines.Length && PipeLine.IsMatch(lines[i])) i++;
                var block = lines[start..i];
                var table = ParsePipeBlock(block);
                if (table is not null) tables.Add(table);
                continue;
            }
            if (TabLine.IsMatch(lines[i]))
            {
                var start = i;
                while (i < lines.Length && TabLine.IsMatch(lines[i])) i++;
                var block = lines[start..i];
                var table = ParseTabBlock(block);
                if (table is not null) tables.Add(table);
                continue;
            }
            i++;
        }
        return tables;
    }

    private static string[] SplitPipe(string line)
        => line.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();

    private static ParsedTable? ParsePipeBlock(string[] block)
    {
        if (block.Length < 2) return null;
        var rows = block.ToList();
        var headers = SplitPipe(rows[0]);
        rows.RemoveAt(0);
        if (rows.Count > 0 && MdSeparator.IsMatch(rows[0]))
            rows.RemoveAt(0);
        if (rows.Count == 0) return null;
        var body = rows.Select(r => (IReadOnlyList<string>)SplitPipe(r)).ToList();
        return new ParsedTable { Headers = headers, Rows = body };
    }

    private static ParsedTable? ParseTabBlock(string[] block)
    {
        if (block.Length < 2) return null;
        var rows = block.Select(r => r.Split('\t')).ToList();
        var headers = rows[0];
        rows.RemoveAt(0);
        return new ParsedTable
        {
            Headers = headers,
            Rows = rows.Select(r => (IReadOnlyList<string>)r).ToList(),
        };
    }
}
