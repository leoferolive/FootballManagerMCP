namespace McpServer.Tools;

/// <summary>
/// What the write tools share about the dry run's plan token: the sentence in their descriptions, the argument's
/// description and the query string that carries it to the API. The API checks it (the MCP server only passes it on),
/// so Claude Code and Claude Desktop, each with its own MCP process, get the same checks.
/// </summary>
public static class PlanTokenQuery
{
    /// <summary>The sentence the write tools add to their descriptions.</summary>
    public const string ApplyNote = " To apply, call again with apply=true and the planToken the dry run returned, every " +
                                    "other argument unchanged. The apply is refused (409) when the request or the game " +
                                    "changed since the dry run (the game's date; for set_tactic the tactic being edited, " +
                                    "for set_training the schedule and the players' training), when the token expired (10 " +
                                    "minutes) or when it was already used: nothing is then written, so run the dry run again " +
                                    "and show the user the new plan. The token ties the apply to the plan that was shown; it " +
                                    "is not the user's agreement, which only the user gives.";

    /// <summary>The planToken argument's description.</summary>
    public const string ArgumentDescription = "Needed with apply=true: the planToken the dry run returned, with every " +
                                              "other argument as it was in the dry run.";

    /// <summary>The query string: apply, and the token when applying.</summary>
    public static string Of(bool apply, string? planToken)
    {
        var query = $"apply={apply.ToString().ToLowerInvariant()}";

        return apply && !string.IsNullOrWhiteSpace(planToken) ? $"{query}&planToken={Uri.EscapeDataString(planToken.Trim())}" : query;
    }
}
