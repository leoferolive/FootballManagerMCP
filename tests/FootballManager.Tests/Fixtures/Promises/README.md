Promises fixtures. `promises-active.json` is the shape of the plugin's answer for the manager's
`HumanActivePromisesMadeList` read with the user's manager and team as contexts (FM27 27.2.0), with synthetic names and
ids: no raw capture is kept here. The first two records are anonymised live ones (a promise to another club's manager to
use a loaned player, and a promise to a player to sell him; "Promiser" is the game's name for the person the promise was
made to; a promise without a target leaves the target values pending). The third, with a target, is constructed from the
property names (no live promise had a target yet). `squad-happiness.json` is the shape of `/squad` read for the
happiness paths, trimmed to four players (content, worried about playing time, asked to leave, area below neutral).
