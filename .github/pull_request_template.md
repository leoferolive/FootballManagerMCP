## Summary

<!-- What it adds or fixes, and the issue it closes ("Closes #…"). -->

## Testing

<!-- The `dotnet test` result, and what you tried in the game: which game version, and in which display language (pt-PT is the reference). -->

## Checklist

- [ ] Built and tested with `-p:SkipDeploy=true` (nothing was copied into the game folder), and `dotnet format --verify-no-changes` passes.
- [ ] `dotnet test tests/FootballManager.Tests` passes, with tests for new logic that runs without the game.
- [ ] Works whatever language the game runs in: no logic compares the game's text (names, labels, notes, placeholders,
      position codes such as "DCD" or "MDCD (MAA)"). If the code reads any of it, the Testing section says which and
      why it still works in another language.
- [ ] Writes to the game reuse the game's records and follow the UI sequence; nothing is hand-built through `/native`.
- [ ] Follows the code around it: Mapster for every mapping, one type per file, braces on every `if`, comments that
      say what the game does and why.
