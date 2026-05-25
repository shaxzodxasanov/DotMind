// Provider-neutral content block.
//
// Callers build a list of these (text / pdf / image) and the provider client
// translates them into its wire format on the way out. PDFs and images carry
// raw bytes plus a media type; text carries the string verbatim.

namespace DotMind.Desktop.Engine.Cloud;

public enum AiContentKind
{
    Text,
    Pdf,
    Image,
}

public sealed record AiContent(
    AiContentKind Kind,
    string? Text = null,
    byte[]? Bytes = null,
    string? MediaType = null,
    string? FileName = null)
{
    public static AiContent ForText(string text) =>
        new(AiContentKind.Text, Text: text);

    public static AiContent ForPdf(byte[] bytes, string? fileName = null) =>
        new(AiContentKind.Pdf, Bytes: bytes, MediaType: "application/pdf", FileName: fileName);

    public static AiContent ForImage(byte[] bytes, string mediaType, string? fileName = null) =>
        new(AiContentKind.Image, Bytes: bytes, MediaType: mediaType, FileName: fileName);
}
