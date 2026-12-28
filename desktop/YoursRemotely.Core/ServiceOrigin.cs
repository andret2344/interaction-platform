namespace YoursRemotely.Core;

/// <summary>One service for browser navigation, invitations, HTTP and WebSocket traffic.</summary>
public static class ServiceOrigin
{
    public static Uri Production { get; } = LoadProduction();
    public static Uri Current { get; } = Select();
    public static string Authority => Current.GetLeftPart(UriPartial.Authority);

    private static Uri LoadProduction()
    {
        using var stream = typeof(ServiceOrigin).Assembly.GetManifestResourceStream("service-origin.txt")
            ?? throw new InvalidDataException("Missing service configuration");
        using var reader = new StreamReader(stream);
        var uri = DeviceApi.Origin(reader.ReadToEnd().Trim());
        if (uri.Scheme != Uri.UriSchemeHttps || uri.IsLoopback)
            throw new InvalidDataException("An HTTPS service is required");
        return uri;
    }

    private static Uri Select()
    {
#if DEBUG || YOURS_REMOTELY_REVIEW
        // A test proxy may simulate loss of connectivity on a disposable loopback port.
        return Loopback(Environment.GetEnvironmentVariable("IP_TEST_DESKTOP_ORIGIN") ?? "http://127.0.0.1:5173");
#else
        return Production;
#endif
    }

    internal static Uri Loopback(string value)
    {
        var uri = DeviceApi.Origin(value);
        if (uri.Host is not ("127.0.0.1" or "localhost"))
            throw new ArgumentException("Expected a local test endpoint");
        return uri;
    }

    public static Uri Web(string path)
    {
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.Contains('\\') ||
            !Uri.TryCreate(Current, path, out var uri) || uri.GetLeftPart(UriPartial.Authority) != Authority)
            throw new ArgumentException("Expected a service path");
        return uri;
    }
}
