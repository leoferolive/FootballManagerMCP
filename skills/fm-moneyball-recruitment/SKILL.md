---
name: fm-moneyball-recruitment
description: Find, compare and judge players by their numbers ("Moneyball") in Football Manager 27, using the football-manager MCP tools (get_competitions, get_competition_stats, get_squad, get_team, run_player_search, get_scouted_players, get_player_percentiles, get_player_history, find_replacements, get_squad_cost_benefit, get_function_scores, get_finances, get_live_match, get_scouting, scout_player, shortlist_player, create_shortlist, search_database, plus get_tactics and get_role_fit for the role). Use when the user asks who to sign for a position or role, for a replacement for a starter, whether a player is worth what he costs, who in their squad is under- or over-performing, whether to sell or keep someone, to score players on a function or the user's Moneyball profiles, to find who is hiding behind his attributes, or to build a shortlist from per-90 stats, xG, pressing, tackles, passing or similar numbers rather than attributes, or for "Moneyball Allan FCL <position>" (the FM27 spreadsheet's per-position table with a percentile per column).
---

# FM Moneyball recruitment

Turn the game's season numbers into a ranked shortlist, with the reasoning, and only then spend scouting effort. The
read tools only read. `run_player_search`, `scout_player`, `shortlist_player` and `create_shortlist` change the game:
call them without `apply` first (a dry run) and with `apply: true` only once the user has agreed, passing the
`planToken` the dry run returned and the same arguments (a 409 means the request or the game changed, or the token
expired or was used: dry-run again and show the user the new plan; the token is not the user's agreement). Never set
`includeHidden` unless the user has explicitly agreed in this conversation.

A step marked **(requer #163 A/B)** (or A, B, C, D, E alone) needs a tool or a stat that issue #163 adds (A: more
reads; B: `get_function_scores`; C: composites; D: other normalisation pools; E: table output). Check that the tool or
key exists in the tool list or in the answer before relying on it (a server without #163 refuses an unknown key and
lists the valid ones); if it does not, do the step by hand as written next to the mark, from the columns the older
tools return, and show the arithmetic.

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
  match or a reload on the same date. **Other leagues work**: without `competition` each player is ranked against the
  league of HIS OWN club (a scouted foreigner gets his league's peers; up to 3 leagues per call, each pool in `pools`,
  the first call per league tens of seconds). With players of several leagues a warning says the percentiles aren't
  comparable: a 90th percentile in a weak league is not a 90th in a strong one, so say it and read the leagues'
  reputation (`get_competitions`). A free agent has no league (`notFound`); a league the game doesn't track fully gives
  `unavailable`, never zeros. Pass `competition` to rank everyone against one league (a cup's clubs work too).
- **Across leagues**: weigh by `get_competitions` reputation and say so; `get_player_percentiles` already ranks each
  player in his own league, `find_replacements` does not level-adjust per-90 numbers across leagues. Optionally adjust
  defensive actions for possession (multiply by 50 / (100 - the team's possession %)); say that it is an adjustment.
- **Consistency and age: `get_player_history`** (1-10 ids, `seasons` 3 by default, up to 10). Per season and club:
  appearances, goals, assists, average rating, pass %, tackles won and dribbles per 90, cards, clean sheets, the
  game's transfer text and `transferFee` ({amount, display}: 0 = a free transfer or a loan without a fee, absent when
  the game has none; quote `display`, it is in the user's currency), plus `weightedAverageRating` and `ratingTrend`
  (`up`, `down`, `steady`). The game has no xG, pressures or progressive passes for past seasons: history says whether
  the rating and the basics are steady and what he cost before, not why. `hidden: true` means the game hides his career.
  `leagueOnly: false` adds cup and continental lines (slower).
- **Cost against output: `get_squad_cost_benefit`** (the user's own squad only). Per player `performanceScore` (mean of his
  percentiles on the group's stats; NOT a percentile, bunched near 50, compare inside a position group), wage, contract
  end and months left (`expiringSoon` at 6 or fewer), `wagePercentileInSquad`, `performancePercentileInSquad` and
  `valueGap` (positive = ranks higher on the pitch than on the wage scale), `wageVsSquadMedian`. The raw amounts are
  pounds a week whatever the user's currency: they are ranks and ratios inside this save, never money; quote
  `wage.display`. Early in the season lower `minMinutes`.
- **Replacement audit: `find_replacements`** (`playerId` of one of the user's players). Candidates from `source`
  `league` (default; clubs of `competition`, a foreign league works), or `recommendations`, `shortlist`, `search`.
  `minProduction` (default 90) is the share of the incumbent's per-90 numbers on his group's stats; `maxWageRatio`
  (default 1) keeps the cheaper ones; `rankBy` `production` or `cost`; `limit` up to 30; `maxAge`; `minMinutes`;
  `metrics` to choose the stats. Read `productionRatio` (mean of capped per-stat ratios, 100 = the same),
  `minMetricRatio` (the weakest stat, so a high mean can't hide a stat near 0), `wageVsIncumbent` (a unit-free ratio)
  and `costConfidence`: `known` (his club's contract wage), `estimated` (midpoint of the scouts' wage-demand range:
  what he would ask, which runs higher than a known wage) or `unknown` (left out unless `includeUnknownCost`). Known
  candidates look cheaper than estimated ones: say so. It is a rough screen, not a buy recommendation.
- **A match in progress: `get_live_match`.** Per-player numbers of THIS match only (shots, xG, passes, tackles,
  possession won/lost, rating so far) for both sides, never season rates. Its `tactic` block is the tactic the user's
  team plays now (mentality, formations in and out of possession, roles, subs left); `get_tactics` has only the saved
  one. Poll no more than every 10-15 seconds. Use it to see how a signing target or an opponent's player performs on
  the day, not to rank him.
- **Sustainability**: luck cuts both ways. Goals below xG with a high xG (and shots) is a buy-low; goals far above xG
  is a sell-high or a warning. A small, steady overperformance can be real (Finishing, Composure): check them in the
  attributes. A goalkeeper's xG prevented is noisy under about 15 games. The season's numbers are one season; for more use
  `get_player_history` (basics only).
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

Clean sheets and goals conceded are team context: don't rank a goalkeeper or defender by them. The effort and
entertainment indexes, the user's dashboard profiles and the attribute functions are in sections 9 to 11; build any
index from the columns you pulled and show the formula.

## 6. Red flags

- **Low minutes**, or one hot streak, or a player used off-position.
- **`detailed: false`, or `distanceKmPer90` under about 9 for an outfield player**: the game tracked him only in part
  (leagues not simulated in full). Pressing, passing, physical and defending numbers are then missing or low; a
  missing group is not a bad player. Don't rank him on those.
- **Not in a top-100 table is not bad**: only each stat's top 100 are kept, this season only.
- **Attributes against numbers**: high Off the Ball or Anticipation but low `shotsPer90` or
  `nonPenaltyExpectedGoalsPer90` (section 10 has the "lie detector" for this). Read attributes (`includeAttributes: true`) only for the shortlist; an attribute that is a
  `{min, max}` range instead of a number means incomplete scouting (null: the game masks it).
- **Fit and cost**: `foot` (`preferred`, `left` / `right` 1-20) for the side he plays; contract end, wage, value and
  asking price from the `get_competition_stats` rows; value and wage ranges and the scouts' grade from
  `get_scouted_players`. The club's transfer and wage budget is in `get_finances`; cost against output is
  `get_squad_cost_benefit` and `find_replacements` (section 4). Fee and wage are ranges until scouted: ask the user
  when the budget decides the shortlist.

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

Presentation recipe, for a per-position view the user will read like their spreadsheets:
- **One table per position**, never one mixed table. Columns: the `head` and `rating` of `presets.json` `layouts`
  around that position's columns, then the score and its grade. With `format: "table"` and `columns` (requer #163 E)
  ask the tool for it; otherwise build the markdown table yourself from the per-position calls.
- **Grades** for the 0-100 profile score (section 9): **S** from 70, **A** from 50, **B** from 30, **C** below 30. The
  grade belongs to that score only; a percentile is not graded.
- **Percentile colour scale**: green from the 65th percentile up, red up to the 30th, no colour between (the user's
  dashboard colours the top 35% and the bottom 30% of each column; with percentiles from `get_player_percentiles`
  or `get_function_scores` use the same cuts). Where colour isn't rendered use `++` and `--`. Lower-is-better columns
  (possession lost, fouls, goal mistakes) are already flipped in a percentile; in raw columns flip the scale.
- **Top 3** per table highlighted (bold the names), with the incumbent in the same table when there is one.
- **Never mix totals with per-90 rates**: goals, assists, cards, clean sheets, "Gols - xG" and distance in km are
  totals; put them in a separate "totals" block or leave them out, labelled. Convert a total to per 90 before it
  sits beside rates.
- **Minute cut**: 900 by default; below it show the player but don't grade or rank him, and say how many were cut. Say
  the cut early in the season (section 3).
- **League differences**: name each player's league; if the table has several leagues, warn that per-90 numbers and
  percentiles don't share a scale (section 4).

Don't run more tools unprompted after the report. Never invent a number, a rating or a percentile: if a metric was
not returned, say so.

## 9. The user's profile scores (presets)

`presets.json` (next to this file) holds the user's 9 dashboard profiles: GR, ZAG, LAT, VOL, B2B, MEI, ATA,
Esforco and Elenco, with the weights and ceilings of the dashboard (built on Allan FCL's "Moneyball FM26" per-position
views); read it when the user asks for "the Moneyball score", "my profiles" or a ranking by position. Each profile
carries `profile` (metric to weight), `caps`, optional `floors` and `invert`, and `byHand` (components the tool can't take
as one metric).

The score is `0.35 x` the FM rating normalised, `(rating - 5) / 3` clamped to 0-1, `+ 0.65 x` the sum of
`weight x min(x / cap, 1)`, times 100. Two shapes beyond a plain ceiling: a **floor** (`(x - floor) / (cap - floor)`,
used for pass % with floors of 60 to 70) and an **inverted** metric (`1 - x / cap`, goal mistakes: the catalogue flips it, so no `invert` is needed). The `profile`
weights already carry the 0.65, so they sum to 1 with the rating's 0.35.

**Weights are always positive: the direction comes from the catalogue or from `invert`.** `get_function_scores` refuses a
zero or negative weight. A metric where less is better and that the catalogue already flips (`possessionLostPer90`,
`foulsPer90`, `goalMistakesPer90`, `concededPer90`) takes a plain positive weight: more of the good side scores
higher. `invert` is only for a metric the catalogue doesn't flip, and none of the presets needs it. To penalise a
metric, never use a minus sign: give it a positive weight on its flipped form.

Run it with `get_function_scores` (requer #163 B): pass the preset's `profile`, `caps`, `floors` and `invert` as they
are, with `normalization: "cap"` and `minMinutes: 900`; `pool` says who is scored and against what (`league`, `search`,
`shortlist`, `recommendations`, `squad` or `players` with ids, requer #163 D). A profile key `a+b` is one component made
of the sum of those metrics (one weight, one ceiling). Attribute profiles are read only for the user's squad and the
scouting lists (players of other clubs have none). Without the tool: pull the profile's keys with `statGroups` (and
`includeStats` for pass %), compute `min(x / cap, 1)` per component, add the `byHand` ones, and show the table of
components so the user can check the arithmetic. Say which components were approximate:
- `fidelity: "same-concept"`: the game's key for the same idea (save %, open-play crosses, key passes, dribbles).
- `"stand-in"` (GR's xG ratio): a different unit, no dashboard cap; normalise it by percentile and say so.
- `byHand` (GR's clean sheet %, ATA's goals minus xG): not in the catalogue, so not passable. The tool renormalises
  by the weights it gets, so without them the rating weighs about 40% in GR (`presentWeight` 0.87) and 37% in ATA
  (0.935) instead of the dashboard's 35%. To get the dashboard's number, compute `s = clamp((x - floor) / (cap - floor))`
  for the manual component and combine: **dashboard score = toolScore x presentWeight + 100 x effectiveWeight x s**
  (the preset has both numbers and a `recombine` note). Show the tool's components and the manual one, and say that
  the tool's own score alone is slightly off the dashboard's.
- A key with no cap in `caps` (the stand-in) is normalised by percentile, with a warning from the tool.
- **Esforco** reproduces the dashboard's effort score, which mixes season totals with per-90 rates (it favours who
  played more); `allanEffortScore` (requer #163 C) is that heuristic, distinct from `effortPer90`. Use it only between
  players of similar minutes, or use the per-90 adaptation in the preset. Since #181 the composite follows the FM27
  spreadsheet's Box-To-Box "Placar de Esforco" (checked against a cached row, 1335.48): tackles won and key tackles are
  season TOTALS there (x10 and /0.1 x10), so those two terms dominate the score; the dashboard's `legacyFormula` above (FM26)
  has them per 90, so the two differ.
- **Elenco** is only `rating x 10`, a quick sort of the squad, not a Moneyball score.

The weights are the user's opinion, and a profile's score is not comparable across positions.

### Attribute functions (Mustermann)

Seven functions, each the plain mean of its attributes on the 1-20 scale (equal weights), from MustermannFM's
"Function Analysis Attributes" sheet; the lists are in `presets.json` `mustermann`:
- In possession: **Stretching** (width: crossing, dribbling, work rate, pace, stamina), **Linking** (first touch,
  passing, composure, decisions, teamwork, vision), **Dynamic** (finishing, anticipation, movement, work rate,
  acceleration), **Outlet** (dribbling, first touch, composure, concentration, movement, pace).
- Out of possession: **Engaged** (aggression, bravery, decisions, teamwork), **Disengaged** (marking, concentration,
  decisions), **Tracking** (tackling, aggression, positioning, work rate, acceleration, stamina).

"Off The Ball" is `Movement` in this game's attribute list and "Team Work" is `Teamwork`. The NotebookLM prompt lists acceleration for Stretching where the sheet has
work rate: the sheet is the reference. Compute with `get_function_scores` and `attr.<key>` weights, equal
(requer #163 B; keys are `attr.<Name>` in PascalCase, e.g. `attr.FirstTouch`), or by hand from `get_squad` /
`get_scouted_players` with `includeAttributes: true`. An attribute
that comes as `{min, max}` is incomplete scouting: show the range or skip the player, don't average it.

Mustermann's metrics sheet has its own rates, for the same functions: combined attacking actions (CAA = passes
attempted + crosses attempted + shots, per 90) with the progression, key-pass, cross and shot rates and the "boring"
and "bad" pass shares of CAA, and combined defensive actions (CDA = tackles attempted + blocks + clearances +
interceptions) with their rates and the player's share of his team's. They are composites of
`get_player_percentiles` and `get_function_scores` (requer #163 C): `combinedAttackingActionsPer90`,
`combinedDefensiveActionsPer90`, `progressionRate`, `keyPassRate`, `crossCompletedRate`, `shotRate`, `boringPassRate`,
`badPassRate`, `attackingActionShare`, `defensiveActionShare` (the shares only from a league read).

## 10. Workflows

Each one maps the user's NotebookLM prompts (Mustermann method) to the tools. They are the user's method, offered as
a way to look, never as a verdict.

**Function before position.** Settle the function (section 9's seven, or section 5's table), then the position.
1. Score the candidates on the function: attribute mean (above) for who CAN do it; the stats of section 5 for who
   DOES.
2. Top 3 for the function, each beside the incumbent: the function score, the key attributes and 3 to 5 metrics, and
   one line on why he fits.
3. Check the system: `get_role_fit` or `get_tactics` for the role the slot asks for (fm-tactical-analysis).
4. Misuse check on the squad: for each player, Engaged minus Disengaged (or any two functions); a big gap the other way
   from the role he plays suggests he is used in the wrong function. Show the two scores and the difference.

**Lie detector (attributes against numbers).** Attributes are promises, statistics are what happened.
1. Attribute side: function score of the squad or shortlist (`includeAttributes: true`, or `get_function_scores`).
   Stats side: `get_player_percentiles` on the function's metrics (a Dynamic player: `nonPenaltyExpectedGoalsPer90`,
   `shotsPer90`, `expectedGoalsPer90`; the game has no touches-in-box stat).
2. Gap = the player's rank on the attribute score minus his mean percentile on the stats, inside the group. The 3
   biggest positive gaps are the underperformers; the big negative ones are the overperformers.
3. Diagnose from the numbers, not the label: minutes, role and team context (`get_team`, `get_role_fit`), then the
   attributes that gate the stat (decisions, anticipation, composure for a Dynamic player who doesn't receive the ball).
   Say it is a hypothesis.

**Effort ranking.** Mustermann's index is `(pressures + tackles + interceptions + sprints) / 90`: it is
`effortPer90` (`composites: true` in `get_player_percentiles`, or the sum of `pressuresAttemptedPer90`,
`tacklesCompletedPer90`, `interceptionsPer90`, `sprintsPer90`). Pressures and sprints dwarf tackles and
interceptions, so show the parts. Rank the midfield; a creative role (mezzala, advanced playmaker) with a holding
player's defensive numbers is a bonus; a defensive role below the team's mean is a flag (`relativeDefensiveActions`
below 1 is the team comparison). `allanEffortScore` (requer #163 C) is the FM27 spreadsheet's "Placar de Esforco" (season totals; values around 1000+), NOT the FM26 dashboard's `esforco` score: convert by hand with games = minutes / 90, E_dashboard = allanEffortScore - 10 x (89/90) x tacklesCompletedPer90 x games - 100 x keyTacklesPer90 x (games - 1), then score = clamp(round(E/2), 0, 100).

**Entertainment index** = (`dribblesMadePer90` + `shotsOnTargetPer90` + `openPlayKeyPassesPer90` +
`foulsAgainstPer90`), all per 90 (the user's version: dribbles, shots on target, key passes, fouls won). Compute it
for the attackers and wingers of the squad (`get_squad`, groups `creating` and `shooting`) and for the targets
(`get_scouted_players`, `source` `shortlist` or `search` with the same `statGroups` and `minMinutes: 900`). Top 3
against top 3, then ask whether a cheap target beats the starters: show the wage and contract end. Show the four
parts, not just the sum. With `get_function_scores` as a profile of weight 1 on each (requer #163 B).

**Replacement audit.** The user's rule: a substitute delivers at least 85 to 90% of the output for less money.
1. `find_replacements` with `playerId`, `minProduction: 85` (or 90), `rankBy: "cost"`, `limit: 3`: the cheapest three.
   Read `minMetricRatio`, `costConfidence` and the funnel counts. Add `source: "shortlist"` or `"recommendations"` to
   audit the user's scouted players instead of a league.
2. To count the options at 90%: `minProduction: 90`, `limit: 30`, and count the candidates (the funnel's `matching`
   says how many); their ages come with the candidates (else from `get_scouted_players` or `get_team`).
3. State the player's `get_squad_cost_benefit` row (`valueGap`, contract months left) beside the candidates.

**Sell rule** (the user's, from the "financial confidence" prompt). Run the audit at 90%. If more than 3 candidates
qualify AND their average age is 3 or more years below the player's, recommend SELL (asset replacement); if there is
no clear substitute, recommend KEEP. Then strengthen or weaken it with `get_player_history` (a falling `ratingTrend`
and age support selling), `contractMonthsLeft` and `expiringSoon` from `get_squad_cost_benefit` (little contract left
lowers his sale value: sell now or renew), and `transferFee` in his history for what he cost. Give the verdict as a
recommendation for the user to decide, with the counts and ages that led to it.

## 11. Glossary of the view abbreviations (pt-PT) to MCPFM keys

The user's views (Allan FCL's pack and the PlayerExport columns) use the game's pt-PT column names. Rates are per 90
in MCPFM keys; the views mostly give totals, so a view column `X` and `X/90` are the same stat in different units.
Keys marked "(#163 A)" or "(#163 C)" come with those changes (the stat groups `discipline`, `passing`, `creating`,
`shooting`, `defending`, `goalkeeping` and `usage` hold them); a server without them refuses the key.

| View | Meaning | MCPFM key |
|---|---|---|
| Minutos, Presencas | minutes, appearances (starts and subs: "23 (4)") | `usage.minutes`, `usage.appearances`; `usage.startingAppearances`, `usage.subAppearances` (#163 A) |
| HdJ | player-of-the-match awards | `usage.playerOfTheMatchAwards` (#163 A; `get_player_history` has them per season) |
| Classificacao | average rating | `usage.averageRating` (#163 A; absent without a rated match) |
| Golos, Assist. | goals, assists | `goalsPer90`, `assistsPer90`; totals in `seasonStats` |
| xG, xA | expected goals, assists | `expectedGoalsPer90`, `expectedAssistsPer90`; npxG: `nonPenaltyExpectedGoalsPer90` |
| Pens, Pens M | penalties taken, scored | `penaltiesTaken`, `penaltiesScored` (shooting, totals; #163 A); per 90: `penaltiesTakenPer90`, `penaltiesScoredPer90` (non-penalty goals = `goalsPer90` - `penaltiesScoredPer90`) |
| Remates, Rem % | shots, shots on target % | `shotsPer90`, `shotsOnTargetPer90`; `shotsOnTargetPercentage` (shooting, a stat read, #163 A) |
| Remates de fora da area | shots from outside the box | `shotsOutsideBoxPer90`; goals from outside: `goalsOutsideBox` (total, #163 A), `goalsOutsideBoxPer90` |
| Remates em livres | free-kick shots | `freeKickShots` (total, direct free kicks only; `goalsFromDirectFreeKicks` too; #163 A) |
| Fj | offsides | `offsides`, `offsidesPer90` (discipline, #163 A) |
| Pas A, Ps C | passes attempted, completed | `passesAttempted`, `passesCompleted` and `...Per90` (passing, #163 A); `passCompletionPercentage` (worked out from the totals) |
| PeP | progressive passes | `progressivePassesPer90` |
| Passes Ch (Pass D) | key passes | `openPlayKeyPassesPer90` |
| OCG | chances created | `chancesCreatedPer90` (the dashboard adds it to Passes Ch for "chances created") |
| Fnt | dribbles ("fintas") | `dribblesMadePer90` |
| Cr T, Cr C | crosses attempted, completed | `crossAttemptsPer90`, `crossesCompletedPer90` |
| CT-JA, CC-JA | open-play crosses attempted, completed (inferred, not confirmed in game; the dashboard calls them "BP" but "JA" is jogo aberto) | `openPlayCrossesAttempted`, `openPlayCrossesCompleted` and `...Per90`, `openPlayCrossCompletionPercentage` (creating, #163 A) |
| Cabs, Cab A | **Cabs = headers won, Cab A = headers attempted** (the dashboard's position tabs read them the other way round, its Time and Overall tabs this way) | `headersCompletedPer90` (Cabs), `headerAttemptsPer90` (Cab A), `headerCompletionPercentage` |
| Cab Dec, Cab Dec/90 | key headers | `keyHeadersPer90` (rate, rankable); `keyHeaders` is the total |
| T Desa | tackles attempted | `tacklesAttemptedPer90` (defending, a stat read, #163 A) |
| Des C | tackles completed | `tacklesCompletedPer90`, `tackleCompletionPercentage` |
| Des Dec | key tackles (probable) | `keyTacklesPer90` |
| Crt | interceptions | `interceptionsPer90` |
| Crt D | key tackles ("Desarmes Decisivos" in the FM27 sheet); the sheet's "Int+Rec" counts them | `keyTacklesPer90` |
| Blq, Rems Bloq | blocks, shots blocked | `blocksPer90`, `shotsBlockedDefendingPer90` (probable) |
| Alivios | clearances | `clearancesPer90` |
| Poss Con, Poss Perd | possession won, lost per 90 | `possessionWonPer90`, `possessionLostPer90` |
| Press. tent., Press. conc. | pressures attempted, completed | `pressuresAttemptedPer90`, `pressuresCompletedPer90`, `pressureSuccessPercentage` |
| Faltas Cometidas, Faltas Contra | fouls committed, suffered | `foulsPer90`, `foulsAgainstPer90` |
| Amr, Cartoes vermelhos | yellow, red cards (all competitions) | `yellowCards`, `redCards` and `...Per90` (group `discipline`, #163 A; history has them per season) |
| EPG | errors leading to a goal | `goalMistakes`, `goalMistakesPer90` |
| Sprints/90, Distancia | sprints per 90, distance (km, total) | `sprintsPer90`; `distanceRanPer90`, `usage.distanceKmPer90` |
| Ds, Dft, Dfa | saves held, tipped (fingertip), parried | `savesHeld`, `savesTipped`, `savesParried` and `...Per90`; all: `savesPer90`, `savePercentage` |
| xGD | xG of the shots saved (goalkeeper) | not exposed; `expectedGoalsPreventedPer90` is the closest, a different quantity |
| Golos Sofridos, Sem golos sofridos | goals conceded, clean sheets | `concededPer90`, `cleanSheets` (team context) |
| Pen. Enfrentados, Pen. Defendidos | penalties faced, saved (GK) | `penaltiesFaced`, `penaltiesSaved` (goalkeeping, #163 A) |
| Golos DS, Jogos DS | probably national-team goals, caps | not used by the dashboard |
| Altura, Pe Preferido | height, foot | `usage.heightCm` (#163 A), `foot` |
| Valor Estimado, Salario, Expira | value, wage, contract end | in `get_competition_stats`, `get_scouted_players` and `get_squad` rows |

Rates in the view that use "/90" (Poss Con/90, Cab Dec/90, Sprints/90) are already per 90. Distance is a season
total in km; the user's formulas divide it by games.

## 12. Layouts and credits

`presets.json` `layouts` has, per position (gk, zag, lat, vol, b2b, mei, ata, esforco, elenco), the columns the user's
dashboard shows (Allan FCL's per-position views) mapped to keys: a recommended `columns` set for `format: "table"`
(requer #163 E) and the template for the tables of section 8. A column with `sum` adds per-90 keys; `derive` is
computed by hand; `total: true` goes in the totals block.

Credits: the per-position views and weights come from Allan FCL's "Moneyball FM26" pack as adapted in the user's own
dashboard; the attribute functions and the CAA/CDA rates from MustermannFM's "Function Analysis" sheets and his video.
Only the numbers (weights, ceilings, attribute lists) are reproduced here; the third-party files are not part of this
repository.

## 13. Moneyball Allan FCL (the FM27 spreadsheet's views)

When the user asks for **"Moneyball Allan FCL <position>"** (or "the Allan sheet", "the FM27 Moneyball spreadsheet", a tab by
name), reproduce the tab of Allan FCL's "Moneyball FM27" as a table: the sheet's columns, each with the value and the place
of that value in the pool. It is the `allanFcl` section of `presets.json` (issue #181); its `profiles` (section 9) are the
user's own dashboard scores and a different thing.

**What the sheet is, and is not.** Each tab is a table of per-90 and percentage columns; it has **no weighted score, no
ceilings, no S/A/B/C grades and no minimum minutes**. Its judgement is visual: a three-colour scale per column (minimum /
median / maximum of the rows pasted in it) and quintile arrows, which is a **percentile within the pool**. Only a few
thresholds are fixed (`bands`; a view's own `bands` override the defaults: rating 6.6 / 6.65 / 7.0 in Zagueiros, Laterais and Volantes, 6.6 / 6.7 / 7.0 in Armadores, Avancados and Time, 6.59 / 6.99 / 7.0 in Goleiros, 6.69 / 6.97 / 7.0 in Box-To-Box, 6.5 / 6.7 / 7.0 in Overall), age 23 / 28 / 30 (Overall 15 / 25 / 32), heights per view in cm (centre-backs 180 / 184), minutes per game 75 / 90 (Overall 60 / 80). So never invent a score for it; say the order is yours (the rank profile of the view) and the sheet has none.

**The call** (one per position group; `fw` is run for `ST` and again for `W`, the sheet has one tab for both):
1. Read `allanFcl.views.<id>` in `presets.json`: `positionGroups`, `rank.profile`, `columns` (and `extra` for a second call),
   and the `derived` entries its columns and rank name (`derived.<name>.parts` is `{metric: weight}`).
2. `get_function_scores` with `pool: "league"` (the user's league; another `competition` when asked; `search`, `shortlist`,
   `recommendations` or `squad` also work; `players` for at most 20 ids), `positionGroup`, `minMinutes: 900`,
   `profile` = the view's `rank.profile` (ordering only), `format: "table"` (or `csv`), `columnPercentiles: true`,
   `columns` = the view's column keys (a `key` as it is, a `sum` joined with `+`, a `derived` by its name), `derived` = the
   parts of every derived metric named, and `invert` = only the derived entries marked `lowerIsBetter` that are columns of this call (an invert key that is neither in the profile nor a column fails validation). Keep `limit` at 50 or less: every derived part is a URL parameter and the request line is limited to 8 KB (the real views are about 2.5 KB).
   The table has, after each numeric column, `<key>.pct`: where he stands among the scored players (0-100, higher is
   better, less-is-better stats flipped), the sheet's colour scale as a number.
3. Columns marked `byHand` (e.g. goalkeeper "% jogos sem sofrer", EB = DX / DV) are worked out by you from other columns of
   the table; show the arithmetic once. Columns marked `approx` are the nearest read, not the sheet's (OCG is
   `chancesCreatedPer90`; the goalkeeper's xGD is not exposed): say so.

Example, "Moneyball Allan FCL Avancados na Serie B": `get_function_scores` with `competition` the Serie B, `positionGroup: "ST"`,
`minMinutes: 900`, `profile: {"er": 1}`, `derived` = the `er`, `ipo`, `ivo`, `flairFw` and `npGoals` parts from the section,
`format: "table"`, `columnPercentiles: true`, `columns` = the `fw` view's columns, `limit: 30`; then again with `positionGroup: "W"`.

**Presenting.** A table, one row per player: the value, and beside it the percentile (`72 (p88)`), the rating coloured by
`bands.rating` (green at 7.0 or more, yellow around 6.65, red at 6.6 or less) and age by `bands.age` (green to 23, red from 30).
Name the pool (league, group, minimum minutes, players in the pool) because every percentile depends on it. Group the columns
as the tab does (the view's order). Sort by the rank profile unless the user names another column, and say which. Flag:
players with few minutes (a percentile over a thin pool is rough: the tool warns), the `approx` columns, and that Flair / ICO /
IVO / IPO / ER are the author's indices with no ceiling, to be read as a place in the pool.

**What differs from the sheet, on purpose** (also in `allanFcl.deviations` and each `derived.<name>.deviation`): the game's own
non-penalty xG instead of xG - 0.76 x penalties; fouls are not added to tackles attempted except in the column named "% Des
(c/ faltas)", which is the sheet's `tackleSuccessWithFouls`; the sheet's slips are not copied (Faltas sofridas reading
possession lost, Titular % reading the wrong column, the penalty xG subtracted twice, `AP` of Goleiros dividing by passes,
IPO's distance term, the minutes added to "acoes com bola" in Time); IPO / IVO lack the sheet's `sqrt(minutes / 900)` factor
(the minimum minutes does that job). **Not readable yet** (follow-ups in #181): OCG proper, the goalkeeper's xGD, career goals,
man-of-the-match per 90.

**Time Estatisticas** is a per-player table of the XI plus a block that adds the XI's columns up: use `pool: "squad"` with
`players` = the XI's ids and the `team` view; add the block by hand (`views.team.teamBlock`), saying it is the sheet's sum of
per-90 figures and not the team's real total.
