# Two-player test checklist

The mod has mostly been tested by one player. This list covers what only a second player
can show. One person hosts; the test keys below work for the host only.

## Before starting

- Both players install the same version and see `Loaded version …` in `BepInEx/LogOutput.log`.
- Both set `Verbose = true` under `[Debug]` in `BepInEx/config/com.bigscary.hunter.cfg`
  (the file appears after the first start of the game).
- Walk at least 40 m away from where the session starts. Nothing appears near the start.
- The log is overwritten at every start of the game. **Save a copy before starting again.**

## What to try

"Apart" means more than 30 m from each other; "together" means within 10 m.

| # | Do | Expect |
|---|---|---|
| 1 | Apart. Host presses **F9** (black). Guest walks over to watch from 15 m or more. | Both see an all-black body chasing the host. Near it, each player's own screen loses colour and their own voice fades; both hear a deep drone. |
| 2 | Guest walks right up to the host during the chase. | The hunter turns and runs away, then vanishes. |
| 3 | Stay apart for a minute or two without pressing anything. | A hunter comes for one of you on its own. Let it catch the **guest**: the guest is sent to the start and has lost what they carried. The host is not moved. |
| 4 | Apart. Host presses **F4** (blue). | Both see it walk backwards with its arms flailing, on the hunter and not on the host's own screen. Both hear a kookaburra from it, at the same moments. |
| 5 | Apart. Host presses **F2** (yellow) and talks. Then the guest stands near it and talks. | It follows the host and stops a few steps short. Each player hears only their own voice repeated. It never catches anyone. |
| 6 | Host presses **F8** (red). The host looks away while the **guest** looks straight at it, then the guest looks away too. | It stands still while either player looks at it, and its head follows the nearest player. It moves only when nobody looks. |
| 7 | Stay together in one spot for a minute without pressing anything. | The red one appears somewhere out of sight. Both walk 40 m away: it vanishes. |
| 8 | Outdoors. Host presses **F3** (green). The guest lets it reach them. | Both see a giant, four times normal size. It picks the guest up in its arms, holds them about 6 seconds, then the guest is sent to the start. Both hear a deep magpie call. |
| 9 | With a flare gun, if you have one: fire it while the black hunter chases you. | The hunter runs away. |
| 10 | **F10** while a hunter is out, then **F11**. | F10 makes it run away (the giant walks off); F11 makes it vanish at once. |

## Reporting

Note the step number and what each of you saw, and send both players' `LogOutput.log`.
Differences between the two screens are the most useful thing to report.
