using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace FootballManager.Api.PlanTokens;

/// <summary>
/// What the game held when a plan was made: the career loaded, today's date, and for some tools a fingerprint of what
/// they edit.
/// </summary>
/// <param name="Date">The game's date, yyyy-MM-dd.</param>
/// <param name="Detail">A hash of the state the plan reads beyond the date, or null when the date is all there is.</param>
/// <param name="Label">What <paramref name="Detail"/> covers, for the message when it changed ("the active tactic").</param>
/// <param name="Career">
/// A hash of the career loaded (the save's name, whether it's the investigation save, and the team managed), so a
/// plan made in one save can't be applied in another that happens to be on the same date.
/// </param>
public sealed record PlanState(string Date, string? Detail = null, string? Label = null, string? Career = null);

/// <summary>An issued token and when it stops being accepted.</summary>
public sealed record IssuedPlanToken(string Token, DateTimeOffset ExpiresAt);

public enum PlanTokenStatus
{
    Accepted,
    Malformed,
    Expired,
    AlreadyUsed,
    WrongTool,
    RequestChanged,
    StateChanged
}

/// <summary>The verdict on a token; <see cref="Message"/> says what went wrong, for the model reading the 409.</summary>
public sealed record PlanTokenVerdict(PlanTokenStatus Status, string? Message = null, int? Count = null, string? Plan = null)
{
    public bool Accepted => Status == PlanTokenStatus.Accepted;
}

/// <summary>
/// Binds an apply to the dry run that was shown. A dry run's token covers the tool, the normalized request and the
/// game's state at the time (see <see cref="PlanState"/>); applying redeems it, and any difference, the token being
/// past its time to live, or having been used already, refuses the write.
/// <para>
/// The token is <c>base64url(payload).base64url(HMAC-SHA256(payload))</c>, signed with a key made when the API starts,
/// so a token can't be forged or edited, and tokens stop working when the API restarts. The ids of the tokens already
/// used are kept in memory until they would have expired anyway. The token proves that what is applied is what was
/// shown; it isn't the user's consent.
/// </para>
/// </summary>
public sealed class PlanTokenService(IOptions<PlanTokenOptions> options, TimeProvider clock)
{
    private const int Version = 1;
    private const int MinTtlMinutes = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    // Token id to its expiry (unix seconds): used ones, kept until they expire.
    private readonly ConcurrentDictionary<string, long> _used = new();

    public TimeSpan Ttl => TimeSpan.FromMinutes(Math.Max(MinTtlMinutes, options.Value.TtlMinutes));

    public IssuedPlanToken Issue(string tool, string request, PlanState state, int? count, string? plan = null)
    {
        var expires = clock.GetUtcNow().Add(Ttl);

        var payload = new Payload
        {
            V = Version,
            Id = Guid.NewGuid().ToString("N"),
            Tool = tool,
            Request = request,
            Career = state.Career,
            Date = state.Date,
            Detail = state.Detail,
            Label = state.Label,
            Count = count,
            Plan = plan,
            Exp = expires.ToUnixTimeSeconds()
        };

        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
        return new IssuedPlanToken($"{Encode(bytes)}.{Encode(Sign(bytes))}", DateTimeOffset.FromUnixTimeSeconds(payload.Exp));
    }

