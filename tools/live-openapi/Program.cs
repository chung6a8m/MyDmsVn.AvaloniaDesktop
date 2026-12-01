using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using MyDmsVn.Server.HttpHost;

const string documentPath = "/openapi/v1-native.json";
var output = Path.GetFullPath(args.Single());

using var caKey = RSA.Create(2048);
var caRequest = new CertificateRequest("CN=AD-00A loopback CA", caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
caRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
caRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
var now = DateTimeOffset.UtcNow;
using var authority = caRequest.CreateSelfSigned(now.AddMinutes(-10), now.AddHours(2));

using var serverKey = RSA.Create(2048);
var serverRequest = new CertificateRequest("CN=localhost", serverKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
var san = new SubjectAlternativeNameBuilder();
san.AddDnsName("localhost");
serverRequest.CertificateExtensions.Add(san.Build());
serverRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
serverRequest.CertificateExtensions.Add(new X509KeyUsageExtension(
    X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
serverRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, true));
using var signed = serverRequest.Create(authority, now.AddMinutes(-5), now.AddHours(1), RandomNumberGenerator.GetBytes(16));
using var withKey = signed.CopyWithPrivateKey(serverKey);
// Re-import in memory so Schannel can use the generated key on Windows.
var pfx = withKey.Export(X509ContentType.Pfx);
using var certificate = X509CertificateLoader.LoadPkcs12(pfx, "");
CryptographicOperations.ZeroMemory(pfx);

using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false };
handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy
{
    TrustMode = X509ChainTrustMode.CustomRootTrust,
    RevocationMode = X509RevocationMode.NoCheck // This ephemeral, process-local CA has no revocation service.
};
handler.SslOptions.CertificateChainPolicy.CustomTrustStore.Add(authority);
using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
var development = await Probe("Development", HttpStatusCode.OK);
var production = await Probe("Production", HttpStatusCode.NotFound);

var raw = await development.Response.Content.ReadAsByteArrayAsync();
using (development.Response)
using (production.Response)
{
    if (development.Response.Content.Headers.ContentType?.MediaType != "application/json")
        throw new InvalidDataException("Development did not return OpenAPI JSON.");
    await File.WriteAllBytesAsync(Path.Combine(output, "v1-native.json"), raw);
    var evidence = new
    {
        developmentUrl = development.Url,
        developmentStatus = (int)development.Response.StatusCode,
        productionUrl = production.Url,
        productionStatus = (int)production.Response.StatusCode,
        capturedAt = development.At,
        runtime = Environment.Version.ToString(),
        flags = new { desktopApiEnabled = development.DesktopApiEnabled },
        backendAssembly = typeof(NativeApiRegistration).Assembly.GetName().Name + ".dll",
        backendAssemblySha256 = Digest(typeof(NativeApiRegistration).Assembly.Location),
        harnessAssemblySha256 = Digest(System.Reflection.Assembly.GetExecutingAssembly().Location)
    };
    await File.WriteAllBytesAsync(Path.Combine(output, "probe.json"), JsonSerializer.SerializeToUtf8Bytes(evidence));
}

async Task<(string Url, HttpResponseMessage Response, DateTimeOffset At, bool DesktopApiEnabled)> Probe(string environment, HttpStatusCode expected)
{
    // Same route composition as the pinned Vps10OpenApiAndFeatureGateTests, over TLS.
    var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
    {
        ApplicationName = typeof(NativeApiRegistration).Assembly.GetName().Name,
        EnvironmentName = environment,
        ContentRootPath = output,
        Args = []
    });
    builder.Configuration.Sources.Clear();
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0,
        endpoint => endpoint.UseHttps(certificate)));
    builder.Services.AddVps10NativeApi();
    builder.Services.AddSingleton(new WebHostOptions("https://localhost", "https://localhost", "probe", "probe",
        new Dictionary<string, byte[]> { ["probe"] = RandomNumberGenerator.GetBytes(32) }));
    await using var app = builder.Build();
    NativeEndpointRoutes.Map(app);
    NativeApiRegistration.MapNativeOpenApi(app);
    NativeEndpointRoutes.MapFallback(app);
    await app.StartAsync();

    var origin = app.Services.GetRequiredService<IServer>()
        .Features.Get<IServerAddressesFeature>()!.Addresses.Single();
    var url = new UriBuilder(origin) { Host = "localhost", Path = documentPath }.Uri.AbsoluteUri;
    using var message = new HttpRequestMessage(HttpMethod.Get, url);
    message.Headers.Host = "localhost";
    var reply = await client.SendAsync(message);
    if (reply.StatusCode != expected)
    {
        var status = (int)reply.StatusCode;
        reply.Dispose();
        throw new InvalidDataException($"{environment} returned {status}; expected {(int)expected}.");
    }
    Console.WriteLine($"{environment} HTTPS GET {documentPath} -> {(int)reply.StatusCode}");
    return (url, reply, DateTimeOffset.UtcNow, app.Services.GetRequiredService<WebHostOptions>().DesktopApiEnabled);
}

static string Digest(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
