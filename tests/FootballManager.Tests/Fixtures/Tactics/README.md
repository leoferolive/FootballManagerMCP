# Tactics fixtures

Answers of the MCPFM plugin that `TacticsBridgeClientTests` replays. Each was captured with a plain GET against a
running game, by calling the real `TacticsBridgeClient` (`GetTacticsAsync` and `GetRoleFitAsync`) through a
pass-through handler that refused anything but GET, so the URLs are exactly the ones the client builds.

- Captured on 2026-12-04: Football Manager 27 27.1.1.2511875, MCPFM Bridge plugin 0.13.1, game language pt-PT.
- The save is a Brazilian lower-league club ("Real Vilanova"). **Player and team names come from the game's database; they
  are not anonymised.** The ids in them are the game's own unique ids of those database players.
- Trimmed: the `ids` of every `source` (save-specific record ids), the `source` itself where nothing reads it
  (`team`, `slot-positions`, the players lists, the squad and key attributes, which would carry save-wide database
  indexes), and the bulky parts of the effectiveness answer nothing asserts on. Nothing was added or re-shaped;
  values are as the game gave them. Files are pretty-printed.

| Fixture | GET on :5121 | Trimmed |
|---|---|---|
| `overview.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&props=CurrentTacticSlot%2CTacticSlot1Name%2CTacticSlot2Name%2CTacticSlot3Name%2CTacticSlot1Valid%2CTacticSlot2Valid%2CTacticSlot3Valid%2CMentalityString%2CMentality%2CTacticalStyleDropdown%2CTacticalStyleDropdownOptions%2CTopThreeRecommendedTacticalStyles%2CTempo%2CTacticWidth%2CPassingDirectness%2CCrossingStyle%2CDefensiveLine%2CDefensiveLineBehaviour%2CLineOfEngagement%2CPressingTrigger%2CPressingTrap%2CAttackingTransition%2CDefensiveTransition` | `source.ids` |
| `enums.json` | `http://localhost:5121/enums?types=FM.UI.TacticalStyles%2CFM.UI.TacticMentalities%2CFM.UI.Formation%2CFM.UI.InPossessionRole%2CFM.UI.OutOfPossessionRole` | nothing |
| `instructions.json` | `http://localhost:5121/instructions` | nothing |
| `team.json` | `http://localhost:5121/get?root=Human&props=Team.Name` | `source` |
| `formation-in-possession.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&ctx=InPossession%3Atrue&props=FormationName%2CFormation` | `source.ids` |
| `formation-out-of-possession.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&ctx=InPossession%3Afalse&props=FormationName%2CFormation` | `source.ids` |
| `slot-positions.json` | `http://localhost:5121/get?root=Human&list=Team.Players&index=0&ref=HumanTeam%3ATeam&each=TacticIndex%3A0%3A2&contexts=true&props=TacticalEffectivenessIPPositionsList` | `source` |
| `instruction-values.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&each=TeamInstructionID%3A0%3A32&props=SelectedTeamInstructionOption` | `source.ids` |
| `lineup-in-possession.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&ctx=InPossession%3Atrue&each=TeamSelectionIndex%3A0%3A10&props=PlayerFromTeamSelectionIndex.UniqueId%2CPlayerFromTeamSelectionIndex.Name%2CPositionValue%2CRoleValue%2CPlayerFromTeamSelectionIndex.CurrentRoleStarRange` | `source.ids` |
| `lineup-out-of-possession.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&ctx=InPossession%3Afalse&each=TeamSelectionIndex%3A0%3A10&props=PlayerFromTeamSelectionIndex.UniqueId%2CPlayerFromTeamSelectionIndex.Name%2CPositionValue%2CRoleValue%2CPlayerFromTeamSelectionIndex.CurrentRoleStarRange` | `source.ids` |
| `effectiveness.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&each=TacticIndex%3A0%3A2&props=TacticalEffectivenessForTacticSlot.OverallEffectiveness%2CTacticalEffectivenessForTacticSlot.PlayerAbility%2CTacticalEffectivenessForTacticSlot.PlayerBuyIn%2CTacticalEffectivenessForTacticSlot.TacticalUnderstanding%2CTacticalEffectivenessForTacticSlot.NextMatchInformation%2CTacticalEffectivenessForTacticSlot.StatusFlags` | `source.ids`; `TacticalUnderstanding` (20 KB a slot) kept for the third slot only, null in the others |
| `slot-0-players.json` | `http://localhost:5121/get?root=Human&list=Team.Tactic.TacticalEffectivenessForTacticSlot.Players&ctx=Boolean%3Atrue&ctx=TacticIndex%3A0&contexts=true&props=Player.UniqueId%2CPlayer.Name%2CTacticalEffectiveness.OverallEffectiveness` | `source` of each player (carries the whole player record) |
| `slot-1-players.json` | `http://localhost:5121/get?root=Human&list=Team.Tactic.TacticalEffectivenessForTacticSlot.Players&ctx=Boolean%3Atrue&ctx=TacticIndex%3A1&contexts=true&props=Player.UniqueId%2CPlayer.Name%2CTacticalEffectiveness.OverallEffectiveness` | `source` of each player (carries the whole player record) |
| `slot-2-players.json` | `http://localhost:5121/get?root=Human&list=Team.Tactic.TacticalEffectivenessForTacticSlot.Players&ctx=Boolean%3Atrue&ctx=TacticIndex%3A2&contexts=true&props=Player.UniqueId%2CPlayer.Name%2CTacticalEffectiveness.OverallEffectiveness` | `source` of each player (carries the whole player record) |
| `role-fit-squad.json` | `http://localhost:5121/get?root=Human&list=Team.Players&ctx=PositionMask%3A1024&ctx=InPossession%3Atrue&contexts=true&props=UniqueId%2CName%2CPositionalAbilitiesRoleTable` | `source`; only the first 10 of the 38 squad players (indexes kept), `total` set to 38 |
| `names.json` | `http://localhost:5121/names?ids=1345339954,1951095402,1483944022,1850439286,894978671,1397124971,2000100666,2000100428,1870092139,1734436950,928473934` | the ids asked are the eleven main team instructions of `overview`; answer unchanged |

