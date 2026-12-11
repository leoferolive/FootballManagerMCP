---
name: fm-moneyball-recruitment
description: Find, compare and judge players by their numbers ("Moneyball") in Football Manager 27, using the football-manager MCP tools (get_competitions, get_competition_stats, get_squad, get_team, run_player_search, get_scouted_players, get_player_percentiles, get_player_history, find_replacements, get_squad_cost_benefit, get_function_scores, get_finances, get_live_match, get_scouting, scout_player, shortlist_player, create_shortlist, search_database, plus get_tactics and get_role_fit for the role). Use when the user asks who to sign for a position or role, for a replacement for a starter, whether a player is worth what he costs, who in their squad is under- or over-performing, whether to sell or keep someone, to score players on a function, to find who is hiding behind his attributes, or to build a shortlist from per-90 stats, xG, pressing, tackles, passing or similar numbers rather than attributes, or for "Moneyball Allan FCL <position>" (the FM27 spreadsheet's per-position table with a percentile per column).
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

"Moneyball Allan FCL <position>" (the per-position tables of Allan FCL's FM27 spreadsheet, with a percentile per column) is
the main flow: section 13. The rest of this file is the toolbox it and any other question draw on.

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
   `scanLimit` results (2000 by default, up to 5000; `scanned` vs `total` says how much was covered; `moved` counts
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
| xA, key passes, chances | `expectedAssistsPer90`, `keyPassesPer90` (total, set pieces included), `openPlayKeyPassesPer90` (open play only, ~7% lower), `chancesCreatedPer90` (= the game's OCG, "Oportunidades Claras de Golo criadas") (creating) | `ExpectedAssistsPer90`, `KeyPassesPer90`, `OpenPlayKeyPassesPer90`, `ChancesCreatedPer90` |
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
entertainment indexes and the attribute functions are in sections 9 to 11, the Allan FCL views in section 13; build any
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
- **One table per position**, never one mixed table. For a position the user knows from Allan FCL's sheet use its view
  (section 13); otherwise the columns you pulled, around the name, club, age, minutes and rating. With `format: "table"`
  and `columns` (requer #163 E) ask the tool for it; otherwise build the markdown table yourself.
- **Percentile colour scale**: green from the 65th percentile up, red up to the 30th, no colour between (use the `.pct`
  columns of `columnPercentiles`, or percentiles from `get_player_percentiles`). Where colour isn't rendered use `++` and
  `--`. Lower-is-better columns (possession lost, fouls, goal mistakes) are already flipped in a percentile; in raw
  columns flip the scale.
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

## 9. Scoring a profile (get_function_scores)

There are no stored weighted profiles: the server holds no weights, and neither does this skill. When the user gives
weights for a function, or asks for a function's score (section "Attribute functions" below), pass them to
`get_function_scores` (requer #163 B) as `profile` (`{component: weight}`, a metric key, a sum `a+b`, `attr.<Name>` or
`rating`), with `caps`/`floors` for `normalization: "cap"` or the default percentile, `minMinutes: 900` and `pool` (`league`,
`search`, `shortlist`, `recommendations`, `squad` or `players` with ids, requer #163 D). A metric the user defines
(an index of a spreadsheet) goes in `derived`. Attribute profiles are read only for the user's squad and the scouting lists
(players of other clubs have none).

**Weights are always positive: the direction comes from the catalogue or from `invert`.** `get_function_scores` refuses a
zero or negative weight (except inside `derived`, where a sign is part of the sum). A metric where less is better and that
the catalogue already flips (`possessionLostPer90`, `foulsPer90`, `goalMistakesPer90`, `concededPer90`) takes a plain
positive weight. `invert` is only for a metric the catalogue doesn't flip.

The weights are the user's opinion, and a score is not comparable across positions.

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

**Function before position.** Settle the function (the seven attribute functions below, or section 5's table), then the position.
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
below 1 is the team comparison). `allanEffortScore` (requer #163 C) is the FM27 spreadsheet's "Placar de Esforco": a heuristic on season totals (tackles won and key tackles dominate; values around 1000+), only fair between players of similar minutes; `effortPer90` is the per-90 view.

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
| Passes Ch (Pass D, Passes Decisivos) | key passes, total (validated against the game's export) | `keyPassesPer90` (`openPlayKeyPassesPer90` is the open-play subset, ~7% lower) |
| OCG | clear-cut chances created | `chancesCreatedPer90` (exactly OCG: equal on 65/65 players of the game's export; `ClearCutChances` itself is never answered, and is not needed) |
| Fnt | dribbles ("fintas") | `dribblesMadePer90` |
| Cr T, Cr C | crosses attempted, completed | `crossAttemptsPer90`, `crossesCompletedPer90` |
| CT-JA, CC-JA | open-play crosses attempted, completed (inferred, not confirmed in game; "JA" is jogo aberto) | `openPlayCrossesAttempted`, `openPlayCrossesCompleted` and `...Per90`, `openPlayCrossCompletionPercentage` (creating, #163 A) |
| Cabs, Cab A | **Cabs = headers won, Cab A = headers attempted** | `headersCompletedPer90` (Cabs), `headerAttemptsPer90` (Cab A), `headerCompletionPercentage` |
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
| Golos DS, Jogos DS | probably national-team goals, caps | not read by MCPFM |
| Altura, Pe Preferido | height, foot | `usage.heightCm` (#163 A), `foot` |
| Valor Estimado, Salario, Expira | value, wage, contract end | in `get_competition_stats`, `get_scouted_players` and `get_squad` rows |

Rates in the view that use "/90" (Poss Con/90, Cab Dec/90, Sprints/90) are already per 90. Distance is a season
total in km; divide it by games.

## 12. Credits

The per-position views, formulas and thresholds in `presets.json` `allanFcl` come from Allan FCL's "Moneyball FM27"
spreadsheet; the attribute functions and the CAA/CDA rates from MustermannFM's "Function Analysis" sheets and his video.
Only facts (columns, formulas, thresholds, attribute lists) are reproduced here; the third-party files are not part of
this repository.

## 13. Moneyball Allan FCL (the FM27 spreadsheet's views)

When the user asks for **"Moneyball Allan FCL <position>"** (or "the Allan sheet", "the FM27 Moneyball spreadsheet", a tab by
name), reproduce the tab of Allan FCL's "Moneyball FM27" as a table: the sheet's columns, each with the value and the place
of that value in the pool. It is the `allanFcl` section of `presets.json` (issue #181).


**What the sheet is, and is not.** Each tab is a table of per-90 and percentage columns; it has **no weighted score, no
ceilings, no S/A/B/C grades and no minimum minutes**. Its judgement is visual: a three-colour scale per column (minimum /
median / maximum of the rows pasted in it) and quintile arrows, which is a **percentile within the pool**. Only a few
thresholds are fixed (`bands`; a view's own `bands` override the defaults: rating 6.6 / 6.65 / 7.0 in Zagueiros, Laterais and Volantes, 6.6 / 6.7 / 7.0 in Armadores, Avancados and Time, 6.59 / 6.99 / 7.0 in Goleiros, 6.69 / 6.97 / 7.0 in Box-To-Box, 6.5 / 6.7 / 7.0 in Overall), age 23 / 28 / 30 (Overall 15 / 25 / 32), heights per view in cm (centre-backs 180 / 184), minutes per game 75 / 90 (Overall 60 / 80). So never invent a score for it; say the order is yours (the rank profile of the view) and the sheet has none.

**Minutes cut (the user's rule; the sheet has none).** `allanFcl.minMinutes` holds it: from mid-season on use 900 to 1000
(`midSeason`, `midSeasonMax`); near the end of the season use about 2000 (`endOfSeason`). Choose by how far the league
season is: `get_competitions` / `get_matches` progress, or the game date against the league calendar. Early in the season
the user set no value: scale the cut down in proportion to the share of the season played and say so. Examples: Serie B in
August (past mid-season) uses 900-1000; the last rounds use about 2000. Always state the cut used in the answer.

**The call** (one per position group; `fw` is run for `ST` and again for `W`, the sheet has one tab for both):
1. Read `allanFcl.views.<id>` in `presets.json`: `positionGroups`, `rank.profile`, `columns` (and `extra` for a second call),
   and the `derived` entries its columns and rank name (`derived.<name>.parts` is `{metric: weight}`).
2. `get_function_scores` with `pool: "league"` (the user's league; another `competition` when asked; `search`, `shortlist`,
   `recommendations` or `squad` also work; `players` for at most 20 ids), `positionGroup`, `minMinutes` (the cut for the point of the season, see "Minutes cut" below),
   `profile` = the view's `rank.profile` (ordering only), `format: "table"` (or `csv`), `columnPercentiles: true`,
   `columns` = the view's column keys (a `key` as it is, a `sum` joined with `+`, a `derived` by its name), `derived` = the
   parts of every derived metric named, and `invert` = only the derived entries marked `lowerIsBetter` that are columns of this call (an invert key that is neither in the profile nor a column fails validation). Keep `limit` at 50 or less: every derived part is a URL parameter and the request line is limited to 8 KB (the real views are about 2.5 KB).
   The table has, after each numeric column, `<key>.pct`: where he stands among the scored players (0-100, higher is
   better, less-is-better stats flipped), the sheet's colour scale as a number.
3. Columns marked `byHand` (e.g. goalkeeper "% jogos sem sofrer", EB = DX / DV) are worked out by you from other columns of
   the table; show the arithmetic once. Columns marked `approx` are the nearest read, not the sheet's (the goalkeeper's xGD is not exposed): say so.

Example, "Moneyball Allan FCL Avancados na Serie B": `get_function_scores` with `competition` the Serie B, `positionGroup: "ST"`,
`minMinutes: 900` (Serie B in August is past mid-season), `profile: {"er": 1}`, `derived` = the `er`, `ipo`, `ivo`, `flairFw` and `npGoals` parts from the section,
`format: "table"`, `columnPercentiles: true`, `columns` = the `fw` view's columns, `limit: 30`; then again with `positionGroup: "W"`.

**Pool filtered by the game (`pool: "search"`).** To run the view over a pool the game itself already filtered (minutes, division,
value, age), set the game's search first with `run_player_search`, then score `pool: "search"`. Example: `run_player_search`
with `positions: ["ST"]`, `conditions: [{"condition": "Minutos", "min": 1000}, {"condition": "Divisão", "values": ["<division A>", "<division B>"]}]`
(names exactly as the game's add-condition list shows them, in its language), dry run first, then `apply: true` with the user's
agreement; then `get_function_scores` with `pool: "search"`, `positionGroup: "ST"`, the `fw` view's `profile` and `columns`,
`format: "table"`, `columnPercentiles: true`. The editor's minutes only take the steps 0 / 1000 / 2000 / 3000 / 4000 / 5000: use
1000 for the mid-season cut and 2000 near the end of the season (the "Minutes cut" above, rounded to a step), and still pass
`minMinutes` to `get_function_scores`. Several `values` for one condition become one row each, joined with Or; conditions
join with And unless `operator: "Or"`. The search may already hold conditions the user added by hand; the dry run lists them, and what a run does
with them is not verified (`keepExistingConditions` is not enabled yet): say so and check them in the game after the run. **Status (#185): setting conditions is not verified against the game yet and `apply` is
refused with "not verified"; the dry run validates and plans, and the search's current conditions are read back in the filters.
Until it is enabled, ask the user to add the conditions in the game's filter editor and then use `pool: "search"`.** Named searches that bundle all this (search, conditions, the minutes step by phase) are the "Recipes" below.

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
(the minimum minutes does that job). **Not readable yet** (follow-ups in #181): the goalkeeper's xGD, career goals,
man-of-the-match per 90.

**Time Estatisticas** is a per-player table of the XI plus a block that adds the XI's columns up: use `pool: "squad"` with
`players` = the XI's ids and the `team` view; add the block by hand (`views.team.teamBlock`), saying it is the sheet's sum of
per-90 figures and not the team's real total.

### Recipes (named searches, issue #188)

`allanFcl.recipes.list` holds named search recipes as **data**: "Avançados Brasil" (ST, up to 29), "Pontas Brasil" (W: AML, AMR, ML, MR),
"Laterais Brasil" (FB), "Volantes Brasil" (DM), "Zagueiros Brasil" (CB), "Goleiros Brasil" (GK, up to 33), all over the Brazilian divisions A, B
and C, plus the **"Jovens"** variant in `recipes.variants` (the recipe's `search.maxAge` becomes 23: "Avançados Brasil Jovens"). A recipe is
`{search, conditions, divisions, pool, rank, costBenefit}` (`recipes.format` describes each). It holds no weight and no score: the view's `rank`
and the user's cuts are all there is.

When the user asks for a recipe by name ("busca Avançados Brasil", "Pontas Brasil Jovens"), follow "Pool filtered by the game" above (it holds the rules for
conditions: names in the game's language, minute steps, Or/And, what is and is not verified); a recipe only supplies the values:
1. **Dry run with search + conditions.** `run_player_search` with the recipe's `search` (positions, positionFamiliarity, minAge / maxAge, quickFilters,
   interestType / interestLevel; the variant's override wins) and its `conditions` (already in the tool's argument shape; drop the metadata keys `note`
   and `phaseMin`; take `Minutos`'s `min` from `phaseMin` by how far the season is: `midSeason` 1000, `endOfSeason` 2000). It is a dry run by default: it validates the
   labels against the game, plans, and returns what the user's search holds now, conditions included. Show them that, and the division labels the editor
   offers (the recipe's Série B and C labels were seen live, Série A is presumed: confirm it; also check the league names with `get_competitions` for the fallback).
2. **Apply the search only, after the user agrees.** Applying conditions is not verified yet (#185), so apply with `search` and without `conditions`. Applying replaces
   the user's rules and quick filters; what it does with conditions they added by hand is not verified (`keepExistingConditions` is not enabled): say so, and have them check the
   filter editor in the game afterwards.
3. **The user adds the conditions by hand** in the game's filter editor (the recipe's `conditions`: divisions, minutes at the phase's step), then say when done.
   **Or** use the fallback: `pool: "league"`, one call per `recipe.divisions` (`competition` = each, as `get_competitions` names them), `positionGroup` and `minMinutes`
   (900-1000 mid-season, about 2000 at the end, "Minutes cut"); filter the age in the table (the league pool has no age filter) and say so.
4. **Score and read.** `get_function_scores` with `pool: "search"`, `positionGroup` = the recipe's group, the view's columns, `columnPercentiles: true`, the view's `rank.profile`
   and `derived` as in "The call"; pass `minMinutes` at the cut too. Present as above, naming the pool and the cut. Add the value-for-money columns below when asked
   (or as the last block when a budget is set).

**A recipe from the current search.** "Salva esta busca como receita": read the user's current filters (`get_scouting`, or the `before` of a `run_player_search`
**dry run**, never an apply) and write the recipe text to paste from `recipes.fromCurrentSearch.template`: `quickFilters`, interest type and level from the filters; positions, ages
and grade from the rules (the game's labels in its language: map each to the tool's value); the editor's conditions from `filters.conditions[]` (name, comparison, min / max,
value, operator), copied as they were read into the recipe's `conditions` (game-language names). Ask the user only when `filters.conditionsUnread` is true or `filters.otherConditions` > 0
(conditions the game didn't let us read): say "N conditions not read" and ask them to list those. Name the recipe as they say, pick the view from the positions, and give them the
text; nothing is stored by the server.

### Value for money (cost-benefit, issue #189)

"Avançados Brasil custo-benefício": the sheet's performance index of the view **over what the player costs**, with price columns as numbers.
- Price columns of `get_function_scores`: `valueMin`, `valueMax`, `valueMid` (the numbers in the game's value range text, e.g. "10m R$ - 25m R$", **in the
  user's currency**; the game gives no raw value; "m" is mil in pt-PT, "M" millions; **verified for a pt-PT display only**: another language's display (an English "£1.5m")
  would be misread, and text the parser can't read with certainty, e.g. "10 mi" or "1,500M", gives an empty cell instead of a guess) and `wageAmount` (raw **GBP per week**, as `wageRaw`).
  In the shortlist / search / recommendations pools a player's contract wage is used when it was read, otherwise the **low end of the wage range the scouts say he'd ask**
  (the same fallback for the value text), so one column can mix contract wages and demands: say so. Less is better, so their `.pct` is flipped (cheap = high). A player with no value or wage read has none.
- `ratios` is the generic mechanism, with no weights in the server: `{name: "a/b"}` or `"a/b*scale"`, each side a catalogue metric, a price column, `rating` or a
  `derived` metric. The recipe's `costBenefit.ratios` is `{"custoBeneficio": "er/valueMid*1000000"}`: the view's index (`er` for fw, `ico` for am, `rating` otherwise) per million
  of the user's currency. Pass the `derived` parts the index needs as usual; the ratio is a column (`custoBeneficio`, with `custoBeneficio.pct`) and can be the `profile` to rank by it.
  A metric over a price is "more is better"; a price over a metric is "less is better"; if the parts disagree it is "more is better" (use `invert`).
- **Default reading: both percentiles side by side** (`er.pct` or `rating.pct` against `valueMid.pct` / `wageAmount.pct`): high on both = good and cheap; the difference is yours to work out (show the arithmetic once).
  The ratio is secondary because it is **dominated by price**: ratings barely vary while values vary by orders of magnitude, so `rating/valueMid` is roughly "cheapest first" (the
  `er` and `ico` indices vary more, but the same applies). Say so whenever you sort by it.
- Ratios may refer to a `derived` metric, a price column, `rating` or a catalogue metric; one that names another ratio is read only if that ratio comes earlier in the request, so prefer `derived` for chains.
- **Budget.** Call `get_finances` first. `maxValue` = `transferBudget.remaining.display` (the user's currency, the unit of `valueMid`) parsed with the same rules ("12,5M R$" becomes 12500000);
  **never pass `amount` (the raw GBP) as `maxValue`**: it is another unit. `maxWage` = the wage budget's remaining raw `amount`, assumed GBP per week like `wageAmount` (not verified). They cut the
  pool: players with a known value or wage above it are out (percentiles are then among the affordable); players with none read stay and the answer warns how many (flag them).
  Say which budget and which figure you used; if the user gives their own limits, use those.

Example, "Avançados Brasil custo-benefício" (mid-season, the user's conditions in place):
`get_function_scores` with `pool: "search"`, `positionGroup: "ST"`, `minMinutes: 1000`, `profile: {"custoBeneficio": 1}`, `derived` = the `er`, `ipo`, `ivo`, `flairFw`
and `npGoals` parts, `ratios: {"custoBeneficio": "er/valueMid*1000000"}`, `maxValue` = the remaining transfer budget, `maxWage` = the remaining wage budget (raw),
`format: "table"`, `columnPercentiles: true`, `columns` = `name`, `age`, `club`, `minutes`, `rating`, `er`, `valueMin`, `valueMax`, `valueMid`, `wageAmount`, `custoBeneficio`.
Present: lead with `er.pct` beside `valueMid.pct` / `wageAmount.pct`, then the table sorted by `custoBeneficio` (price-dominated: say so), the budget used, and the caveats: ER is the author's index; the value is a range (say which end you used:
`valueMid`); the ratio rewards cheap players with a thin pool of minutes; the squad itself is read by `get_squad_cost_benefit` (#60), not by this.
