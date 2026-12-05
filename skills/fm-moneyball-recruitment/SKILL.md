---
name: fm-moneyball-recruitment
description: Find, compare and judge players by their numbers ("Moneyball") in Football Manager 27, using the football-manager MCP tools (get_competition_stats, get_squad, get_team, run_player_search, get_scouted_players, scout_player, shortlist_player, search_database). Use when the user asks who to sign for a position or role, for a replacement for a starter, whether a player is worth what he costs, who in their squad is under- or over-performing, whether to sell or keep someone, or to build a shortlist from per-90 stats, xG, pressing, tackles, passing or similar numbers rather than attributes.
---

# FM Moneyball recruitment

Turn the game's season numbers into a ranked shortlist, with the reasoning, and only then spend scouting effort. Every
read tool is read-only. `run_player_search`, `scout_player` and `shortlist_player` change the game: call them without
`apply` first (a dry run) and with `apply: true` only once the user has agreed. Never set `includeHidden` unless the
user has explicitly agreed in this conversation.

For the tactical side (does a role fit the system, who plays where) use the `fm-tactical-analysis` skill; this one
decides who to look at, that one decides where he plays.

## 1. Define the need

Ask, or infer from the request, before calling anything:
- **Function, not just position**: a ball-winning DM, a progressive passer, a pressing striker. If the user has a
  tactic, `get_tactics` and `get_role_fit` (fm-tactical-analysis) name the role the slot asks for.
- **Position codes** (FM's English codes: GK, DR, DC, DL, WBR, WBL, DM, MR, MC, ML, AMR, AMC, AML, ST), age range and
  budget (fee and wage). A user may write labels in pt-PT ("MD" = DM in a squad's `positions`; see the
  fm-tactical-analysis table). Reason from codes.
- **Who he replaces**, if anyone: that player's own numbers are the benchmark (step 4).

## 2. Build the universe

1. **League leaders**: `get_competition_stats` with `stats` (1 to 10 keys), `sortBy`, `positions`, `minAge`/`maxAge`,
   `minMinutes`, `competition` (name or id from `get_competitions`; pick leagues of similar reputation) and
   `includeOwnPlayers: true` to see the user's players in the same table. Always sort by a per-90 or percentage
   stat (`TacklesWonPer90`, `PassCompletionPercentage`, ...) with `minMinutes` set (see step 3). Each row also carries
   foot, scouting knowledge (age, club, ability stars, value and wage ranges) and the contract (end date, wage, value,
   asking price, transfer status, amateur/monthly terms that can be approached without a fee).
2. **Whole database**: `run_player_search` (dry run, then apply) with `positions`, `minAge`/`maxAge`, `quickFilters`
   (`OutOfContract`, `ContractExpiring`, `TransferListed`, ...), then `get_scouted_players` with `source: "search"` and
   `limit`. It replaces the user's search filters: say what the screen held before.
3. **Scouts' own lists**: `get_scouted_players` with `source: "recommendations"`, `"shortlist"` or `"focus"` (`focusId`
   from `get_scouting`). Search results and lists carry fog-of-war scouting data (value, wage and ability ranges,
   foot, positions) but not the season's performance numbers; performance comes from steps 2.1 and 4.

Candidates found by name: `search_database` gives the FM id. A player from another club's squad: `get_team` (the
team's name or id) lists its players with the season's numbers.

## 3. Pull per-90 numbers, with a minutes cut

