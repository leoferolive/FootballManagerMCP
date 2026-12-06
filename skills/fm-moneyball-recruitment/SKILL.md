---
name: fm-moneyball-recruitment
description: Find, compare and judge players by their numbers ("Moneyball") in Football Manager 27, using the football-manager MCP tools (get_competitions, get_competition_stats, get_squad, get_team, run_player_search, get_scouted_players, get_player_percentiles, get_scouting, scout_player, shortlist_player, create_shortlist, search_database, plus get_tactics and get_role_fit for the role). Use when the user asks who to sign for a position or role, for a replacement for a starter, whether a player is worth what he costs, who in their squad is under- or over-performing, whether to sell or keep someone, or to build a shortlist from per-90 stats, xG, pressing, tackles, passing or similar numbers rather than attributes.
---

# FM Moneyball recruitment

Turn the game's season numbers into a ranked shortlist, with the reasoning, and only then spend scouting effort. The
read tools only read. `run_player_search`, `scout_player`, `shortlist_player` and `create_shortlist` change the game:
call them without `apply` first (a dry run) and with `apply: true` only once the user has agreed, passing the
`planToken` the dry run returned and the same arguments (a 409 means the request or the game changed, or the token
expired or was used: dry-run again and show the user the new plan; the token is not the user's agreement). Never set
`includeHidden` unless the user has explicitly agreed in this conversation.

For the tactical side (does a role fit the system, who plays where) use the `fm-tactical-analysis` skill; this one
decides who to look at, that one decides where he plays.

## 1. Define the need

Settle these before calling anything, asking the user for what is missing:
- **Function, not just position**: a ball-winning DM, a progressive passer, a pressing striker. With a tactic in
  place, `get_tactics` and `get_role_fit` (see fm-tactical-analysis) name the role the slot asks for.
- **Position codes** (FM's English codes: GK, DR, DC, DL, WBR, WBL, DM, MR, MC, ML, AMR, AMC, AML, ST), age range, and
  budget (fee and wage). The game's labels vary by language; in pt-PT a squad's "MD" is DM (see the table in
  fm-tactical-analysis). Reason from the codes.
- **Who he replaces**, if anyone: that player's own numbers are the benchmark (step 4).

## 2. Build the universe

1. **League leaders: `get_competition_stats`.** Parameters: `stats` (1 to 10 keys), `sortBy`, `competition` (name or
   id from `get_competitions`), `positions`, `minAge`, `maxAge`, `minMinutes`, `includeOwnPlayers: true` (the user's
   players in the same table), `limit` (1-50). Each row also has his club's team id, foot, what scouting knows
   (age, club, stars, value and wage ranges) and his contract (end date, wage, value, asking price, transfer
   status; amateurs on monthly terms can be approached without a fee).
   **Mind the order of the filters.** The game keeps only each stat's top 100; the call takes the top 100 of
   `sortBy` first and only then applies `positions`, `minMinutes` and age. A narrow filter on a stat the role
   doesn't live on can leave a handful of rows. So make 2 to 4 calls, each with a different `sortBy` among the role's
   key metrics, and merge the players. If few candidates remain, complete the list with `get_team` of the league's
   clubs (step 3).
2. **Whole database: `run_player_search`** (dry run, then apply) with `positions`, `minAge`, `maxAge`, `quickFilters`
   (`OutOfContract`, `ContractExpiring`, `TransferListed`, `HighKnowledge`, ...), then `get_scouted_players` with
   `source: "search"` and `limit`. It replaces the filters the user's search screen holds: say what it held. Rows have
   scouting data (value and wage ranges, foot, grade); add `statGroups`, `minMinutes` (900) and `sortBy` (e.g.
   `defending.possessionWonPer90`; a leading `-` for lowest first) to get per-90 numbers and rank the search's first
   `scanLimit` results (500 by default, up to 1000; `scanned` vs `total` says how much was covered; `moved` counts
   players who shifted in the search meanwhile). Stats are the game's, not hidden by scouting; `usage.detailed: false`
   is missing data, not zero. Sorting by a per-90 rate or a percentage without `minMinutes` applies a 450-minute floor (totals such as `saves` get none).
3. **The scouts' lists: `get_scouted_players`** with `source: "recommendations"`, `"shortlist"` or `"focus"`
   (`focusId` from `get_scouting`). Same scouting data; `statGroups`, `minMinutes` and `sortBy` work here too.

By name: `search_database` gives a player's FM id.

## 3. Pull per-90 numbers

**Primary path: `statGroups`** on `get_squad` (the user's squad) and `get_team` (any club; give the **team id** from a
`get_competition_stats` row, because a name only resolves for the user's own competitions). A club outside the user's
competitions resolves only after `search_database` has listed it: search the club's or the player's name first (a
player's result registers his club too), then call `get_team` with the id. Groups: `shooting`,
`creating`, `passing`, `defending`, `pressing`, `aerial`, `physical`, `goalkeeping`. Ask only for the groups the role
needs (about 0.15 KB per player per group).
- Each player gets `usage` first: `appearances`, `minutes`, `detailed` (the game tracked his running and possession)
  and `distanceKmPer90`. Then one block per group. Rates are exactly total / minutes x 90; percentages run 0-100.
- **A zero is a real zero.** A group that is missing was not tracked (with `detailed: false`, `pressing`, `passing`,
  `physical` and `defending` are dropped) or was not asked for. Under 90 minutes only `usage` comes.
- Three numbers are not in any group: `expectedGoalsOverperformance`, `expectedGoalsPerShot` and
  `passCompletionPercentage`. Get them from `includeStats: true` on `get_squad` or from `get_team`: both land in
  each player's `seasonStats`. Use those only for what the groups lack.

**Minimum minutes.** The community uses 900 (about ten full games) to 1,200. Below about 900 a rate misleads: show
it, don't rank on it. Early in the season nobody has that: take 40 to 50% of the minutes available (rounds played x
90) and say so. Right after the season rolls over the tables are empty or shallow; say that too rather than ranking on
a few matches.

## 4. Compare

- **Against the user's squad**: `get_squad` with the same groups and the same positions. A signing should beat the
  incumbent on the role's metrics. The other direction is an audit: an incumbent who is close to a younger or cheaper
  candidate is a sell-or-keep question to put to the user, not a decision.
- **Against peers**: `get_player_percentiles(players: [ids])`. It ranks each player in each stat against the players who
  can play his position group (GK, CB, FB, DM, CM, AM, W, ST) in the clubs of one competition (the user's league by
  default), with a minutes cut (`minMinutes`, default 900). The percentile is the share of values beaten, ties half, 0-100
  and always higher-is-better (possession lost, fouls, goal mistakes per 90 and goals conceded are flipped;
  `lowerIsBetter` marks them). Read `n` (values behind it, his own included), `rough` (under 10) and the `warnings`: early
  in the season few reach 900 minutes, so lower `minMinutes` and call the result rough. `unavailable` lists the stats the
  game did not track for him: say so, never fill them in. Season totals (saves, cleanSheets, goalMistakes) are refused:
  use the per-90 form. Goalkeepers are ranked on xG prevented and save %; `concededPer90`/`savesPer90` only on request,
  since they depend on the defence in front of him.
  The group is the first of CB, DM, CM, AM, ST, FB, W that he can play (a `D (RC)` is a CB, an `AM (RLC)` an AM), because
  the game gives the positions he can play, not the one he plays most: check `positionGroups` and ask again with
  `positionGroup` when the label is wrong (a winger who can also play central midfield, a full-back used as a CB).
  `composites: true` adds defensiveActionsPer90, relativeDefensiveActions (his rate against the average outfield player
  of his own team, 1.2 = 20% above; NOT a possession adjustment), effortPer90 (a plain sum dominated by pressures and
  sprints: read the parts too) and goalsMinusExpectedGoalsPer90 (penalties in both). The first call of a game date reads
  every club's squad (tens of seconds, the game is busy: no writes meanwhile); squads are kept per game date, so later
  calls are instant, a club that failed ("N of M clubs read") is retried next time, and `refresh: true` re-reads after a
  match or a reload on the same date. Peers come only from the user's league and the competitions `get_team` lists, so a
  scouted player of another league is `notFound`: never compare percentiles of different leagues as if they were the same
  scale. For a candidate from elsewhere, compare his raw per-90 values with the table of `get_competition_stats` for
  his league instead.
- **Across leagues**: weigh by `get_competitions` reputation and say so. Optionally adjust defensive actions for
  possession (multiply by 50 / (100 - the team's possession %)); say that it is an adjustment.
- **Sustainability**: luck cuts both ways. Goals below xG with a high xG (and shots) is a buy-low; goals far above xG
  is a sell-high or a warning. A small, steady overperformance can be real (Finishing, Composure): check them in the
  attributes. A goalkeeper's xG prevented is noisy under about 15 games. One season is all the data there is (#61,
  history, is not available yet).
- **Context**: a possession-dominant side inflates attacking numbers and deflates defensive ones. Check the club
  (`get_team`, its style) before crediting or blaming the player.

## 5. Metrics by function

A starting point, not a formula; pick 4 to 8 and let the user change them. Keys: `statGroups` keys are camelCase
(`tacklesCompletedPer90`) and sit in the group named; `get_competition_stats` keys are PascalCase. A dash means that
side has no equivalent.

| Metric | `statGroups` key (group) | `get_competition_stats` key |
|---|---|---|
| Tackles won / success % | `tacklesCompletedPer90`, `tackleCompletionPercentage` (defending) | `TacklesWonPer90`, `TackleSuccessPercentage` |
| Interceptions, blocks, clearances | `interceptionsPer90`, `blocksPer90`, `clearancesPer90` (defending) | `InterceptionsPer90`, `BlocksPer90`, `ClearancesPer90` |
| Possession won / lost | `possessionWonPer90`, `possessionLostPer90` (defending) | `PossessionWonPer90`, `PossessionLostPer90` |
| Mistakes | `goalMistakes` (defending, needs tracking) | `Errors`, `ErrorsLeadingToGoal` |
| Headers won / % | `headersCompletedPer90`, `headerCompletionPercentage` (aerial) | `HeadersWonPer90`, `HeaderWinPercentage` |
| Pressures | `pressuresAttemptedPer90`, `pressuresCompletedPer90`, `pressureSuccessPercentage` (pressing) | totals only: `PressuresAttempted`, `PressuresCompleted` |
| Progressive passes | `progressivePassesPer90` (passing) | `ProgressivePassesPer90` |
| Pass completion % | not in a group: `passCompletionPercentage` (includeStats / `seasonStats`) | `PassCompletionPercentage` |
| xA, key passes, chances | `expectedAssistsPer90`, `openPlayKeyPassesPer90`, `chancesCreatedPer90` (creating) | `ExpectedAssistsPer90`, `OpenPlayKeyPassesPer90`, `ChancesCreatedPer90` |
| Dribbles | `dribblesMadePer90` (creating) | `DribblesPer90` |
| Crosses | `crossesCompletedPer90`, `openPlayCrossCompletionPercentage` (creating) | `CrossesCompletedPer90`, `CrossCompletionPercentage` |
| Fouls won | `foulsAgainstPer90` (creating) | `FoulsWonPer90` |
| npxG, xG, shots | `nonPenaltyExpectedGoalsPer90`, `expectedGoalsPer90`, `shotsPer90`, `shotsOnTargetPer90` (shooting) | `NonPenaltyExpectedGoalsPer90`, `ExpectedGoalsPer90`, `ShotsPer90`, `ShotsOnTargetPer90` |
| npxG + xA | `nonPenaltyExpectedGoalsPlusExpectedAssistsPer90` (shooting) | - |
| xG per shot, goals minus xG | `expectedGoalsPerShot`, `expectedGoalsOverperformance` (`seasonStats`) | `ExpectedGoalsPerShot`, `ExpectedGoalsOverperformance` |
| Distance, sprints | `distanceRanPer90`, `sprintsPer90` (physical) | `DistanceCoveredPer90`, `SprintsPer90` |
| GK | `expectedGoalsPreventedPer90`, `savePercentage`, `expectedSavePercentage` (goalkeeping) | `ExpectedGoalsPreventedPer90`, `SavePercentage`, `ExpectedSavePercentage` |

Which metrics, and which groups to request, by function:

| Function | Metrics | Groups to request |
|---|---|---|
| GK | xG prevented per 90, save % against expected save %, `goalMistakes` | goalkeeping, defending |
| DC | headers won and %, interceptions, tackles and %, clearances, blocks, progressive passes, pass %, mistakes | defending, aerial, passing |
| DR / DL / WBR / WBL | crosses and %, xA, progressive passes, tackles, pressures, dribbles | creating, defending, pressing, passing |
| DM | possession won, tackles, interceptions, pressures completed, progressive passes, pass % | defending, pressing, passing |
| MC | progressive passes, pass %, possession lost, tackles, key passes, distance and sprints | passing, defending, creating, physical |
| AMC | xA, key passes, chances created, progressive passes, dribbles, npxG+xA | creating, passing, shooting |
| MR / ML / AMR / AML (wingers) | xA, dribbles, crosses, key passes, npxG, shots on target, fouls won | creating, shooting |
| ST | npxG per 90, xG per shot, goals minus xG, shots on target, headers won, pressures | shooting, aerial, pressing, creating |

Clean sheets and goals conceded are team context: don't rank a goalkeeper or defender by them. Composite ideas from
the community: an effort index (pressures + tackles + interceptions + sprints, per 90) and an entertainment index
(dribbles + shots + key passes + fouls won, per 90). Build them from the columns you pulled and show the formula.

## 6. Red flags

- **Low minutes**, or one hot streak, or a player used off-position.
- **`detailed: false`, or `distanceKmPer90` under about 9 for an outfield player**: the game tracked him only in part
  (leagues not simulated in full). Pressing, passing, physical and defending numbers are then missing or low; a
  missing group is not a bad player. Don't rank him on those.
- **Not in a top-100 table is not bad**: only each stat's top 100 are kept, this season only.
- **Attributes against numbers**: high Off the Ball or Anticipation but low `shotsPer90` or
  `nonPenaltyExpectedGoalsPer90`. Read attributes (`includeAttributes: true`) only for the shortlist; an attribute that is a
  `{min, max}` range instead of a number means incomplete scouting (null: the game masks it).
- **Fit and cost**: `foot` (`preferred`, `left` / `right` 1-20) for the side he plays; contract end, wage, value and
  asking price from the `get_competition_stats` rows; value and wage ranges and the scouts' grade from
  `get_scouted_players`. Finance and contract tools (#19, #20) and the cost-benefit view (#60) don't exist yet: when
  the budget matters, ask the user for the transfer and wage budget.

## 7. Observe and shortlist

Only for the top few, in this order, each a dry run first and applied once the user agrees, with `apply: true` and the
dry run's `planToken`:
1. `shortlist_player` (`playerId`, `shortlist` name once the user has several, `duration`); `create_shortlist` first
   for a new list, and only while the game's shortlist screen is open (ask the user to open it).
2. `scout_player` (`playerId`, optional `scout`, `duration`). The player must be on one of the scouting lists or
   found with `search_database`. The dry run shows the scouting budget and the game's message; show both.
3. `get_scouted_players` with `source: "shortlist"` and `includeReport: true`: the scout's view, likely fee and wage,
   and interest.

## 8. Report

Answer in the user's language, quoting the game's labels as it writes them (pt-PT included).
1. **The need**: function, positions, age, budget, in a line.
2. **Ranked shortlist**: a short table. Name, age, club, minutes, 4 to 6 metrics with the incumbent's alongside,
   foot, contract end, value or asking price and wage, one-line verdict.
3. **Reasoning** for the top picks and why others dropped (minutes, tracking, sustainability, cost).
4. **Honesty notes**: fog of war (ranges, no stars until scouted); partial tracking; the top-100 limit and this
   season only; the early-season sample; leagues not fully simulated; that function weights are opinion.
5. **Next steps**: whom to shortlist or scout, and what the user could change (age, league, budget).

Don't run more tools unprompted after the report. Never invent a number, a rating or a percentile: if a metric was
not returned, say so.