`role-tables.json` holds five answers, keyed `<lineup index>-<in possession>`, each with the `positionMask` it was
asked with and the `body` the game gave (`source.ids` trimmed). The client asks 22 tables (11 slots, 2 phases);
the test plugin answers the other 17 with the empty table the game gave for `8-false`, and the test counts them.

- `6-true`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&ctx=TeamSelectionIndex%3A6&ctx=PositionMask%3A1024&ctx=InPossession%3Atrue&props=PlayerFromTeamSelectionIndex.PositionalAbilitiesRoleTable`
- `6-false`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&ctx=TeamSelectionIndex%3A6&ctx=PositionMask%3A1024&ctx=InPossession%3Afalse&props=PlayerFromTeamSelectionIndex.PositionalAbilitiesRoleTable`
- `2-true`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&ctx=TeamSelectionIndex%3A2&ctx=PositionMask%3A16&ctx=InPossession%3Atrue&props=PlayerFromTeamSelectionIndex.PositionalAbilitiesRoleTable`
- `0-true`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&ctx=TeamSelectionIndex%3A0&ctx=PositionMask%3A1&ctx=InPossession%3Atrue&props=PlayerFromTeamSelectionIndex.PositionalAbilitiesRoleTable`
- `8-false`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&ctx=TeamSelectionIndex%3A8&ctx=PositionMask%3A16384&ctx=InPossession%3Afalse&props=PlayerFromTeamSelectionIndex.PositionalAbilitiesRoleTable`

`key-attributes.json` holds the six answers `GetRoleFitAsync` asks for (position MC, in possession), keyed by the
`RoleMask` asked; `source` and `context` (a player database index) trimmed:

- `32`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&list=Team.Players&index=6&itemAs=Person&ctx=RoleMask%3A32&ctx=InPossession%3Atrue&props=KeyAttributesForRole`
- `131072`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&list=Team.Players&index=6&itemAs=Person&ctx=RoleMask%3A131072&ctx=InPossession%3Atrue&props=KeyAttributesForRole`
- `72057594037927936`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&list=Team.Players&index=6&itemAs=Person&ctx=RoleMask%3A72057594037927936&ctx=InPossession%3Atrue&props=KeyAttributesForRole`
- `512`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&list=Team.Players&index=6&itemAs=Person&ctx=RoleMask%3A512&ctx=InPossession%3Atrue&props=KeyAttributesForRole`
- `281474976710656`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&list=Team.Players&index=6&itemAs=Person&ctx=RoleMask%3A281474976710656&ctx=InPossession%3Atrue&props=KeyAttributesForRole`
- `144115188075855872`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&contexts=true&list=Team.Players&index=6&itemAs=Person&ctx=RoleMask%3A144115188075855872&ctx=InPossession%3Atrue&props=KeyAttributesForRole`

## 27.2.0

Captured on 2026-12-09, Football Manager 27 27.2.0.2531741, MCPFM Bridge plugin 0.14.0, with the Training > Tactical
effectiveness screen open. From 27.2.0 a slot's effectiveness is answered only under the context
`TacticalEffectivenessComparisonPeriod:0` (the one that screen binds); without it every read stays `pending` (#154).

- `effectiveness-27.2.0.json`: `http://localhost:5121/get?root=Human&base=Team.Tactic&ctx=Boolean%3Atrue&ctx=TacticalEffectivenessComparisonPeriod%3A0&contexts=true&each=TacticIndex%3A0%3A2&props=...` with the same props as `effectiveness.json`; trimmed to `OverallEffectiveness`, `PlayerAbility`, `PlayerBuyIn` and `StatusFlags` (the others carry names of the save's opponent and scout), `source.ids` removed. Every rating has the new `HasRecentChange` and `RecentChange` fields.
- `effectiveness-27.2.0-unavailable.json`: the same read without that context: nothing but `pending`.

