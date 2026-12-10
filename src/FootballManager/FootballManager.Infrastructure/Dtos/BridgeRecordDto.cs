namespace FootballManager.Infrastructure.Dtos;

/// <summary>
/// One record's answer from the plugin: the requested property paths with their values, the paths the game didn't
/// answer in time, and the ones it rejected.
/// </summary>
internal sealed class BridgeRecordDto<TValues> where TValues : new()
{
    /// <summary>The record read, e.g. the player of a squad row.</summary>
    public BridgeReferenceDto? Source { get; set; }

    /// <summary>The context values this item was read with, when the request fanned out over one (each=Name:from:to).</summary>
    public Dictionary<string, long>? Context { get; set; }

    public TValues Values { get; set; } = new();
    public List<string>? Pending { get; set; }
    public Dictionary<string, string>? Errors { get; set; }
}
