namespace FootballManager.Tests;

/// <summary>
/// Tests that take the API's one-request-at-a-time gate, which is static and so shared by the whole process: xUnit
/// runs the classes of a collection one after the other, not in parallel.
/// </summary>
[CollectionDefinition(Name)]
public sealed class GameGateCollection
{
    public const string Name = "GameGate";
}
