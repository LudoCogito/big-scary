# Building blocks for hunters

What the game (1.6.0) and the mod can already do, grouped by the four parts of a hunter.
Status: **played** = the user saw it work in game; **log** = the log showed it working;
**untested** = written but never observed; **lead** = read from the game's code, never run.
Nearly everything was checked with one player only. Update the status when you learn more.

Look up game types in `out/Assembly-CSharp.txt` and method logic with
`python3 tools/isil-summary.py <Type> <Method>` before trusting a name here.

## Condition

| Need | Use | Status |
|---|---|---|
| Real players (no hunter) | `Util.RealPlayers()` | played |
| Alone / has company | `Util.HasCompany(p, real, radius)` | played solo; untested with two |
| In the starting area | `Util.InSpawnZone(pos)` (`[Hunt] SpawnZoneRadius` around `NetworkManager.startPositions`) | played |
| Outdoors | `Util.Outdoors(feet)`: nothing overhead for 60 m. Tree canopies may count as cover. | played |
| Night | `Util.IsNight()` (`Enviro.EnviroManager.instance.isNight`) | untested |
| Can a player see a point | `Util.CanSee(p, feet, halfAngle, maxDist)`. Exact for this machine's player (camera); for others only body heading plus head turn. | played solo |
| Line blocked by the world | `Util.Blocked(a, b)`, `Util.WorldMask` | played |
| A player used an item | `ScarePatch` on `TrackedPeckState.DoPeck` (host). The flare's item name is a guess (`[Scare] ScareProp = flare`). | untested |
| A player's speed or stillness | Position change between frames, on the host. `p.rb.velocity` is only known to be meaningful for this machine's own player and the hunter body. | lead |
| Indoors | `!Util.Outdoors(feet)` | untested as a condition |

## Body

| Need | Use | Status |
|---|---|---|
| Colour | `ClientSide.Paint(h, hex)`: property blocks on every renderer, reapplied twice a second because the game overwrites them | played |
| Size | `ClientSide.ApplyScale(h, s)`. `Visual` scales `registry.root` (a transform named `dummy`, pivot 0.75 m below the body's): model only, collision and speed unchanged. `Body` scales everything. | x4 Visual played; `Body` and sizes below 1 untested |
| Hide / show | `playerNetworking.NetworkisGhost` (host) plus `ClientSide.SetHidden` | played |
| Animal calls | `Calls.cs`: a clip from an `AudioScatterContainer` whose name contains the configured text, timed from `Mirror.NetworkTime.time` so machines agree. Plain 3D sound, not muffled by walls. | untested in game |
| Bell drone | `ClientSide.UpdateSound`: a loop from `SpeechlessSound` through `AudioPlayHelper.Play` | played |
| Colour drain, voice drain, distortion | `ClientSide.UpdateBell`: an inactive `SpeechlessZone` handed to each player's `speechless.speechlessZone` | played |
| Replay the player's voice | `Echo.cs`: reads the microphone clip (`Dissonance.Audio.Capture.BasicMicrophoneCapture.Clip`), distorts, plays from the hunter. Heard only by the speaker. | log; distortion untested |
| Any own sound | A Unity `AudioSource` with `spatialBlend = 1` on an object that follows the hunter | log |

Animal sets (`[Calls]` accepts any part of the name; the shortest match wins):
`bird_kookaburra`, `bird_magpie`, `bird_magpie_quiet`, `bird_woodland_chirp`,
`bird_woodland_quiet`, `bird_woodland_sing`, `bird_heath_chirp`, `bird_heath_quiet`,
`bird_heath_whip`, `bird_marsh_chirp`, `bird_marsh_sing`, `bird_coastal_gull`,
`bird_coastal_gull_quiet`, `frog_rainforest`, `frog_marsh`, `cricket`.
Other sounds exist as `SoundCue`s (for example `sfx_flare*`, `sfx_foliage*`). The DevTools
plugin writes the full list to `BepInEx/audio-dump.txt` 20 s after a world loads.

## Behaviour

The body is moved by answering the game's input reads while its own update runs
(`InputPatches`, values in `HunterState`). Rewired action ids: 8 move forward/back,
9 move sideways, 13 turn, 15 sprint, 16 jump, 17 use, 18/19 wave left/right, 20 crouch, 10 drop.

| Need | Use | Status |
|---|---|---|
| Walk to a point, around obstacles | `Feel()` then `Steer(to, sprint, stopAt)`; `Unstick(relocate)` | played |
| Follow someone out of sight | their breadcrumb trail, `TrailGoal` | played |
| Speed | walk is about 2.0 m/s, sprint 3.5. `pace` (0.1..1) scales walking; the `sprint` argument. | played |
| Walk backwards | `reverse = true` | played |
| Stop short of the target | the `stopAt` argument of `Steer` | untested |
| Head jitter | `HunterState.Jitter` (degrees) | played |
| Head looks at a player | `AimHead(player)`: writes `PlayerHead.headState` as degrees (x sideways, y up), limit 60 | played at small angles |
| Arms | `SetArms(l, r)`: 0 down, 1 up, 2 forward, 3 out to the side. `Flail()` randomises. | played |
| Jump | `Jump()` | played |
| Appear somewhere else | `body.grease.Teleport(pos, rot, false)` | played |
| Crouch, use, drop | Like sprint: an `[Input]` action id setting, a `HunterState` flag cleared in `Clear()`, answers in `InputPatches.Held` and `Down`. `PlayerCroucher` reads both held and pressed and has a toggle (`crouchIsToggledOn`) and blocks (`noCrouching`), and a crouched body moves at different speeds. | lead |

The body counts as the host's own player, so anything the game draws for "my" player (HUD,
first-person arms, camera, screen effects) must be skipped or redirected for it. See
`SkipPatches`. Expect this again with any new input.

## Reach

| Need | Use | Status |
|---|---|---|
| Send a player to the start without their things | `ClientSide.Caught(me)` on that player's machine | played |
| Hold a player in place | set `me.rb.position` each frame on their machine | played |
| Carry a player in the hunter's arms | host: `body.playerNetworking.UserCode_CmdPickUpPlayer__PlayerCharacter(p)`; the victim's machine blocks `ActionExitPose` via `ClientSide.BlockExit`. Carried at normal body height even when the giant is scaled. | log |
| Let go | `UserCode_CmdDropHeldPlayer()` | lead |
| Take what a player holds | `UserCode_CmdPickUp__PlayerHeldInformation` appears to move a held prop to the caller | lead |
| Empty a player's pockets | `p.misc.EmptyAllPockets()` on their machine | played (inside `Caught`) |
| Protection after a catch | `immuneUntil`, 15 s | played |
| Block one of a player's inputs | `InputPatches.Held` / `Down` return early with `if (!HunterState.InContext) return true;`; a block for this machine's player goes there. Sprint also has a toggle (`PlayerSprinter.sprintIsToggledOn`). | lead |
