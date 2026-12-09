# Player history fixtures

Answers of the MCPFM plugin that `PlayerHistoryBridgeClientTests` replays: the raw JSON of GETs on a running game
(read-only; nothing was written), with the same paths and property lists `PlayerHistoryBridgeClient` asks for
(`HistoryConstants`).

- Captured on 2026-12-06: Football Manager 27 27.1.1.2511875, MCPFM Bridge plugin 0.13.1, game language pt-PT.
- The save is a Brazilian lower-league club ("Real Vilanova"). **Player, club and competition names come from the game's
  database; they are not anonymised.**
- Trimmed: the `source` of every record (save-specific record ids). Nothing was added or re-shaped; values are as the
  game gave them (including the `"-"` of a season without matches, and a career total sent as text, `"4"`).
- `Fixtures/` was captured with `contexts=true`, the base of each path being a player reached from the user's manager
  (`root=Human`).

| Fixture | GET on :5121 (`root=Human&contexts=true`) |
|---|---|
| `hugo-career.json` | `base=Club.MainTeam.Players[UniqueId=2000100411]`, props = `HistoryConstants.PlayerProperties` |
| `hugo-league-seasons.json` | `list=<Hugo>.CareerStatsPerSeasonLeagueOnly`, props = `HistoryConstants.EntryProperties` |
| `hugo-all-identities.json` | `list=<Hugo>.CareerStatsPerSeason`, props = `SeasonYear,Team.Name` |
| `hugo-entry0-competitions.json` | `list=<Hugo>.CareerStatsPerSeason[0].SeasonStats`, props = `HistoryConstants.LineStats` (current season, Real Vilanova) |
| `hugo-entry2-competitions.json` | the same for `[2]` (a loan at another club with no matches: every figure `"-"`) |
| `other-career.json`, `other-league-seasons.json` | the same two reads for a player of another club of the league (`Club.MainTeam.Division.TeamList[1].Players[UniqueId=19360960]`), 16 entries over 12 years, two of them across two calendar years (`"26-27"`) |

Not captured live: a player whose career the game hides (`CanViewCareerStats` false); its test builds the answer by hand.