## Set pieces (issue #38, read)

Captured 2026-12-10 on FM27 27.2.0.2531741, with the fixtures' players and names **replaced by synthetic ones** (ids are
made up). Shapes are as the game answered.

| Fixture | GET on :5121 | Notes |
|---|---|---|
| `set-pieces-captains.json` | `http://localhost:5121/get?root=Human&base=Team&contexts=true&props=Captain.Name%2CCaptain.UniqueId%2CViceCaptain.Name%2CViceCaptain.UniqueId` | answered |
| `set-pieces-admin.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic.SetPiece&ctx=Boolean%3Atrue&contexts=true&props=SetPieceResponsibilites%2CSetPiecePenaltyTakersList` | **Synthetic, anonymised** from a 27.2.0 capture (screen closed, opened once in the session): invented players and manager, `source.ids` and key attributes dropped |
| `set-pieces-takers-left.json`, `set-pieces-takers-right.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic.SetPiece&ctx=Boolean%3Atrue&contexts=true&ctx=SetPiecePitchSide%3A0|1&ctx=SetPieceScenario%3A1&each=SetPieceType%3A0%3A4&props=SetPieceTakerDataForSide.SetPieceTakerList` | **Synthetic, anonymised**: the shape of the capture (one item per type with `context.SetPieceType`), invented people; person 9999 stands for one the squad doesn't hold |
| `set-pieces-routine.json` | `http://localhost:5121/get?root=Human&base=Team.Tactic.SetPiece&ctx=Boolean%3Atrue&contexts=true&ctx=SetPieceType%3A0&ctx=SetPiecePitchSide%3A0&ctx=SetPieceScenario%3A1&ctx=SetPieceRoutineIndex%3A0&props=CurrentSetPieceRoutine.SetPieceRoutineName,...InTheBoxList,...OutTheBoxList` | **Synthetic, anonymised**: invented people and English instruction labels; the game's option rows come with `$fields` in place of their ids (read depth) |
| `set-pieces-squad.json`, `set-pieces-manager.json` | `http://localhost:5121/squad?contexts=true&props=Name%2CUniqueId`; `http://localhost:5121/get?root=Human&props=Name%2CUniqueId` | **Synthetic, anonymised**: five invented players and manager, `source.index` is what a person reference carries |

`key-attributes.json`: each item also carries the `context` the plugin sends with `itemAs=` (the item itself as a Person reference, anonymised); a regression test for the shared record DTO.
