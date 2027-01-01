namespace FootballManager.Plugin.Http;

// A request the server answers itself, with this status, without handing it to the bridge.
internal sealed class RequestRefusedException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}
