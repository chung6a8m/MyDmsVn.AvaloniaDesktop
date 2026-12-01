using System.Net;
using System.Net.Http.Json;

namespace MyDmsVn.Client.Contracts.Tests.Harness;

internal enum AuthAction { Login, Refresh, Logout }
internal sealed record LoginInput(string Username, string Password);

internal static class AuthRequestFactory
{
    public static HttpRequestMessage Create(Uri origin, AuthAction action, LoginInput? login)
    {
        string authority = Authority(origin);
        if ((action == AuthAction.Login) != (login != null))
            throw new ArgumentException("Only login takes credentials.", nameof(login));

        string route = action switch
        {
            AuthAction.Login => "login",
            AuthAction.Refresh => "refresh",
            AuthAction.Logout => "logout",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, "/api/v1/auth/" + route));
        request.Headers.Add("Origin", authority);
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        if (login != null)
            request.Content = JsonContent.Create(login);
        return request;
    }

    internal static string Authority(Uri origin)
    {
        if (!origin.IsAbsoluteUri || origin.Scheme != Uri.UriSchemeHttps || origin.AbsolutePath != "/"
            || origin.UserInfo.Length != 0 || origin.Query.Length != 0 || origin.Fragment.Length != 0)
            throw new ArgumentException("Expected a canonical HTTPS origin.", nameof(origin));
        return origin.GetLeftPart(UriPartial.Authority);
    }
}

// The inner handler owns this session's cookies. Even a host-only cookie can
// travel across ports unless the request is checked before the inner send.
internal sealed class OriginBoundHandler : DelegatingHandler
{
    private readonly string authority;
    public OriginBoundHandler(Uri origin, HttpClientHandler transport) : base(transport)
    {
        authority = AuthRequestFactory.Authority(origin);
        transport.UseCookies = true;
        transport.CookieContainer = new CookieContainer();
        transport.AllowAutoRedirect = false;
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken token)
    {
        RequireSameOrigin(request);
        return base.Send(request, token);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        RequireSameOrigin(request);
        return base.SendAsync(request, token);
    }

    private void RequireSameOrigin(HttpRequestMessage request)
    {
        var uri = request.RequestUri;
        if (uri is not { IsAbsoluteUri: true } || uri.UserInfo.Length != 0
            || uri.GetLeftPart(UriPartial.Authority) != authority)
            throw new InvalidOperationException("Session request targets a different origin.");
    }
}
