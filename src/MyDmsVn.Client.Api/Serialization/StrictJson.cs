using System.Text.Json;

namespace MyDmsVn.Client.Api.Serialization;

internal static class StrictJson
{
    internal static void Object(JsonElement value, params string?[] fields)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected an object.");

        foreach (var property in value.EnumerateObject())
        {
            var index = Array.IndexOf(fields, property.Name);
            if (index < 0)
                throw new JsonException("Unknown or duplicate property.");
            fields[index] = null;
        }
    }

    internal static JsonElement Required(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind is not JsonValueKind.Null
            ? item : throw new JsonException("Required property missing or null.");

    internal static string String(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw new JsonException("Expected a string.");

    internal static string String(JsonElement value, string name) => String(Required(value, name));

    internal static bool Boolean(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new JsonException("Expected a boolean.")
    };

    internal static bool Boolean(JsonElement value, string name) => Boolean(Required(value, name));

    internal static bool OptionalBoolean(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind != JsonValueKind.Null && Boolean(item);

    internal static string? OptionalString(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind != JsonValueKind.Null ? String(item) : null;

    internal static string? OptionalNonNullString(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) ? String(item) : null;

    internal static int PositiveInt32(JsonElement value, string name)
    {
        var item = Required(value, name);
        if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var id) || id <= 0)
            throw new JsonException("Expected a positive Int32 JSON number.");
        return id;
    }
}
