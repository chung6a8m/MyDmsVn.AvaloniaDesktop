using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Catalog.Products;

internal static class ProductWriteCodec
{
    private const string Protocol = "master-write-v1";
    private const string VersionDomain = "catalog-rowversion-v1";
    private const string ProductRoute = "/api/v1/catalog/products";
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    internal static WriteIntent Prepare(SessionSnapshot session, Guid deploymentEpoch, ProductEdit edit)
    {
        var (kind, method, route) = edit.Action switch
        {
            ProductWriteAction.Create => ("Catalog.products.Create", "POST", ProductRoute),
            ProductWriteAction.Update => ("Catalog.products.Update", "PUT", ProductRoute + "/{id}"),
            ProductWriteAction.SetActive => ("Catalog.products.SetActive", "PUT", ProductRoute + "/{id}/active"),
            _ => throw new ArgumentOutOfRangeException(nameof(edit))
        };
        var target = edit.Original?.Id;
        var version = edit.Original?.RowVersion;
        var proof = Fingerprint(kind, target, version, edit);
        var body = edit.Action == ProductWriteAction.SetActive
            ? JsonSerializer.SerializeToUtf8Bytes(new { isActive = edit.IsActive })
            : JsonSerializer.SerializeToUtf8Bytes(new { code = edit.Code, name = edit.Name, unit = edit.Unit });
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

    // Port of the pinned MasterWriteProtocol and CatalogRowVersion Product branches.
    // Length-prefixed strict UTF-8, tagged values, and signed little-endian Int32 target.
    private static string Fingerprint(string kind, int? target, string? version, ProductEdit edit)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Utf8);
        try
        {
            writer.Write(Protocol);
            writer.Write(kind);
            if (target.HasValue)
            {
                writer.Write((byte)2);
                writer.Write(target.Value);
                Text(VersionDomain);
                Text(version ?? throw new ArgumentException("Missing original rowversion.", nameof(edit)));
            }
            else
            {
                writer.Write((byte)0);
            }

            if (edit.Action == ProductWriteAction.SetActive)
            {
                writer.Write((byte)3);
                writer.Write(edit.IsActive);
            }
            else
            {
                Text(edit.Code);
                Text(edit.Name);
                Text(edit.Unit);
            }
            return Convert.ToHexStringLower(SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length)));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stream.GetBuffer().AsSpan(0, (int)stream.Length));
        }

        void Text(string value)
        {
            writer.Write((byte)1);
            writer.Write(value);
        }
    }
}
