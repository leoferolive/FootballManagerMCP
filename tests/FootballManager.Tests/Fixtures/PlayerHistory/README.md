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

Added on 2026-12-09 (FM27 27.2.0, same save, only GETs; names anonymised like the rest, the `Fee` field is new in `EntryProperties`):

| Fixture | Read |
|---|---|
| `duda-career.json`, `duda-league-seasons.json` | a player of the user's squad with a paid transfer: `Fee` 17695 beside "110m R$" (2027), 0 beside "Livre", -1 with no transfer. First 8 entries of 26 |
| `edgar-career.json`, `edgar-league-seasons.json` | a player of the user's club on loan at another club (`Club.PlayersOutOnLoan[UniqueId=...]`): `Fee` 5330 beside "Empréstimo - 33m R$", 0 beside a plain "Empréstimo", -1 with none |
| `hidden-career.json` | a player of another club with `ScoutingKnowledgeLevel` 0 and `CanViewCareerStats` false: null totals and `"-"`, and an empty season list |

Unit of `Fee`: 17695 raw against 110 000 R$ and 5330 against 33 000 R$ give 6.22 and 6.19 R$ per unit, the same rate as the wages (27 / 4.33 = 6.2), so the raw
number is pounds sterling. The "m" of the game text is "mil" (thousand) in pt-PT. `GuaranteedFee` and `PotentialFee` equal `Fee` in a paid transfer and are -1 elsewhere; their meaning is not established, so they are not read.
