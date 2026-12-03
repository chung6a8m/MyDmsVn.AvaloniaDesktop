using System.Globalization;
using System.Numerics;
using System.Text;

namespace MyDmsVn.Client.Core.Features;

internal static class DocumentEditRules
{
    internal const decimal QuantityMax = 99999999999999.9999m;
    internal const decimal UnitValueMax = 999999999999999.9999m;
    private const decimal AmountLimit = 999999999999999999999999.9999m;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static bool TryParseNumber(string text, CultureInfo culture, decimal max, bool positive, out decimal value)
    {
        value = default;
        if (string.IsNullOrEmpty(text) || text.Length > 64)
            return false;

        var separator = culture.NumberFormat.NumberDecimalSeparator;
        int split = text.IndexOf(separator, StringComparison.Ordinal);
        var whole = split < 0 ? text.AsSpan() : text.AsSpan(0, split);
        var fraction = split < 0 ? default : text.AsSpan(split + separator.Length);
        if (whole.IsEmpty || whole.IndexOfAnyExceptInRange('0', '9') >= 0 ||
            (split >= 0 && (fraction.Length is < 1 or > 4 || fraction.IndexOfAnyExceptInRange('0', '9') >= 0)))
            return false;

        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, culture, out value)
            && value <= max && (!positive || value > 0);
    }

    internal static decimal? PreviewAmount(IEnumerable<(decimal Quantity, decimal UnitValue)> lines)
    {
        BigInteger total = 0;
        foreach (var line in lines)
        {
            BigInteger quantity = new(line.Quantity * 10_000m);
            BigInteger unitValue = new(line.UnitValue * 10_000m);
            total += (quantity * unitValue + 5_000) / 10_000;
        }
        return total >= 0 && total <= new BigInteger(AmountLimit * 10_000m)
            ? (decimal)total / 10_000m : null;
    }

    internal static bool IsValidNote(string? value)
    {
        if (value is null)
            return true;
        if (value.Length > 1000 || value.Contains('\0'))
            return false;
        try
        {
            _ = Utf8.GetByteCount(value);
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    internal static void SplitProductDisplayName(string? display, out string? code, out string? name)
    {
        int split = display?.IndexOf(" - ", StringComparison.Ordinal) ?? -1;
        code = split > 0 ? display![..split] : null;
        name = split > 0 ? display![(split + 3)..] : display;
    }

    internal static bool IsErrorCode(string code) => code.Length is > 0 and <= 128 &&
        code.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    internal static string? WithoutRequestPrefix(string? field) =>
        field?.StartsWith("request.", StringComparison.OrdinalIgnoreCase) == true ? field["request.".Length..] : field;

    internal static bool TryGetLineField(string? field, int lineCount, IReadOnlyList<string> knownFields,
        out int index, out string? name)
    {
        index = -1;
        name = null;
        const string prefix = "lines[";
        if (field?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) != true)
            return false;
        int end = field.IndexOf(']');
        if (end <= prefix.Length || end + 2 >= field.Length || field[end + 1] != '.' ||
            !int.TryParse(field.AsSpan(prefix.Length, end - prefix.Length), NumberStyles.None,
                CultureInfo.InvariantCulture, out index) || index >= lineCount)
            return false;
        name = knownFields.FirstOrDefault(candidate => candidate.Equals(field[(end + 2)..], StringComparison.OrdinalIgnoreCase));
        return name is not null;
    }
}
