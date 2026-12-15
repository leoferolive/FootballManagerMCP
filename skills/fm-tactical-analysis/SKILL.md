---
name: fm-tactical-analysis
description: Analyse the user's Football Manager 27 tactics against their squad, their results and their opponents, and build or change a tactic in the game, using the football-manager MCP tools (get_tactics, get_role_fit, get_squad, get_matches, get_match, get_team, get_tactic_options, set_tactic). Use when the user asks to review, assess, improve or create a tactic, whether a tactic suits their players, which of their tactic slots to use, who should play where or in which role, why a tactic isn't working, how to approach a match or an opponent, or to set a tactic up for a match.
---

# FM tactical analysis

Turn the game's own data into a verdict on the user's tactics and a short list of concrete changes, and, when the user
wants, write a tactic into the game with `set_tactic`. Every tool reads the live game; only `set_tactic` with
`apply: true` and the dry run's `planToken` changes it, and only once the user has agreed to the plan.

## 1. Gather

1. Call `get_tactics`, always first. It covers the three slots with the game's effectiveness assessment, and the
   active tactic in full: formations, mentality, style, team instructions, and each lineup slot's player, position,
   role and role rating in both phases, with its player instructions (`instructions`: only the groups set or locked by
   the role; a group not listed is not set).
2. Call `get_matches`, always. It gives the season's record and every match with the shape the team lined up in, so
   results can be tied to the tactic actually used. Match each shape to a slot by its formation (the slots use
   different shapes). Open a few matches with `get_match` when a pattern needs explaining, e.g. the draws, or the
   games a tactic was used in. The game keeps no record of tactical changes made during a match (its
   `lineupRearranged` only says the shape changed or players swapped), and a change made during a match doesn't stay
   in the slot. Before reading a match's numbers as the tactic's, ask the user whether they changed anything during
   it: a low pressing count may be their choice, not the plan failing.
3. Call `get_role_fit` only for the positions the first pass flags (step 2). Use one call per position and phase,
   with the base code (`DC` for a DCL slot). Don't call it for every position by reflex.
4. Call `get_team` for the opponent when the question is about a coming match (how they play home or away, their
   shapes and regular starters), or about a result against them.
5. Call `get_squad` with `includeStats: true` when finishing or creativity is in question (xG overperformance, xG per
   shot, key passes), and with `includeAttributes: true` when a point hinges on attributes, such as pace behind a high
   line, stamina for heavy pressing, or a role's key attributes. Never set `includeHidden` unless the user has
   explicitly agreed in this conversation. For defending, pressing or goalkeeping questions (who wins the ball, who
   presses, is the keeper saving what the shots were worth) pass `statGroups` (`defending`, `pressing`,
   `goalkeeping`, ...) to `get_squad`, or to `get_team` for an opponent's squad; ask only for the groups the question
   needs, read each rate against the `usage` minutes (under 90 minutes there is only `usage`, under ~900 a rate
   misleads), and take a zero as a real zero but a group that is absent (`usage.detailed: false`) as "not tracked". An
   outfield player under ~9 km in `usage.distanceKmPer90` was only partly tracked.

## 2. Read the data

**Scales**
- Effectiveness scores run 0-100.
- Role ratings run 0-20. These are the game's stars, so 20 = five stars and each star is 4 points.
- A number is exact. A `{min, max}` object (e.g. `{"min": 15, "max": 17}`) is a range: the game's knowledge is incomplete.

**Rough reading of role ratings**

| Rating | Meaning |
|---|---|
| 17+ | Excellent fit |
| 15-16 | Good |
| 13-14 | Workable |
| 12 or less | A real weakness |

Compare against the squad, not in absolute terms: a 15 is the best available if nobody rates higher.

Role ratings are a blunt measure. They don't see a player's standout quality, such as a passer who makes a chance
every game from a role he rates 14 in. Before advising that a player be dropped or moved, check his match numbers (key
passes, chances created, xA) and ask the user what they see in him.

**Results**
- xG measures the chances, goals the finishing. Goals well below xG over several matches point to finishing; low xG
  with plenty of possession points to chance creation (shots from poor positions, low xG per shot).
- Possession says who had the ball, not who was better. A low share away from home means the opponent was allowed
  the ball, which is a choice of the tactic as much as of the opponent.
- A few matches are a small sample. Say so when a pattern rests on three or four games.

**Effectiveness parts**
- **Player ability** is role suitability (familiarity) plus capability (quality).
- **Player buy-in** is mostly about the manager, not the tactic. Report it, but don't fix the tactic for it.
- **Tactical understanding** breaks down by area, plus complexity and comprehension. Understanding grows through
  match exposure and training.

**Inactive slots**
- They are rated with the current eleven moved in by slot index, which is what switching would do. A player can look
  misplaced there, e.g. a winger landing in a DM slot.
- Judge a slot's potential by its shape and roles, and by who in the squad could fill them.
- Don't judge it by the effectiveness of today's eleven alone.

