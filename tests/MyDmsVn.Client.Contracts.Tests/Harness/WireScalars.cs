using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MyDmsVn.Client.Contracts.Tests.Harness;

internal sealed class Int64String : JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var token = reader.GetString();
        if (!long.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out long value)
            || token != value.ToString(CultureInfo.InvariantCulture))
            throw new JsonException("Expected a canonical nonnegative Int64 string.");
        return value;
    }

    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
    {
        if (value < 0) throw new JsonException("Expected a nonnegative Int64.");
        writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
    }
}

internal abstract class DecimalString(decimal max, bool allowZero) : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        string? token = reader.GetString();
        if (token is null || token.Length > 64 || !Regex.IsMatch(token, @"\A[0-9]+(?:\.[0-9]{1,4})?\z")
            || !decimal.TryParse(token, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value))
            throw new JsonException("Expected an invariant decimal string with up to four fractional digits.");
        Validate(value);
        return value;
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
    {
        Validate(value);
        writer.WriteStringValue(value.ToString("F4", CultureInfo.InvariantCulture));
    }

    private void Validate(decimal value)
    {
        if (value < 0 || (!allowZero && value == 0) || value > max || value.Scale > 4)
            throw new JsonException("Decimal exceeds the permitted range or scale.");
    }
}

internal sealed class QuantityString() : DecimalString(99999999999999.9999m, false);
internal sealed class PriceString() : DecimalString(999999999999999.9999m, true);

internal sealed class RowVersion : JsonConverter<string>
{
    public override bool HandleNull => true;
    public override string Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        Validate(reader.GetString());
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Validate(value));

    private static string Validate(string? token)
    {
        Span<byte> bytes = stackalloc byte[8];
        if (token?.Length != 12 || !Convert.TryFromBase64String(token, bytes, out int size)
            || size != 8 || token != Convert.ToBase64String(bytes))
            throw new JsonException("Expected canonical Base64 encoding of eight bytes.");
        return token;
    }
}

internal sealed class UtcToken : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        Validate(reader.GetString());
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Validate(value));

    private static string Validate(string? token)
    {
        if (token == null || !Regex.IsMatch(token, @"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]{1,7})?Z\z")
            || !DateTime.TryParseExact(token, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _))
            throw new JsonException("Expected an exact WEB3 UTC token.");
        return token;
    }
}