- `get_squad` and `get_team` take `statGroups`: any of `shooting`, `creating`, `passing`, `defending`, `pressing`,
  `aerial`, `physical`, `goalkeeping`. Ask only for the groups the function needs (about 0.15 KB per player per group).
  Available once the per-90 groups ship (#57); until then `includeStats: true` on `get_squad` gives the shorter
  line (minutes, goals, assists, xG, npxG, xG overperformance, xG per shot, xA, shots per 90, key passes, pass %).
- Each player gets a `usage` block first: `appearances`, `minutes`, `detailed` (did the game track his running and
  possession) and `distanceKmPer90`. Rates are exact (total / minutes x 90), percentages run 0-100, and **a zero is a
  real zero**. A missing group means the game did not track it for that player or it was not asked for.
- **Minimum minutes**: the community rule is 900 (about ten full games) to 1,200. Under 90 minutes only `usage`
  comes back. Below about 900 a rate still misleads: show it, but do not rank on it. Use `minMinutes` in
  `get_competition_stats`.
- For competition tables, the same stat has a total and a per-90 key (`TacklesWon`, `TacklesWonPer90`); the per-90 is
  the game's own. `PressuresAttempted` and `PressuresCompleted` have no per-90 key there, so divide by minutes yourself
  and say so.

## 4. Compare

- **Against the user's own squad**: `get_squad` with the same `statGroups`, same position codes. A signing should beat
  the incumbent on the function's metrics, not just match him. Audit the other way too: a player whose numbers are
  close to a younger, cheaper candidate is a sell-or-keep question; put it to the user, do not decide it.
- **Against peers**: percentiles by position (`get_player_percentiles`, #59) are not available yet. Until then,
  compare within the returned set: rank each candidate on each metric in the table you pulled, and call a number
  good only relative to the others in it. Do not compare a DC with a ST, or a top division with a lower one.
- **Sustainability** (attackers): goals minus xG (`xG overperformance`) and xG per shot. Well above zero over a small
  sample is luck; judge by npxG and shots. Season history (#61) is not available yet; say that one season is all
  the data there is.
- **Context**: a side that dominates possession inflates attacking numbers and deflates defensive ones. Note the club
  (`get_team` for its style) before crediting or blaming the player.

## 5. Metrics by function

A starting point the user can change, not a formula. Pick 4 to 8 per function. "Key" is the tool's stat name where it
differs.

| Function | Metrics (per 90 unless noted) |
|---|---|
| GK | xG prevented (`ExpectedGoalsPreventedPer90`), save % against the save % the shots were worth (`SavePercentage` vs `ExpectedSavePercentage`), clean sheets, goals conceded per 90, goal mistakes |
| DC | headers won and header % (`HeadersWonPer90`, `HeaderWinPercentage`), interceptions, tackles won and tackle %, clearances, blocks, pass % and progressive passes, errors (`Errors`, `ErrorsLeadingToGoal`) |
| DR / DL / WB | crosses completed and cross %, xA, progressive passes, tackles won, pressures, dribbles, key passes |
| DM | possession won, tackles won, interceptions, pressures completed, pass %, progressive passes |
| MC | progressive passes, pass %, possession won and lost, tackles, key passes, distance and sprints |
| AMC / AM / MR / ML | xA and key passes, chances created, progressive passes, dribbles, shots, npxG+xA |
| AMR / AML (wingers) | xA, dribbles, crosses, key passes, npxG, shots on target, fouls won |
| ST | npxG per 90, xG per shot, goals minus xG, shots and shots on target, headers won, pressures, key passes |

Composite ideas from the community, if the user wants them: an effort index (pressures + tackles + interceptions +
sprints, per 90) and an entertainment index (dribbles + shots + key passes + fouls won, per 90). Build them from the
columns you pulled and show the formula.

## 6. Red flags

- **Low minutes** (under about 900, or one hot streak), or a player used off-position.
- **`detailed: false`, or `distanceKmPer90` under about 9 for an outfield player**: the game tracked him only in
  part (leagues not simulated in full). Pressing, passing, physical and defending numbers are then missing or
  understated; a missing group is not a bad player. Do not rank him on those metrics.
- A top-100 table that does not list a player does not mean he is bad: only each stat's top 100 players are kept.
- Attributes that contradict the numbers (infiltration attributes, few touches in the box): `get_squad` and
  `get_scouted_players` with `includeAttributes: true`, only for the shortlist; ranges like "11-14" mean incomplete
  scouting.
- Contract and foot: `foot` (`preferred`, `left`/`right` 1-20) for the side he plays; contract end, wage, asking
  price and transfer status from `get_competition_stats` rows; value and wage ranges and the scouts' grade from
  `get_scouted_players`. Finance and contract tools (#19, #20) and the cost-benefit view (#60) are not available yet:
  when budget matters, ask the user for the wage budget and transfer budget.

## 7. Observe and shortlist

Only for the top few. `scout_player` (dry run first) returns the scouting budget and the game's message; show it, and
apply once the user agrees (`duration`, optional `scout`). Then `get_scouted_players` with `includeReport: true`
reads the scout's view, likely fee and wage, and interest. `shortlist_player` (dry run, then apply) adds him to a list
(`create_shortlist` for a new one). Never write without the user's agreement.

## 8. Report

Answer in the user's language, quoting the game's labels as it writes them (pt-PT included). Structure:

1. **The need**, in one line: function, positions, age, budget.
2. **Ranked shortlist**: a short table per candidate. Columns: name, age, club, minutes, 4 to 6 metrics (with the
   incumbent's alongside), foot, contract end, value or asking price and wage, one-line verdict.
3. **Reasoning** for the top picks and why others were dropped (minutes, tracking, sustainability, cost).
4. **Honesty notes**: what is estimated (fog of war: ranges, no stars until scouted), the leagues or players with
   partial tracking, that the universe is top-100 per stat and this season only, and that function weights are
   opinion.
5. **Next steps**: whom to scout or shortlist, and what the user could change (age, league, budget).

Do not run more tools unprompted once the report is delivered. Never invent a number, a rating or a percentile: if a
metric was not returned, say so.