    /// <param name="expectedCount">The apply's own count of players (expectedPlayers), when it sent one: it must be the dry run's.</param>
    public PlanTokenVerdict Redeem(string token, string tool, string request, PlanState state, int? expectedCount = null)
    {
        if (!TryRead(token, out var payload))
        {
            return new PlanTokenVerdict(PlanTokenStatus.Malformed,
                "The planToken isn't one this API issued (or the API was restarted since, which voids every token). " +
                "Run the dry run again and use the planToken it returns.");
        }

        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        Prune(now);

        if (payload.Exp <= now)
        {
            return new PlanTokenVerdict(PlanTokenStatus.Expired,
                $"The planToken expired ({Ttl.TotalMinutes:0} minutes after its dry run). Run the dry run again, show the user the plan and apply with the new planToken.");
        }

        if (_used.ContainsKey(payload.Id))
        {
            return new PlanTokenVerdict(PlanTokenStatus.AlreadyUsed,
                "The planToken was already used (by an apply that ran, even if it failed or was cancelled partway): a dry run's " +
                "plan is applied once. This call changed nothing. Check the game for what the earlier apply did, then run " +
                "the dry run again and show the user the new plan.");
        }

        if (!string.Equals(payload.Tool, tool, StringComparison.Ordinal))
        {
            return new PlanTokenVerdict(PlanTokenStatus.WrongTool,
                "The planToken belongs to another tool's dry run. Use the planToken this tool's own dry run returned.");
        }

        if (!string.Equals(payload.Request, request, StringComparison.Ordinal))
        {
            return new PlanTokenVerdict(PlanTokenStatus.RequestChanged,
                "The request differs from the one the dry run planned (apply and planToken aside, every argument must be the same). " +
                "Nothing was changed. Run the dry run again with these arguments and show the user the new plan.");
        }

        if (!string.Equals(payload.Career, state.Career, StringComparison.Ordinal))
        {
            return new PlanTokenVerdict(PlanTokenStatus.StateChanged,
                "Another save (or team) is loaded in the game than the one the dry run planned in. Nothing was changed. " +
                "Check get_game_status, then run the dry run again in the save the user means and show them the new plan.");
        }

        if (!string.Equals(payload.Date, state.Date, StringComparison.Ordinal))
        {
            return new PlanTokenVerdict(PlanTokenStatus.StateChanged,
                $"The game's date changed since the dry run ({payload.Date}, now {state.Date}). Nothing was changed. " +
                "Run the dry run again and show the user the new plan.");
        }

        if (!string.Equals(payload.Detail, state.Detail, StringComparison.Ordinal))
        {
            return new PlanTokenVerdict(PlanTokenStatus.StateChanged,
                $"{Capitalize(state.Label ?? payload.Label ?? "The game state the plan read")} changed in the game since the dry run. " +
                "Nothing was changed. Run the dry run again and show the user the new plan.");
        }

        if (expectedCount is { } count && payload.Count is { } planned && count != planned)
        {
            return new PlanTokenVerdict(PlanTokenStatus.RequestChanged,
                $"expectedPlayers ({count}) differs from the {planned} players the dry run showed. Nothing was changed. " +
                "Leave expectedPlayers out (the planToken carries the count), or run the dry run again.");
        }

        // Last, and atomic: of two applies with the same token, one wins.
        if (!_used.TryAdd(payload.Id, payload.Exp))
        {
            return new PlanTokenVerdict(PlanTokenStatus.AlreadyUsed,
                "The planToken was already used (by an apply that ran, even if it failed or was cancelled partway): a dry run's " +
                "plan is applied once. This call changed nothing. Check the game for what the earlier apply did, then run " +
                "the dry run again and show the user the new plan.");
        }

        return new PlanTokenVerdict(PlanTokenStatus.Accepted, Count: payload.Count, Plan: payload.Plan);
    }

    private bool TryRead(string token, out Payload payload)
    {
        payload = default!;
        var parts = token.Trim().Split('.');

        if (parts.Length != 2 || Decode(parts[0]) is not { } bytes || Decode(parts[1]) is not { } signature
            || !CryptographicOperations.FixedTimeEquals(Sign(bytes), signature))
        {
            return false;
        }

        try
        {
            var read = JsonSerializer.Deserialize<Payload>(bytes, Json);

            if (read is not { V: Version, Id.Length: > 0 })
            {
                return false;
            }

            payload = read;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private void Prune(long now)
    {
        foreach (var (id, expires) in _used)
        {
            if (expires <= now)
            {
                _used.TryRemove(id, out _);
            }
        }
    }

    private byte[] Sign(byte[] bytes) => HMACSHA256.HashData(_key, bytes);

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[]? Decode(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');

        try
        {
            return Convert.FromBase64String(padded);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private sealed class Payload
    {
        public int V { get; set; }
        public string Id { get; set; } = string.Empty;
        public string Tool { get; set; } = string.Empty;
        public string Request { get; set; } = string.Empty;
        public string? Career { get; set; }
        public string Date { get; set; } = string.Empty;
        public string? Detail { get; set; }
        public string? Label { get; set; }
        public int? Count { get; set; }
        public string? Plan { get; set; }
        public long Exp { get; set; }
    }
}
