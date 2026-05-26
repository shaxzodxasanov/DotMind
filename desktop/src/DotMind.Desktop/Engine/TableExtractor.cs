// Stand-alone table extractor.
//
// Walks every Table block in a LayoutDocument and emits two files per table
// under {outDir}/{table_name}.xlsx + {table_name}_meaning.txt. The same logic
// runs inside BookPackager (where tables land under their chapter folder);
// this service is the entry point for the "Jadvallarni ajratish" quick-action
// button on the processing page, which dumps every table into a flat folder.
//
// The meaning file starts with a 4-line "Kitob / Bob / Mavzu / Sahifa"
// header (built by LayoutContext) so a teacher can drop the file anywhere
// and still tell which textbook page it came from.

using System.Text;
using DotMind.Core;
using DotMind.Desktop.Engine.Cloud;
using DotMind.Desktop.Services.Progress;

namespace DotMind.Desktop.Engine;

public sealed record ExtractedTableFile(
    string TableName,
    string XlsxPath,
    string MeaningTxtPath,
    int? ChapterNumber);

public sealed class TableExtractor
{
    private readonly XlsxBuilder _xlsx = new();

    public async Task<List<ExtractedTableFile>> ExtractAsync(
        LayoutDocument layout,
        string outDir,
        string? bookTitle = null,
        TableService? tableService = null,
        IProgress<ProgressReport>? progress = null,
        int progressStepIndex = 0,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(outDir);

        var tables = layout.Blocks
            .Where(b => b.Type == BlockType.Table && b.TableRows is { Count: > 0 })
            .ToList();
        var result = new List<ExtractedTableFile>();
        if (tables.Count == 0)
        {
            progress?.Report(new ProgressReport(progressStepIndex, 1));
            return result;
        }

        var blocksList = layout.Blocks.ToList();
        for (int i = 0; i < tables.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var block = tables[i];
            var idx = i + 1;
            var chapter = block.ChapterNumber ?? 0;
            var fallback = $"{chapter:D2}.{idx:D2}-jadval";
            var baseName = Sanitise(block.TableName ?? fallback);

            progress?.Report(new ProgressReport(
                progressStepIndex,
                (double)i / tables.Count,
                ItemIndex: idx,
                ItemCount: tables.Count,
                DetailKey: "progress.detail.table",
                DetailArg: baseName));

            var xlsxPath = Path.Combine(outDir, baseName + ".xlsx");
            _xlsx.Write(xlsxPath, block.TableRows!, sheetName: baseName);

            var blockIndex = blocksList.IndexOf(block);

            // Ixtiyoriy AI tushuntirgich — chaqirib ko'ramiz, xato bo'lsa jim
            // o'tamiz (har jadvalga bog'liq emas, faqat metadata ham bor).
            TableExplanation? aiExplanation = null;
            if (tableService is not null)
            {
                try
                {
                    var linearised = TableSemantics.Linearise(block, tableNumber: idx) ?? "";
                    var topic = LayoutContext.FindNearestHeading(blocksList, blockIndex);
                    var surrounding = BuildSurroundingProse(blocksList, blockIndex);
                    aiExplanation = await tableService.ExplainAsync(
                        baseName, linearised, bookTitle ?? layout.Title,
                        block.ChapterTitle, topic, surrounding, ct);
                }
                catch (OperationCanceledException) { throw; }
                catch { /* AI fail — _meaning.txt header bilan baribir yoziladi */ }
            }

            var meaningPath = Path.Combine(outDir, baseName + "_meaning.txt");
            await File.WriteAllTextAsync(
                meaningPath,
                BuildMeaning(layout, blockIndex, idx, bookTitle, aiExplanation),
                new UTF8Encoding(false),
                ct);

            result.Add(new ExtractedTableFile(baseName, xlsxPath, meaningPath, block.ChapterNumber));
        }

        progress?.Report(new ProgressReport(progressStepIndex, 1));
        return result;
    }

