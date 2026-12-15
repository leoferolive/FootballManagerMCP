# Working on MCPFM

Instructions for AI coding assistants (and anyone else) changing this repository. The README describes the project,
how to run it and how to contribute; this file holds the rules a change must follow.

## Build and test

- Always build with `-p:SkipDeploy=true`: without it, building the plugin (or the solution) copies the DLL into the
  game folder, which may be running or may not be the version you want to test.
  `dotnet build tests/FootballManager.Tests -c Release -p:SkipDeploy=true` builds the code the tests need.
- `dotnet test tests/FootballManager.Tests -c Release --no-build -p:SkipDeploy=true` runs the tests. Add tests for logic
  that runs without the game.
- Run `dotnet format` on the projects you changed; CI runs `dotnet format --verify-no-changes`.
- A change to the plugin, or to how a tool reaches the game, can only be checked in the game: say in the pull request
  what you tried, on which game version and in which display language.

## Follow the code around you

Clean Architecture per layer (Api, Application, Domain, Infrastructure), Mapster for every mapping, one type per file,
braces on every `if`, `Result` errors from the services, and comments that say what the game does and why.

## The game speaks the user's language: never base logic on its text

Football Manager runs in the user's display language, and so does every text it gives: names, labels, notes,
placeholders, even position codes. "No data to show" changes with the language, and so does the position code of an
inactive tactic slot (in Portuguese from Portugal a right-sided centre-back reads "DCD", and a mixed role such as
"MDCD (MAA)" is built from translated parts). Code that compares the game's text works in one language and breaks in
all others. The author of this fork plays in Portuguese from Portugal (pt-PT), so that is the reference language for
tests and live checks, but the code must not depend on it either.

- Pass the game's text through to the user, as it is: it's what they read on their screens.
- Decide with what doesn't change with the language: the game's keys and enum names (`InjuredNotInTraining`), property
  paths, ids, numbers and structure. A summary row is the one that adds up the others, not the one called "Total".
- Match keys whole: a part of a key also matches keys it wasn't meant for.
- When the game gives only text for something, look for a property that pairs it with a value (the plugin's `/schema`
  and `/catalog` list what a record holds), or let the game translate. Never keep a table of translations.
- In the pull request, say which game texts the code reads and why it still works in another language. Test it in a
  game that isn't in English if you can (the reference here is pt-PT).

## Writing to the live game

- Reuse the game's own records and follow the sequence the UI follows (open the menu, choose, confirm). Never build a
  record by hand and send it through `/native`: hand-built records have crashed FM27.
- One write at a time, never in parallel, and never while a match is live (the write guard refuses it). Prefer a dry
  run, then apply, then read back.

## Reading the game

- A read of another team (its report, squad, season) goes through `OwnTeam.ReadOtherTeamAsync`, which verifies and puts
  the user's own team back as the game's current one afterwards.
- A value the game left unanswered (a path in `pending` or `errors`) is missing, never empty or zero: it becomes an
  entry in the response's `warnings` (name the path, say what is missing), and no rule may read it as "no data" or "fit"
  (e.g. "all counts zero means no data" holds only when everything was answered).
