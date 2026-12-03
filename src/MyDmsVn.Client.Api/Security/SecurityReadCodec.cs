using System.Globalization;
using System.Text.Json;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Features.Security;
using static MyDmsVn.Client.Api.Serialization.StrictJson;

namespace MyDmsVn.Client.Api.Security;

internal static class SecurityReadCodec
{
    internal static IReadOnlyList<SecurityUser> Users(JsonElement data) =>
        Subjects(data, item => ReadFields.Object(item, fields => new SecurityUser(
            fields.Int("userId"), fields.Text("username"), fields.Text("displayName"),
            fields.OptionalNullableText("email"), fields.Boolean("isActive"),
            NonnegativeInt64(fields.Required("assignmentRevision")), Ids(fields.Required("roleIds")),
            ReadFields.Array(fields.Required("directDecisions"), Decision),
            OptionalFlag(fields.Optional("isProtectedAccount")))), user => user.UserId);

    internal static IReadOnlyList<SecurityRole> Roles(JsonElement data) =>
        Subjects(data, item => ReadFields.Object(item, fields => new SecurityRole(
            fields.Int("roleId"), fields.Text("name"), fields.Boolean("isActive"),
            NonnegativeInt64(fields.Required("assignmentRevision")), Ids(fields.Required("memberUserIds")),
            ReadFields.Array(fields.Required("permissionKeys"), String))), role => role.RoleId);

    internal static SecurityPermissionCatalog Catalog(JsonElement data) =>
        ReadFields.Object(data, fields => new SecurityPermissionCatalog(
            fields.Text("applicationVersion"), fields.Text("catalogDigest"),
            ReadFields.Array(fields.Required("items"), item => ReadFields.Object(item, entry =>
                new SecurityPermission(entry.Text("key"), entry.Text("module"),
                    entry.Text("description"), entry.Text("status"))))));

    internal static bool Permission(JsonElement data, string key) =>
        ReadFields.Object(data, fields =>
        {
            if (!string.Equals(fields.Text("permissionKey"), key, StringComparison.Ordinal))
                throw new JsonException("Permission response does not match the requested key.");
            return fields.Boolean("isAllowed");
        });

    internal static SecurityImportPreview Preview(JsonElement data, SecurityTarget target, int targetId) =>
        ReadFields.Object(data, fields =>
        {
            var (schemaVersion, entries) = ReadFields.Object(fields.Required("import"), import =>
            {
                var version = import.Int("schemaVersion");
                if (version != 1 || NonnegativeInt64(import.Required("targetType")) != (int)target ||
                    import.Int("targetId") != targetId)
                    throw new JsonException("Import preview does not match the requested target or schema.");
                return (version, ReadFields.Array(import.Required("entries"), ImportEntry));
            });
            return new SecurityImportPreview(schemaVersion, target, targetId, entries, fields.Text("targetName"),
                NonnegativeInt64(fields.Required("targetRevision")), fields.Text("catalogDigest"),
                ReadFields.Array(fields.Required("additions"), ImportEntry));
        });

    private static SecurityDecision Decision(JsonElement item) =>
        ReadFields.Object(item, fields =>
        {
            string key = fields.Text("permissionKey");
            var decision = fields.Optional("decision");
            return new SecurityDecision(key, decision.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? null : Boolean(decision));
        });

    private static SecurityImportEntry ImportEntry(JsonElement item) =>
        ReadFields.Object(item, fields => new SecurityImportEntry(fields.Text("permissionKey"), fields.Boolean("granted")));

    private static IReadOnlyList<int> Ids(JsonElement value) => ReadFields.Array(value, item =>
    {
        var id = NonnegativeInt64(item);
        return id is > 0 and <= int.MaxValue ? (int)id : throw new JsonException("Invalid Security ID.");
    });

    private static bool OptionalFlag(JsonElement value) =>
        value.ValueKind != JsonValueKind.Undefined && Boolean(value);

    private static IReadOnlyList<T> Subjects<T>(JsonElement data, Func<JsonElement, T> read, Func<T, int> id)
    {
        var ids = new HashSet<int>();
        return ReadFields.Array(data, item =>
        {
            var subject = read(item);
            if (!ids.Add(id(subject)))
                throw new JsonException("Duplicate Security subject.");
            return subject;
        });
    }

    internal static long NonnegativeInt64(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number &&
        long.TryParse(value.GetRawText(), NumberStyles.None, CultureInfo.InvariantCulture, out long result)
            ? result : throw new JsonException("Expected a nonnegative Int64 JSON number.");
}