**Preferred foot**
- `foot` in `get_squad`, in `get_team`'s squad, in `get_scouted_players` and in `get_competition_stats` gives
  `preferred` (`LeftOnly`, `Left`, `RightOnly`, `Right`, `Either`) and `left`/`right`, how well he uses each foot (1-20).
  What the game doesn't tell is left out, and `foot` itself is left out when nothing is known.
- A wide player who cuts inside (inverted winger, inside forward) usually has his stronger foot opposite to his side;
  a classic winger or a full-back/wing-back who overlaps and crosses wants it on his side; a full-back who tucks
  inside needs no particular foot. `Either`, or a weak foot of about 14+, works on both sides. A left-footed
  centre-back on the left of a back line helps build-up. Back it up with the position and the role, never with the
  foot alone.

**Keys, labels and position codes**
- Settings and roles come as keys, the game's English identifiers whatever language it runs in (`CentreForward`,
  `Positive`, `4231DMWide`), next to the game's labels in its display language. Keys are what `set_tactic` takes.
- Positions have English codes next to the game's label: `position` in `slots[].lineup[]` and in the active lineup,
  `positionCodes` in `get_squad`. DCL/DCR are the left/right of a central pair. Reason from the codes, not the
  labels. In an inactive slot `position` is inferred from the label (`positionInferred: true`; check it against the
  formation name) and is `null` when the label can't be told (a position
  the active tactic gives no clue to); then use the table below, and say so if you're unsure.
- Labels are in the game's language, and the position part of a slot label comes before the role in brackets
  ("MDCD (MAA)" = DMR). The same text can mean different things in a squad's `positions` than in a slot label.
  Seen so far: pt-PT with the game itself; French from the first version of this skill. Other languages follow the
  same pattern (position letters, then a side letter), so check a label against the codes before trusting it.

  | Code | pt-PT slot label | pt-PT squad `positions` | French slot label |
  |---|---|---|---|
  | GK | GR | GR | GB |
  | DR / DL | DD / DE | D (D) / D (E) | DD / DG |
  | DC, DCR / DCL | DC, DCD / DCE | D (C) | DC, DCD / DCG |
  | WBR / WBL | DAD (inferred) / DAE | DA (D) / DA (E), as in "D/DA (E)" | (not observed) |
  | DM, DMR / DML | MDC, MDCD / MDCE | MD | MDC, MDCD / MDCG |
  | MR / ML | MD / ME (inferred) | M (D) / M (E) | MD / MG |
  | MC, MCR / MCL | MC, MCD / MCE | M (C) | MC, MCD / MCG |
  | AMR / AML | MOD / MOE | MO (D) / MO (E) | MOD / MOG |
  | AMC, AMCR / AMCL | MOC, MOCD / MOCE | MO (C) | MOC |
  | ST, STR / STL | PLC, PLCD / PLCE (the last two inferred) | PL (C) | BTC, BTCD / BTCG |

  Letters: D = direita/droite (right), E = esquerda (left), G = gauche (left), C = central. In pt-PT, **MD means DM
  in a squad's `positions` and in formation names ("4-3-3 MD Com Extremos"), but in slot labels the DM is MDC and
  MD/ME would be the right/left midfielder.** In the squad's `positions`, a bracket lists the sides a position is
  played on, e.g. "MO (DEC)" = AMR, AML and AMC, and "D/DA (E)" = DL and WBL.
- Answer in the user's language, quoting the game's role names as the game writes them.
- Formation keys don't always match the shape the game shows (`343DMWide` is labelled 5-2-3): go by the label.

**Team instructions** are keyed by the game's identifiers (`Tempo`: `MuchHigherTempo`, `DefensiveLineBehaviour`:
`DropOff`, ...). Translate them into plain football terms.

## 3. Analyse

Work through these in order and keep notes. Only the conclusions go into the report.

1. **Which slot is strongest, and why.** Compare overall effectiveness and its parts across the slots. Say what drives
   the gaps (role suitability, capability, understanding) and the game's recommended styles.
2. **Squad fit in the active tactic.** For each lineup slot, in each phase:
   - Is the player's rating in the chosen role low compared with the squad? Flag 13 or below.
   - Does the same player rate 2+ higher in another role at that position (`roleOptions`)? That's an easy fix.
   - Does someone else in the squad rate 2+ higher there? Confirm with `get_role_fit`, and check that player isn't
     needed elsewhere.
   - Is a player out of their natural area, such as a DM playing on the wing?
3. **Coherence.**
   - Do the in- and out-of-possession shapes and roles balance? Look at who gives width, who creates, who runs in
     behind, and who covers when full-backs push on.
   - Do the team instructions fit the mentality, the style and the players? Examples: a high line or high line of
     engagement needs pace at the back; heavy pressing needs stamina and work rate; direct passing needs a target or
     runners.
   - Watch for instructions that pull against each other. A common one is a deep defensive line (or dropping off)
     with a high line of engagement and a hard press: the front presses high while the back sits deep, and the gap
     between the lines grows.
4. **Results by tactic.** Using `get_matches`, group the matches by the shape played. For each tactic, how did it do,
   home and away, and against which kind of opponent? Look at xG for and against and possession, as well as results.
5. **Understanding and complexity.**
   - Low-understanding areas are training priorities.
   - High complexity with low comprehension argues for simplifying instructions.
