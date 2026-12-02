using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.Client.Api.Reads;

internal sealed partial class ReadFields
{
    private readonly Dictionary<string, JsonElement> _remaining = new(StringComparer.Ordinal);

    private ReadFields(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected a read response object.");
        foreach (var property in value.EnumerateObject())
        {
            if (!_remaining.TryAdd(property.Name, property.Value))
                throw new JsonException("Duplicate response member.");
        }
    }

    internal static T Object<T>(JsonElement value, Func<ReadFields, T> read)
    {
        var fields = new ReadFields(value);
        T result = read(fields);
        if (fields._remaining.Count != 0)
            throw new JsonException("Unknown response member.");
        return result;
    }

    internal static IReadOnlyList<T> Array<T>(JsonElement value, Func<JsonElement, T> read)
    {
        if (value.ValueKind != JsonValueKind.Array)
            throw new JsonException("Expected an array.");
        return System.Array.AsReadOnly(value.EnumerateArray().Select(read).ToArray());
    }

    internal JsonElement Required(string name) => _remaining.Remove(name, out var value)
        ? value : throw Invalid(name);

    // The pinned Catalog PagedResult schema allows its Items collection to be null or omitted.
    internal IReadOnlyList<T> OptionalArray<T>(string name, Func<JsonElement, T> read) =>
        TryReadNonNull(name, out var value) ? Array(value, read) : [];

    internal JsonElement Optional(string name) => _remaining.Remove(name, out var value) ? value : default;

    internal string Text(string name) => Text(Required(name), name);

    internal string? OptionalText(string name) =>
        _remaining.Remove(name, out var value) ? Text(value, name) : null;

    internal string? OptionalNullableText(string name) =>
        TryReadNonNull(name, out var value) ? Text(value, name) : null;

    internal string? NullableText(string name)
    {
        JsonElement value = Required(name);
        return value.ValueKind == JsonValueKind.Null ? null : Text(value, name);
    }

    internal string? Cursor(string name)
    {
        string? cursor = OptionalText(name);
        if (cursor is { Length: 0 or > 4096 } || cursor?.Contains('\0') == true)
            throw Invalid(name);
        return cursor;
    }

    internal bool Boolean(string name) => Required(name).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Invalid(name)
    };

    internal int Int(string name, int maximum = int.MaxValue) => Int(Required(name), name, maximum);

    internal int? OptionalNullableInt(string name) =>
        TryReadNonNull(name, out var value) ? Int(value, name, int.MaxValue) : null;

    internal long NumericCount(string name)
    {
        JsonElement value = Required(name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long count) && count >= 0
            ? count : throw Invalid(name);
    }

    internal long LongString(string name, bool allowZero = false)
    {
        string token = Text(name);
        if (!long.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out long value)
            || !string.Equals(token, value.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || value < (allowZero ? 0L : 1L))
            throw Invalid(name);
        return value;
    }

    internal DateOnly Date(string name)
    {
        string token = Text(name);
        return DateOnly.TryParseExact(token, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            && value != DateOnly.MinValue ? value : throw Invalid(name);
    }

    internal string Utc(string name) => ValidateUtc(Text(name), name);

    internal string? OptionalUtc(string name)
    {
        string? value = OptionalText(name);
        return value is null ? null : ValidateUtc(value, name);
    }

    internal string? NullableUtc(string name)
    {
        string? value = NullableText(name);
        return value is null ? null : ValidateUtc(value, name);
    }

    internal string Version(string name) => ValidateVersion(Text(name), name);

    internal string? OptionalNullableVersion(string name) =>
        TryReadNonNull(name, out var value) ? ValidateVersion(Text(value, name), name) : null;

    internal DocumentStatus Status(string name) => Text(name) switch
    {
        "Draft" => DocumentStatus.Draft,
        "Posted" => DocumentStatus.Posted,
        _ => throw Invalid(name)
    };

    internal decimal Decimal(string name, int scale, decimal cap, bool signed = false, bool positive = false) =>
        Decimal(Text(name), name, scale, cap, signed, positive);

    internal decimal? OptionalDecimal(string name, int scale, decimal cap, bool signed = false)
    {
        string? value = OptionalText(name);
        return value is null ? null : Decimal(value, name, scale, cap, signed, positive: false);
    }

    internal decimal? NullableDecimal(string name, int scale, decimal cap)
    {
        string? value = NullableText(name);
        return value is null ? null : Decimal(value, name, scale, cap, signed: false, positive: false);
    }

    private bool TryReadNonNull(string name, out JsonElement value) =>
        _remaining.Remove(name, out value) && value.ValueKind != JsonValueKind.Null;

    private static int Int(JsonElement value, string name, int maximum) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number >= 1 && number <= maximum
            ? number : throw Invalid(name);

    private static string Text(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.String)
            throw Invalid(name);
        try
        {
            return value.GetString()!;
        }
        catch (InvalidOperationException error)
        {
            throw new JsonException("Invalid response string.", error);
        }
    }

    private static string ValidateUtc(string token, string name) =>
        UtcPattern().IsMatch(token) && DateTime.TryParseExact(token, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? token : throw Invalid(name);

    internal static string ValidateVersion(string token, string name)
    {
        Span<byte> bytes = stackalloc byte[8];
        if (token.Length != 12 || !Convert.TryFromBase64String(token, bytes, out int size)
            || size != bytes.Length || token != Convert.ToBase64String(bytes))
            throw Invalid(name);
        return token;
    }

    private static decimal Decimal(string token, string name, int scale, decimal cap, bool signed, bool positive)
    {
        if (token.Length is < 1 or > 64 || !DecimalPattern().IsMatch(token))
            throw Invalid(name);

        bool negative = token[0] == '-';
        int point = token.IndexOf('.');
        if ((negative && !signed) || (point >= 0 && token.Length - point - 1 > scale)
            || !decimal.TryParse(token, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal result)
            || Math.Abs(result) > cap || (result == 0 && (negative || positive)))
            throw Invalid(name);
        return result;
    }

    private static JsonException Invalid(string name) => new($"Invalid response member '{name}'.");

    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]{1,7})?Z\z", RegexOptions.CultureInvariant)]
    private static partial Regex UtcPattern();

    [GeneratedRegex(@"\A-?[0-9]+(?:\.[0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalPattern();
}
