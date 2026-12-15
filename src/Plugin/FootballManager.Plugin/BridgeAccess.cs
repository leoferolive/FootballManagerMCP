using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace FootballManager.Plugin;

// Who may talk to the bridge, with nothing of the game in it (also compiled into the test project).
//
// With a token set ([Bridge] Token, at least MinTokenLength characters) every request needs it in the X-MCPFM-Token
// header, whatever its origin: this is what makes it safe to expose the bridge on a network (for instance behind
// `tailscale serve`, whose proxy connects from loopback, so loopback alone proves nothing there).
// With no usable token the bridge only answers loopback peers, which closes the 0.0.0.0 exposure under Wine/Proton.
internal static class BridgeAccess
{
    public const string TokenHeader = "X-MCPFM-Token";
    public const int MinTokenLength = 24;

    public enum Decision
    {
        Allowed,
        Unauthorized,
        NotLoopback,
    }

    // A token that is set but too short is not trusted: the bridge falls back to loopback-only (and the plugin logs why).
    public static bool IsUsableToken(string? token) => !string.IsNullOrEmpty(token) && token.Length >= MinTokenLength;

    public static bool IsTooShort(string? token) => !string.IsNullOrEmpty(token) && token.Length < MinTokenLength;

    public static Decision Decide(string? configuredToken, string? presentedToken, IPAddress? remote)
    {
        if (!IsUsableToken(configuredToken))
        {
            return remote is not null && IPAddress.IsLoopback(Unmap(remote)) ? Decision.Allowed : Decision.NotLoopback;
        }

        if (presentedToken is null)
        {
            return Decision.Unauthorized;
        }

        // Both sides hashed, so the comparison takes the same time whatever the presented length (as the MCP bearer check).
        return CryptographicOperations.FixedTimeEquals(Hash(configuredToken!), Hash(presentedToken))
            ? Decision.Allowed
            : Decision.Unauthorized;
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private static IPAddress Unmap(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
