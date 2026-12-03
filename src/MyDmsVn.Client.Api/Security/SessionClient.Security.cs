using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using MyDmsVn.Client.Api.Capabilities;
using MyDmsVn.Client.Api.Security;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : ISecurityApi
{
    private const string SecurityPath = "/api/v1/security/";

    Task<IReadOnlyList<SecurityUser>> ISecurityApi.ReadUsersAsync(SessionSnapshot session,
        CancellationToken cancellationToken) =>
        ReadSecurityAsync(session, "users", SecurityReadCodec.Users, cancellationToken);

    Task<IReadOnlyList<SecurityRole>> ISecurityApi.ReadRolesAsync(SessionSnapshot session,
        CancellationToken cancellationToken) =>
        ReadSecurityAsync(session, "roles", SecurityReadCodec.Roles, cancellationToken);

    Task<SecurityPermissionCatalog> ISecurityApi.ReadPermissionCatalogAsync(SessionSnapshot session,
        CancellationToken cancellationToken) =>
        ReadSecurityAsync(session, "permissions/catalog", SecurityReadCodec.Catalog, cancellationToken);

    Task<bool> ISecurityApi.CheckPermissionAsync(SessionSnapshot session, string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 100 || key.Contains('\0'))
            throw new ArgumentException("Invalid Security permission key.", nameof(key));

        return ReadSecurityAsync(session, "permissions/check?key=" + Uri.EscapeDataString(key),
            data => SecurityReadCodec.Permission(data, key), cancellationToken);
    }

    Task<OperationCapabilityContext?> ISecurityApi.ReadOperationContextAsync(SessionSnapshot session,
        CancellationToken cancellationToken) =>
        ReadBoundOperationAsync<OperationCapabilityContext?>(session, async (scope, lease, token) =>
        {
            try
            {
                return await SendAsync(scope, HttpMethod.Get, "/api/v2/operations/context", OperationContextCodec.Master,
                    token, lease.Token, header: new(MasterHeader, MasterProtocol)).ConfigureAwait(false);
            }
            catch (ClientApiException error) when (error is { HttpStatus: 503, Code: "Operation.Unavailable" }
                or { HttpStatus: 404, Code: "NotFound" })
            {
                return null;
            }
        }, cancellationToken);

    Task<SecurityImportPreview> ISecurityApi.PreviewImportAsync(SessionSnapshot session, SecurityTarget target,
        int targetId, string json, CancellationToken cancellationToken)
    {
        SecurityWriteCodec.ValidateImport(target, targetId, json);
        return ReadBoundOperationAsync(session, async (scope, lease, token) =>
        {
            byte[] body = JsonSerializer.SerializeToUtf8Bytes(new { targetType = (int)target, targetId, json });
            try
            {
                using var content = new ByteArrayContent(body);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                return await SendAsync(scope, HttpMethod.Post, SecurityPath + "import/preview",
                    data => SecurityReadCodec.Preview(data, target, targetId), token, lease.Token,
                    content, singleAttempt: true).ConfigureAwait(false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(body);
            }
        }, cancellationToken);
    }

    WriteIntent ISecurityApi.PrepareWrite(SessionSnapshot session, Guid deploymentEpoch, SecurityEdit edit) =>
        SecurityWriteCodec.Prepare(session, deploymentEpoch, edit);

    private Task<T> ReadSecurityAsync<T>(SessionSnapshot session, string path, Func<JsonElement, T> decode,
        CancellationToken cancellationToken) =>
        ReadBoundOperationAsync(session, (scope, lease, token) =>
            SendAsync(scope, HttpMethod.Get, SecurityPath + path, decode, token, lease.Token), cancellationToken);
}
