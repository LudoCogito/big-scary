---
name: making-a-hunter
description: Use when adding a new hunter to the Big Scary Hunter mod for Big Walk (mods/BigScary.Hunter), or changing an existing hunter - when it appears, its colour, size or sound, how it moves and behaves, or what it does when it reaches a player.
---

# Making a hunter

## Overview

A hunter is a second player body that the host's game drives with fake controller input.
Only one is out at a time. Every hunter is described by the same four parts, and each part
has a fixed home in the code:

1. **Condition**: what players must be doing for it to appear, and where it appears.
2. **Body**: colour, size, sound.
3. **Behaviour**: how it moves and what makes it unsettling.
4. **Reach**: what happens when it gets to a player, and how it leaves.

**The split that decides where code goes.** The host alone decides and moves (`Brain.cs`).
Every machine, host included, dresses the body and applies what happens to *its own* player
(`ClientSide.cs`, `Calls.cs`, `Echo.cs`). The only thing the other machines know about the
hunter is one **kind letter** in its synced name. Anything a client must show or do has to
be derivable from that letter and the body's position.

**REQUIRED BACKGROUND:** the `modding-big-walk` skill, for the build setup, the test machine
and the rules (ask before installing, game closed, the user plays, never share game code).

## Step 1: fill in the hunter sheet with the user

Do this before touching code. Write it back to the user and settle the open points.

```
Name / colour word:
Condition:   who must be doing what, for how long | night only, day only or any time
             appears where (distance, hidden or in view, indoors/outdoors)
Body:        colour RRGGBB | size (1 = player) | sound (animal set + pitch, drone, echo, none)
Behaviour:   speed (walk, sprint, share of walk) | how it approaches | head | arms
Reach:       what happens to the player | at what distance | who is exempt
Leaves when: how a player gets rid of it | time limit
```

Points the user rarely states, so say which default you took:

- **Unstated parts borrow the black hunter's**: its lone-player condition, its exits
  (company within 10 m, flare, spawn zone, outrun, time limit) and catch-on-touch.
- **Read the request literally and say what follows.** "Never touches you" means it has no
  way to hurt anyone. "Shows up after a minute of standing still" will lose most draws to
  conditions that are met sooner.
- **A new condition joins the random draw** among met conditions, so it makes every other
  hunter rarer. A hunter that shares the lone condition splits that one share instead.
- **"Send back to start" drops everything the player carries.** Anything else done to a
  player's items risks removing something a puzzle needs; ask.

The five existing hunters, as sheets:

| Kind (letter) | Condition | Body | Behaviour | Reach | Leaves |
|---|---|---|---|---|---|
| Hunter `H` | alone 20 s | black, drone, bell effect | sprints half the time, head jitters | sent to start | company, flare, spawn zone, outrun, 180 s |
| Flailer `B` | alone (shared) | blue, kookaburra | walks backwards, arms random | sent to start | as black |
| Echoer `Y` | alone (shared) | yellow, replays your voice | walks, stops 4 m short, stares | nothing | as black |
| Watcher `W`/`w` | 2+ together 45 s | red, silent | creeps while unseen, frozen while seen (`w`), head tracks | sent to start, only while moving | all players 40 m away, 600 s |
| Giant `G`/`g` | outdoors 30 s | green, x4, deep magpie | half walking speed | picked up 6 s, then sent to start | roams 120 s, walks off (`g`) |

## Step 2: where each part goes

Find these by name; line numbers move. `references/building-blocks.md` lists what the game
can already do for each part and how well each piece has been tested. Read it before
inventing a mechanism.

### Always (every new hunter)

| Where | What |
|---|---|
| `Plugin.Version` | Bump it. An older client paints an unknown letter black and catches on touch; the version warning only fires when versions differ. |
| `Brain.Kind` | Append the new kind **last**. The test key index is cast straight to `Kind`. |
| `Brain.Tick`, the `key` line | Add the key with the next index. |
| `Brain.SetName` | Pick an unused letter. Lower case of the same letter = a second state clients must know about. A kind with no entry falls through to the watcher's letter. |
| `Plugin` fields and `Plugin.Load` | A config section with `Enabled`, `BodyColor`; a `Keys` entry; a `[Calls]` pair (set name, pitch). Every tunable number is a setting with a plain description. |
| `ClientSide.Tick` | Colour in the `Paint(...)` chain, and the **reach rule**. A letter with no rule of its own falls through to catch-on-touch. |
| `Calls.Tick` switch | A case for the letter, or it is silent. |
| `release/.../README.md` | Table row, how to get rid of it, key, settings. |

### Condition (`Brain.cs`, host)

- A new condition is a `PickX(real)` method like `PickTarget`, `PickGathered`, `PickOpen`:
  a per-player timer dictionary, players in the spawn zone removed, longest-waiting wins.
  Clear the dictionary in `Reset()` and where the others are cleared before `StartHunt`.
- In `Tick` (`Mode.None`/`Parked`): compute it, null it when disabled or night-only, add it
  to `n`, and give it **its own branch** in the roll chain; the last `else` is the giant.
