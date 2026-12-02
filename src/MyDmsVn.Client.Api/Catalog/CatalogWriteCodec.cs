using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Catalog;

internal static class CatalogWriteCodec
{
    private const string Protocol = "master-write-v1";
    private const string VersionDomain = "catalog-rowversion-v1";
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    internal static WriteIntent Prepare<T>(SessionSnapshot session, Guid deploymentEpoch, string family, string action,
        int? target, string? version, bool isActive, T saveBody, params object?[] saveFields)
    {
        var kind = $"Catalog.{family}.{action}";
        var collection = $"/api/v1/catalog/{family}";
        var (method, route) = action switch
        {
            "Create" => ("POST", collection),
            "Update" => ("PUT", collection + "/{id}"),
            "SetActive" => ("PUT", collection + "/{id}/active"),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        bool setActive = action == "SetActive";
        var proof = Fingerprint(kind, target, version, setActive ? [isActive] : saveFields);
        var body = setActive
            ? JsonSerializer.SerializeToUtf8Bytes(new { isActive })
            : JsonSerializer.SerializeToUtf8Bytes(saveBody);
        try
        {
            return new WriteIntent(PendingOperation.CanonicalOrigin(session.Profile.Origin), Protocol, deploymentEpoch,
                session.Identity.UserId, proof, kind, method, route, target, body, version);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(body);
        }
    }

    // The pinned MasterWriteProtocol and CatalogRowVersion encode tagged values
    // with length-prefixed strict UTF-8 and signed little-endian Int32 values.
    private static string Fingerprint(string kind, int? target, string? version, IReadOnlyList<object?> fields)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Utf8);
        try
        {
            writer.Write(Protocol);
            writer.Write(kind);
            WriteValue(writer, target);
            if (target.HasValue)
            {
                WriteValue(writer, VersionDomain);
                WriteValue(writer, version ?? throw new ArgumentException("Missing original rowversion.", nameof(version)));
            }

            foreach (var field in fields)
                WriteValue(writer, field);
            return Convert.ToHexStringLower(SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length)));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stream.GetBuffer().AsSpan(0, (int)stream.Length));
        }
    }

    private static void WriteValue(BinaryWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.Write((byte)0);
                break;
            case string text:
                writer.Write((byte)1);
                writer.Write(text);
                break;
            case int number:
                writer.Write((byte)2);
                writer.Write(number);
                break;
            case bool flag:
                writer.Write((byte)3);
                writer.Write(flag);
                break;
            default:
                throw new ArgumentException("Unsupported Catalog value.", nameof(value));
        }
    }
}
