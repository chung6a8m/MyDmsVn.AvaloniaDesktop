namespace MyDmsVn.Client.Core.Session;

public sealed record ConnectionProfile
{
    private ConnectionProfile(string name, Uri origin)
    {
        Name = name;
        Origin = origin;
    }

    public string Name { get; }
    public Uri Origin { get; }

    public static ConnectionProfile Create(string name, string origin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(origin);
        string input = origin.Trim();
        const string prefix = "https://";
        if (!input.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw InvalidOrigin();
        string authority = input[prefix.Length..].TrimEnd('/');
        if (authority.Length == 0 || input.Length - prefix.Length - authority.Length > 1
            || authority.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) || authority.IndexOfAny(['/', '\\', '?', '#', '@', '%']) >= 0
            || !Uri.TryCreate(input, UriKind.Absolute, out var uri)
            || uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
            throw InvalidOrigin();

        // Canonicalize IDNs and default ports. DNS root dots are aliases of the same host.
        var canonical = new UriBuilder(Uri.UriSchemeHttps, uri.IdnHost.TrimEnd('.'), uri.IsDefaultPort ? -1 : uri.Port);
        return new(name.Trim(), canonical.Uri);
    }

    private static ArgumentException InvalidOrigin() => new("Expected a canonical HTTPS origin.", "origin");
}
