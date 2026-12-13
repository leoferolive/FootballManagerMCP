# Live match fixtures

Answers of the MCPFM plugin during a real match that `LiveMatchTests` replays (`get_live_match`, #36). Captured on
2026-12-07 with plain GETs on :5121 against a running game: Football Manager 27 27.1.1.2511875, MCPFM Bridge plugin
0.14.0, game language pt-PT. **The data is real, but anonymised:** every player, club, stadium and competition name was
replaced by an invented one (the same real name always became the same invented one, and the two different players
that share a name stay two players with the same name), and the database ids (`uid`, `Index`, team and record ids)
were replaced by fake ones. Numbers of the match (minutes, stats, position masks, squad numbers) are untouched.

The `harvest-*` files are three collections over the match, made by one script that read each item one by one; they
are the game's values, grouped by what was read, not raw `/get` bodies:

- `match`: the values of `GET /get?root=Match&props=MatchTime,MatchTimeWithoutAddedTime,MatchStatePeriod,MatchCurrentTimeSlice,MatchHomeScore,MatchAwayScore,MatchScore,MatchIsLive,HomeShots,AwayShots,HomeShotsOnTarget,AwayShotsOnTarget,HomeExpectedGoals,AwayExpectedGoals,HomeCorners,AwayCorners,HomeFouls,AwayFouls,HomePossession,AwayPossession,GoalscorersString,MatchInjuryTime`
  (the stale `HomePossession` 50/50, `HomeShots` 0... are why the tool sums the players' numbers instead).
- `matchplayers[i]` (46, home side first): `GET /get?root=Match&base=MatchPlayers[i].player&props=Person.Name,Person.ShortName,SquadNumber,Condition,ConditionString,Sharpness,Morale,MatchRating,IsSub,IsCaptain,IsGoalkeeper,Position,PositionRole,Goals,Assists,YellowCardedInMatch,RedCardedInMatch,MatchWasSubbedOn,MatchWasSubbedOff,CameOnMinute,CameOffMinute,MatchInjuryType,Performance,PlayerStatus`
  (`pending` lists what the game didn't answer: `Person.ShortName`, `IsGoalkeeper`, `Position`, `PositionRole`, `MatchWasSubbedOff`, `PlayerStatus`).
- `HomeStats[i]` / `AwayStats[i]` (23 each): `GET /get?root=Match&base=MatchHomeTeamPlayers[i]&props=Player.Name,Position,SquadNumber,TotalRating,TotalShots,ShotsOnTarget,ExpectedGoals,PassAttempts,PassCompleted,KeyPasses,Goals,Assists,FoulsMade,FoulsAgainst,TackleAttempts,TackleCompleted,Interceptions,PossessionLost,PossessionWon,Corners,DistanceRan,MatchTime,YellowCardedInMatch,RedCardedInMatch,PlayerTeamSelectionIndex,SavesHeld,TotalSaves`
  (and `MatchAwayTeamPlayers[i]`).

| Fixture | When | Notes |
|---|---|---|
| `harvest-minute-25.json` | 25:27, first half, 0 - 1 | |
| `harvest-half-time.json` | 45:00, half time, 0 - 2 | |
| `harvest-minute-55.json` | 55:26, second half, 2 - 2 | two substitutions on the away side (minutes 48 and 49), two yellow cards |
| `match-wide.json` | 24:24, first half | a raw `GET /get?root=Match&props=...` body: the context (competition, stadium, kick-off, weather, human side, league positions) |
| `matchplayer-one.json` | first half | a raw `GET /get?root=Match&base=MatchPlayers[0].player&props=...` body |

The harvest files were written by the capture script in the game's code page; they are re-encoded here as UTF-8 and
otherwise untouched. No `source.ids` were kept in the harvests.

## What the tests synthesise

Nothing was captured of the **list** reads the client makes (`GET /get?root=Match&list=MatchPlayers&props=player.Person.Name,...`,
`list=MatchHomeTeamPlayers`, `list=MatchAwayTeamPlayers`), nor of `GET /get?root=game&props=IsDuringMatch` (the discovery
only saw the value `true` in `/bindings`). `LiveMatchTests` builds those answers from these fixtures in the plugin's
documented shape (`{"count":n,"items":[{"values":{...}}]}`, the match players' values under `player.`) and also replays the one-by-one
reads, which are exactly the captured ones. Whether the game answers the list reads is the first thing to check live (see the
issue's checklist).

## `match-tactic.json` (#143)

The tactic in use in a match, assembled from plain GETs on :5121 during a live match (2026-12-10, first half, FM27 27.2.0, game
language pt-PT), all `GET /get?root=Match&base=Tactic&contexts=true`: `whole` (`props=Mentality,MentalityString,Name,SubsRemaining,StoppagesRemaining`),
`formation` (`ctx=InPossession:true|false&props=FormationName,Formation`), `lineup` (`ctx=InPossession:true|false&each=TeamSelectionIndex:0:10&props=PlayerFromTeamSelectionIndex.Name,PositionValue,RoleValue`;
the out-of-possession read gave no names, so the in-possession ones are repeated: same eleven) and `teamInstructions`
(`each=TeamInstructionId:0:30&props=SelectedTeamInstructionOption`). Without `contexts=true` the game answers none of it; it
answered with the tactics panel closed. Player names are anonymised with the same mapping as the rest. The team instruction ids
are the game's own; `/enums`, `/instructions` and `/names` are served from `Fixtures/Tactics`.

## `match-players-tactic-ref.json` (#143)

Five rows of `GET /get?root=Match&list=MatchPlayers&ref=Tactic:Tactic&contexts=true&props=player.Person.Name,player.Position,player.PositionRole,player.PlayerTeamSelectionIndex,player.MatchWasSubbedOn,player.MatchWasSubbedOff,player.IsSub,player.CameOnMinute,player.CameOffMinute`,
taken from `C:\Code\MCPFM-captures\live-match\sub-roles\dump-ANTES.json` (2026-12-13, 27.2.0, second half, after one change at 45'); names invented.
The full answer has 52 rows (both teams, 26 each). Kept: a starter (`player.PlayerTeamSelectionIndex` 0), the player who left (slot 7: position 0, role `false`,
`MatchWasSubbedOff`), the substitute who came on (position 1049600, role 512, index 19 = his place on the bench, not the slot), an opponent's substitute who
came on (index -1: the opponent's players are all -1) and an unused substitute (0/`false`). `LiveMatchTests` rebuilds the whole list around the
substitute's row, naming him as the harvest's substitute.
