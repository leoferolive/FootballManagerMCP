namespace FootballManager.Tests;

/// <summary>
/// Tests that drive the API and want it to themselves. The one-request-at-a-time gate is per API host, so this is no
/// longer needed to keep hosts from contending for it; xUnit
/// runs the classes of a collection one after the other, not in parallel.
/// </summary>
[CollectionDefinition(Name)]
public sealed class GameGateCollection
{
    public const string Name = "GameGate";
}