6. **Alternatives.** Use the other slots, the game's recommended styles, and how each tactic actually did, to judge
   whether the user should switch, adapt, or keep the current tactic for now.

Separate what the game says (scores, ratings, advice) from your own reasoning, and never invent attributes or ratings.

## 4. Report

Keep it tight. Use this structure:

1. **Verdict.** Two or three sentences: which tactic suits this squad best and the single biggest issue.
2. **Slots at a glance.** A small table: slot, overall, player ability, role suitability, tactical understanding, its
   record this season (matches, W-D-L, xG for and against), one line on its character.
3. **Main issues**, ranked, three to five. Each one cites the evidence: players, ratings, scores.
4. **Suggested changes**, each concrete and doable in the game: "Move X to Y", "Change Z's in-possession role from A to
   B (16 vs 14)", "Swap instruction ...", "Focus training on ...". Lead with the high-impact, low-risk ones.
5. **Watch out.** Uncertain data (ranges), hidden information you didn't use, and anything only the user can judge
   (e.g. a player's mood or a planned signing).

Offer to dig into a specific slot, position or player next, or to set the changes up in the game. Don't run more
tools unprompted once the report is delivered.

## 5. Set a tactic up in the game

When the user asks for a tactic to be built or changed in the game:

1. **Pick the slot.** Use slot 2 unless the user names another. If slot 2 holds no tactic, or one the user keeps for
   themselves, ask which slot to use. Writing a slot makes it the one the team plays, and it stays active.
2. **Scout the opponent first** with `get_team` when the tactic is for a match. Read how they play at the venue in
   question (`homeStyle` or `awayStyle`):
   - Their possession and PPDA say whether they'll sit off or press. A low block calls for patience and width; a high
     press calls for a way through or over it.
   - What their opponents manage against them (`against`) shows where they're weak, e.g. many crosses conceded.
   - Their shapes and regular starters show who you'll face where.
   Don't pick a plan for its own sake: a possession game built to break deep blocks fails against a side that sits
   off and counters (one such away game: 53% of the ball, 10 of 14 shots from distance, 0.8 xG against 3.5).
   **Build on what already works.** Check each slot's defensive record in `get_matches` (goals and xG against per
   shape) and keep the structure that protects the back line; adapt the attacking parts to the opponent rather than
   designing a new tactic. A redesign that conceded 6 in 2 matches replaced a setup that had conceded 3 in 10.
3. **Gather what you need.** `get_tactics` for the current state, `get_tactic_options` for the keys (styles,
   mentalities, each phase's formations, team instructions, player instruction groups), `get_role_fit` for the roles a
   position offers and who suits them, and `get_squad` for player ids and attributes. Choose players on ability and
   role fit; condition recovers between matches.
4. **Dry run.** Call `set_tactic` without `apply`. It checks every key, and every role against the player's role table
   at the position, and returns the planned steps. A 400 lists what's wrong. A step marked Unchanged is already in the
   tactic, often because the role sets it (playmaker roles take more risks): tell the user rather than present it as a
   change. When a step can't be applied, the dry run says so:
   the call returns an error "The plan can't be applied: ..." with the full report (the steps after it are Skipped);
   fix the cause and dry-run again. A good dry run returns a `planToken`: keep it for step 6.
5. **Show the plan** in plain football terms (shape in each phase, XI with roles and ratings, mentality, instructions),
   with the effects worth knowing:
   - A new style resets the mentality and every team instruction to the style's own.
   - A formation change reshuffles players across slots and resets roles: give the full lineup in the same call.
   - Bringing players in changes the team's selection, which every slot shares.
6. **Apply** with `apply: true` and the dry run's `planToken` (every other argument as in the dry run) once the user
   agrees. A 409 means the request or the tactic changed since the dry run, or the token expired (10 minutes) or was
   used: nothing was written, so dry-run again and show the new plan; never retry an apply without the user seeing
   what it will do. Each step comes back Done, Failed, Unknown, Skipped or Unchanged, with a
   `summary` line ("3 Done, 1 Failed, 5 Skipped") first; the first failure stops the rest. When some steps were written
   and one failed, the text starts with "Partially applied:": the Done steps are in the game, so fix the cause and send
   only what's left. When the game stopped answering or didn't show a step (Unknown), the text starts with "Not
   confirmed:": check with `get_tactics` before repeating anything. When nothing was written the call returns an error
   with the full report.
7. **Check** with `get_tactics(slot=N, includeRoleOptions=false)` (N = the slot just set, now the active one; the game's effectiveness rating of it is a useful verdict, and this is lighter than the full answer). Add `includePlayerInstructions=false` when no player instruction changed (it saves 22 reads of the game). Then ask the user
   to confirm on screen.

Lineup rules: to change who plays, list all eleven, each with a position in both phases; otherwise list only the
players to change. Player instructions replace a phase's whole list, except groups the role or position locks (a
defensive midfielder always holds position), which keep their option. To add or change one instruction, start from the
slot's current `instructions` in `get_tactics` (the unlocked ones with an `optionKey`) so the others aren't cleared. Leave out instructions a role already gives.