    private static string BuildSurroundingProse(IReadOnlyList<LayoutBlock> blocks, int idx)
    {
        var before = LayoutContext.SurroundingProse(blocks, idx, direction: -1, take: 2);
        var after  = LayoutContext.SurroundingProse(blocks, idx, direction: +1, take: 2);
        if (before.Count == 0 && after.Count == 0) return "";
        var sb = new StringBuilder();
        for (int j = before.Count - 1; j >= 0; j--)
            sb.AppendLine(LayoutContext.JoinSpans(before[j].Spans));
        foreach (var b in after)
            sb.AppendLine(LayoutContext.JoinSpans(b.Spans));
        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Build the human-readable _meaning.txt body. Layout: "Kitob / Bob /
    /// Mavzu / Sahifa" header, then the AI-inferred purpose, then the prose
    /// blocks that surround the table on the page (captions plus 2 paragraphs
    /// before/after), then the linearised table.
    /// </summary>
    internal static string BuildMeaning(
        LayoutDocument layout, int tableBlockIndex, int displayNumber, string? bookTitle,
        TableExplanation? aiExplanation = null)
    {
        var blocks = layout.Blocks;
        if (tableBlockIndex < 0 || tableBlockIndex >= blocks.Count)
            return "(jadval topilmadi)";

        var block = blocks[tableBlockIndex];
        var name = block.TableName ?? $"{displayNumber}-jadval";
        var topic = LayoutContext.FindNearestHeading(blocks, tableBlockIndex);
        var surroundingBefore = LayoutContext.SurroundingProse(blocks, tableBlockIndex, direction: -1, take: 2);
        var surroundingAfter  = LayoutContext.SurroundingProse(blocks, tableBlockIndex, direction: +1, take: 2);

        var sb = new StringBuilder();
        var header = LayoutContext.BuildSourceHeader(
            bookTitle ?? layout.Title,
            block.ChapterNumber,
            block.ChapterTitle,
            topic,
            block.Page);
        if (header.Length > 0)
        {
            sb.AppendLine(header);
            sb.AppendLine();
        }
        sb.AppendLine($"Jadval: {name}");

        if (!string.IsNullOrWhiteSpace(block.TablePurpose))
        {
            sb.AppendLine();
            sb.AppendLine("Maqsad:");
            sb.AppendLine(block.TablePurpose);
        }

        if (aiExplanation is not null && !string.IsNullOrWhiteSpace(aiExplanation.Purpose))
        {
            sb.AppendLine();
            sb.AppendLine("AI tushuntirishi:");
            sb.AppendLine(aiExplanation.Purpose);
            if (aiExplanation.KeyConcepts.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Kalit tushunchalar: " + string.Join(", ", aiExplanation.KeyConcepts));
            }
            if (aiExplanation.TeacherNotes.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("O'qituvchi uchun izoh:");
                foreach (var n in aiExplanation.TeacherNotes) sb.AppendLine("• " + n);
            }
        }

        if (surroundingBefore.Count > 0 || surroundingAfter.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Atrofdagi matn:");
            // SurroundingProse(direction: -1) yields nearest-first; reverse so
            // the file reads in document order.
            for (int j = surroundingBefore.Count - 1; j >= 0; j--)
            {
                var b = surroundingBefore[j];
                sb.AppendLine($"[oldingi {LayoutContext.LabelFor(b)}] {LayoutContext.JoinSpans(b.Spans)}");
            }
            foreach (var b in surroundingAfter)
                sb.AppendLine($"[keyingi {LayoutContext.LabelFor(b)}] {LayoutContext.JoinSpans(b.Spans)}");
        }

        sb.AppendLine();
        sb.AppendLine("Tuzilishi:");
        sb.AppendLine(TableSemantics.Linearise(block, tableNumber: displayNumber) ?? "(bo'sh jadval)");
        return sb.ToString().TrimEnd();
    }

    private static string Sanitise(string name)
    {
        var trimmed = (name ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars())
            trimmed = trimmed.Replace(c, '_');
        if (trimmed.Length > 80) trimmed = trimmed[..80];
        return trimmed.Length == 0 ? "untitled" : trimmed;
    }
}