- Sharing the lone condition instead: add the kind to `LoneKind()` only.
- Spawn point, picked in the `want == ...` line:
  - `FindSpawn`: behind the target at `[Hunt] SpawnMin..SpawnMax`. It looks down from 8 m
    up, so indoors it lands on the roof. Outdoor hunters only.
  - `FindHiddenSpawn(around, real, min, max, ...)`: unseen by everyone, on the same floor.
    Works indoors. Pass the new hunter's own distances.
  - `FindOpenSpawn`: open sky, level ground, room around it.
- The host cannot see a client's reach rule fire. It only notices a target jumping more than
  25 m ("caught or teleported"). A reach that does not teleport must be worked out again on
  the host from distance.

### Body (`ClientSide.cs`, `Calls.cs`, every machine)

- Colour: the `Paint` chain.
- Size: the `ApplyScale` call, which is wired to the giant (`giant ? GiantScale : 1f`), and
  `ApplyScale` itself reads `[Giant] ScaleMode`. A second sized hunter needs both made
  per-kind. Each machine scales its own copy.
- Animal call: `[Calls]` set name and pitch. Bell drone and colour/voice drain: the
  `kind == 'H'` tests on `UpdateBell` and `UpdateSound`. Voice replay: `Echo.cs`, keyed on `'Y'`.

### Behaviour (`Brain.cs`, host)

- **Variation on a chase**: stay in `Mode.Hunting` and branch on `kind` inside `Hunt()`, as
  the flailer and echoer do. Levers: `reverse`, `pace`, the `sprint` flag, the stop distance
  passed to `Steer`, `HunterState.Jitter`, `AimHead(target)`, `Flail()` / `SetArms(l, r)`.
  It inherits every `[Hunt]` exit in `Hunt()`: `GroupRadius`, `SpawnZoneIsSafe`,
  `GiveUpDistance`, `MaxHuntSeconds`, and "day broke" under `[Hunt] NightOnly`. Guard the
  ones the sheet does not want.
- **Its own movement**: add a `Mode`, then add it to `Out`, `ModeFor`, the `Tick` switch,
  the mode list in `Unstick` (or the first jam parks it), `LocalPlayerCaught` if it catches,
  and the `FleeKey` lines in `Tick`. Shape the method like `Watch` or `Roam`: exit checks
  first, `Feel()` every 0.1 s, one `Steer(...)`, then `Unstick(relocate)`.
- `pace` is set just before `Steer` and put back to 1 just after, as `Roam` does. Below
  about 0.4 `Unstick` no longer notices a stuck body (it tests `MoveY`, which `pace` scales).
- Never move the body by setting its position each frame; it walks by input so the game
  animates it. `grease.Teleport` is for appearing and for getting unstuck out of sight.
- `Park()` must put back whatever the behaviour left set. It already clears input, arms and
  `reverse`; add any new state there and in `Reset()`.
- Check `Flee()` and `Scare()`: both assume `Mode.Hunting` kinds.

### Reach

- **Done to a player** (teleport, held in place, screen or sound effects): that player's own
  machine does it in `ClientSide.Tick`, to `WorldManager.localPlayerCharacter` only.
  `Caught(me)` is "drop everything, back to start". The reach rules sit below
  `if (!active || Time.time < immuneUntil) return;`, so an effect that must outlast the
  hunter goes above that line. Reset its state on the `me == null` line, like `held`.
- **Done by the hunter's body** (picking a player up, posing arms): the host does it in
  `Brain`, through the body's own game methods.
- If the client must tell two states apart (may catch / may not), that is a second letter.

## Step 3: build, test, release

```bash
cd mods/BigScary.Hunter && ~/.dotnet/dotnet build -c Release -v q
grep -c -a 'SomeNewMethodName' bin/Release/BigScary.Hunter.dll   # a symbol, not a string literal
```

Install on the test machine as `modding-big-walk` describes, with the game closed. Saved
values in `BepInEx/config/com.bigscary.hunter.cfg` override new defaults (the file uses CRLF).

Ask the user to check, in this order, then read `BepInEx/LogOutput.log` (`[Debug] Verbose = true`
gives a status line every 2 s while a hunter is out):

1. The test key: colour, size, sound, movement, reach.
2. The real condition, with its timer setting lowered.
3. The other hunters' keys still work, and size is back to normal after a scaled one.
4. With a second player if there is one: everything in Body and Reach runs on their machine.

Say plainly which of these were not run. Then update the release README and zip
(`release/BigScaryHunter-<version>/`, dll under `BepInEx/plugins/`), and add the hunter to
the sheet table above and anything newly learned to `references/building-blocks.md`.

## Common mistakes

| Mistake | Result |
|---|---|
| No reach rule for the new letter | It sends players to the start on touch |
| No `SetName` entry for the new kind | It is announced as a watcher: red, and frozen when looked at |
| `FindSpawn` used for an indoor hunter | It appears on the roof |
| New kind added mid-enum | Every test key after it spawns the wrong hunter |
| Condition not given its own roll branch | It spawns as a giant, or the giant never spawns |
| New mode missing from `Unstick` | It vanishes the first time it gets stuck |
| Effect applied on the host for another player | Nothing happens on that player's screen |
| Arm or look input left set when parked | The next hunter inherits it |
| Verifying a build by grepping for a string literal | Always 0: strings are UTF-16 in the dll |
