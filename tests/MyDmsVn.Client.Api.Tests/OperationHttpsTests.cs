using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Tests;

public sealed class OperationHttpsTests
{
    [Fact]
    public async Task Lost_ACK_does_not_retransmit_the_mutation_over_HTTPS()
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var token = deadline.Token;
        using var certificate = CreateCertificate();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        int mutations = 0;
        int refreshes = 0;
        string origin = $"https://127.0.0.1:{port}";
        var host = ServeAsync();
        try
        {
            using var client = new SessionClient(cookies => new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = true,
                CookieContainer = cookies,
                UseProxy = false,
                // This test trusts only its ephemeral loopback leaf.
                ServerCertificateCustomValidationCallback = (_, leaf, _, errors) =>
                    leaf?.Thumbprint == certificate.Thumbprint
                    && (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == SslPolicyErrors.None
            });
            var session = await client.LoginAsync(ConnectionProfile.Create("Loopback", origin), "synthetic", "inert", token);
            var pending = new PendingOperation(origin, "web5-resolution-v1", Guid.NewGuid(), 42, Guid.NewGuid(),
                new string('a', 64), "Sales.Post", "POST", "/api/v1/sales-receipts/{saleId}/post", 7);

            var error = await Assert.ThrowsAsync<ClientApiException>(() => ((IOperationMutationApi)client)
                .DispatchOnceAsync(session, pending, """{"expectedVersion":"AAAAAAAAAAE="}"""u8.ToArray(), "AAAAAAAAAAE=", token));

            Assert.Equal(ApiFailure.Network, error.Failure);
            Assert.Equal(1, Volatile.Read(ref mutations));
            Assert.Equal(0, Volatile.Read(ref refreshes));
            await client.LogoutAsync(token);
        }
        finally
        {
            await deadline.CancelAsync();
            await host;
        }

        async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    using var connection = await listener.AcceptTcpClientAsync(token);
                    using var tls = new SslStream(connection.GetStream());
                    await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, token);
                    using var reader = new StreamReader(tls, Encoding.ASCII, leaveOpen: true);
                    string start = await reader.ReadLineAsync(token)
                        ?? throw new IOException("Expected HTTP request line.");
                    string[] requestLine = start.Split(' ', 3);
                    int length = 0;
                    while (await reader.ReadLineAsync(token) is { Length: > 0 } header)
                    {
                        const string contentLength = "Content-Length:";
                        if (header.StartsWith(contentLength, StringComparison.OrdinalIgnoreCase))
                            length = int.Parse(header[contentLength.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture);
                    }
                    if (length > 0)
                    {
                        var body = new char[length];
                        if (await reader.ReadBlockAsync(body.AsMemory(), token) != length)
                            throw new IOException("Expected complete HTTP request body.");
                    }

                    if (requestLine is ["POST", "/api/v1/sales-receipts/7/post", "HTTP/1.1"])
                    {
                        Interlocked.Increment(ref mutations);
                        // The listener has received the entire mutation. End TLS before writing ACK.
                        await tls.ShutdownAsync();
                        continue;
                    }

                    if (requestLine[1] == "/api/v1/auth/refresh")
                        Interlocked.Increment(ref refreshes);

                    string response = requestLine[1] switch
                    {
                        "/api/v1/auth/login" or "/api/v1/auth/refresh" =>
                            """{"accessToken":"test","expiresAtUtc":"2030-01-01T00:00:00Z","user":{"userId":42,"username":"synthetic","displayName":"Synthetic user"}}""",
                        "/api/v1/auth/me" => """{"userId":42,"username":"synthetic","displayName":"Synthetic user"}""",
                        "/api/v1/auth/logout" => "{}",
                        _ when requestLine[1].StartsWith("/api/v1/auth/capabilities?", StringComparison.Ordinal) =>
                            """{"read":true,"write":true,"post":true}""",
                        _ => throw new InvalidOperationException("Unexpected HTTPS fixture request.")
                    };
                    byte[] payload = Encoding.ASCII.GetBytes("{\"data\":" + response + "}");
                    string headers = $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n";
                    await tls.WriteAsync(Encoding.ASCII.GetBytes(headers), token);
                    await tls.WriteAsync(payload, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=127.0.0.1", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        byte[] bundle = generated.Export(X509ContentType.Pkcs12);
        try
        {
            // Schannel needs a key container for server authentication. The loader owns
            // its lifetime and no certificate is added to the machine trust store.
            return X509CertificateLoader.LoadPkcs12(bundle, null, X509KeyStorageFlags.DefaultKeySet);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bundle);
        }
    }
}
