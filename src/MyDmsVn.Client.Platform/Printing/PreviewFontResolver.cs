using PdfSharp.Fonts;

namespace MyDmsVn.Client.Platform.Printing;

internal sealed class PreviewFontResolver : IFontResolver
{
    internal const string Family = "Noto Sans";
    private const string Regular = "NotoSans-Regular";
    private const string Bold = "NotoSans-Bold";

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        string.Equals(familyName, Family, StringComparison.OrdinalIgnoreCase)
            ? new FontResolverInfo(isBold ? Bold : Regular)
            : null;

    public byte[]? GetFont(string faceName)
    {
        if (faceName is not (Regular or Bold))
            return null;

        using Stream resource = typeof(PreviewFontResolver).Assembly.GetManifestResourceStream(
            $"MyDmsVn.Client.Platform.Printing.Fonts.{faceName}.ttf")
            ?? throw new InvalidOperationException("The embedded PDF font is missing.");
        using var bytes = new MemoryStream();
        resource.CopyTo(bytes);
        return bytes.ToArray();
    }
}
