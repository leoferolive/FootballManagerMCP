using System.Net;
using System.Runtime.InteropServices;

namespace FootballManager.Plugin.Http;

// Where the bridge listens and which Host it answers, with nothing of the game in it (also compiled into the test
// project). http.sys used to decide both:
//
//   Windows: loopback only, with or without a token. To reach it from another machine, a proxy on this one
//   (`tailscale serve`) connects from loopback.
//   Wine/Proton: http.sys listened on every IPv4 address whatever the prefix said, and the Steam Deck setup relies on
//   it (the API connects straight to the Deck's address). Kept only when a usable token protects it; without one the
//   bridge now listens on loopback alone, where before it accepted the connection and answered 403.
internal static class BridgeAddresses
{
    public static IReadOnlyList<IPEndPoint> ToListen(int port, bool hasUsableToken, bool isWine) =>
    [
        new IPEndPoint(hasUsableToken && isWine ? IPAddress.Any : IPAddress.Loopback, port),

        // "localhost" may resolve to ::1 first. IPv6 is never opened beyond loopback, as before.
        new IPEndPoint(IPAddress.IPv6Loopback, port),
    ];

    // A web page that points its own domain at this machine (DNS rebinding) arrives with that domain as the Host, so
    // only names it can't own are answered: localhost and the loopback addresses. The API sends localhost:<port>
    // even to a remote bridge (HostHeader).
    public static bool IsAllowedHost(string host, int port)
    {
        var suffix = $":{port}";
        var name = host.EndsWith(suffix, StringComparison.Ordinal) ? host[..^suffix.Length] : host;

        return name.Equals("localhost", StringComparison.OrdinalIgnoreCase) || name is "127.0.0.1" or "[::1]";
    }

    // Wine's ntdll has an export of its own that Windows' doesn't.
    public static bool IsWine()
    {
        return OperatingSystem.IsWindows()
               && NativeLibrary.TryLoad("ntdll.dll", out var ntdll)
               && NativeLibrary.TryGetExport(ntdll, "wine_get_version", out _);
    }
}
