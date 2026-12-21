# Big Walk game internals

Two layers. The first sections were recovered by the community from game 1.5.1 and are
only partly re-checked. Sections marked **1.6.0** come from this repo's own work: read from
the signature and ISIL dumps, and where it says "in game", seen working by a player. Nearly
all in-game checks were made with one player. Confirm any name in `out/Assembly-CSharp.txt`
before relying on it. All types are in `Assembly-CSharp` unless noted.

## Player

`PlayerCharacter : NetworkBehaviour` is the root controller of one body.

- Static `List<PlayerCharacter> allPlayerCharacters`.
- Public component fields include: `hands, arms, ground, head, mover, looks, poser,
  gestures, croucher, cameraMinder, cheater, grease, sleeper, faller, actions, sitter,
  jumper, sprinter, feet, platformer, collision, menu, playerNetworking`.
- Also `inputPlayer` (Rewired.Player), `rb` (Rigidbody), `cameraTransform`, `myAnimator`,
  `houseNetworkTransform`, `playerAudio`, `footstepSound`.
- `bypassUpdate`, `bypassLateUpdate`, `bypassFixedUpdate` gate a body's simulation.
- The local player is `Mirror.NetworkClient.localPlayer` (a `NetworkIdentity`); the game
  keys camera, audio listener, looks mode and footsteps off it.

Prefer the game's own APIs to moving transforms yourself:

| Goal | API |
| --- | --- |
| Teleport | `PlayerGrease.Teleport` (via `pc.grease`) |
| Local or remote appearance | `PlayerLooks.SetBodyToLocalMode` / `SetBodyToRemoteMode` |
| Stop a body sleeping | `PlayerSleeper.preventSleeping` |
| Per-player camera | `PlayerCameraReferences.playerCamera`, `PlayerCameraMinder` (`listenerMover` is the audio listener) |
| Movement | `PlayerMover` (field `pc`), `PlayerGround`, `PlayerArms`, `PlayerHands` (`dragJoint`) |

Signatures are not recorded here: read parameters, static or instance, and return types
from the interop assembly. The local `PlayerCharacter` is
`WorldManager.localPlayerCharacter` (null until the player has spawned; used in game). Whether these APIs replicate to other players by themselves is not established;
test with a second player before claiming it.

Dead in retail, do not build on them: `ghostMovementScalar`, `CmdSetGhost` (ignored). On
the host, setting `playerNetworking.NetworkisGhost = true` directly does work and syncs (in game).

Other cameras: `MotionCamera`, `MirrorCamera`, `CameraTrigger`, `CameraQualityManager`.
No Cinemachine.

## Menus and startup

`SplashMenu.OnEnable` / `ActionContinue` and `MicCheckMenu.OnEnable` / `ActionContinue`
are the startup gates; a postfix on `OnEnable` that calls `ActionContinue` skips them.

## Networking (Mirror)

- `HouseNetworkManager : Mirror.NetworkManager`. Host is server and client at once.
- `OnServerAddPlayer(conn)` starts the `AddPlayerDelayed(conn)` coroutine, which waits for
  subscenes, instantiates the inherited `playerPrefab` at a start position, then calls
  `NetworkServer.AddPlayerForConnection(conn, go)`. There is no player count check here.
- `LocalPlayerFullyReady` / `OnLocalPlayerFullyReady` signal that the local player is usable.
  Gate player-touching code on it.
- `enum PlayerCount { NotSet=0, PlayerCount2=2, PlayerCount3=3, PlayerCount4=4 }` is the
  lobby variant (`PlayerCountSwapper`, `PlayerCountMenu`). It caps connections, not bodies.
- `NetworkServer.AddPlayerForConnection` fails if the connection already has an identity.
  To hand a connection a different body use
  `NetworkServer.ReplacePlayerForConnection(conn, go, keepAuthority)`; the old body stays
  alive without authority and `NetworkClient.localPlayer` re-points.
- Removing extra bodies has crashed other mods. Avoid it in a first version.
- Movement replicates through `HouseNetworkTransform` on bodies the client has authority over.
- Custom messages: `NetworkClient.RegisterHandler<T>` / `NetworkServer.RegisterHandler<T>`.

Who needs the mod:

| Change | Needs |
| --- | --- |
| Local UI, camera, graphics, input, your own body's movement | Only you |
| Spawning, world state, lobby rules | The host |
| Anything encoded in what clients send each other (voice range, new messages) | Everyone |

## Proximity voice (Dissonance)

- `VoiceProximityBroadcastTrigger` and `VoiceProximityReceiptTrigger` derive
  `BaseProximityTrigger<T>`; base room name `GridProximityChat`.
- Cell size is `_range * 2`; a cell's room name is the base name plus `floor(pos / size)`.
  Players hear each other only where generated room names match.
- **Raising range on one client alone makes that client hear nobody**, because its cells no
  longer line up. Range is a lobby-wide constant. `set_Range` rebuilds the grid, so it is
  safe to change at run time if every client changes it together.
- A host-only alternative is to hook the Dissonance server relay
  (`Dissonance.Networking.Server`), but each listener's `AudioSource` still applies 3D
  rolloff (`PlaybackOptions.IsPositional`, `AmplitudeMultiplier`), so check audibility first.
- `MirrorIgnorancePlayer : NetworkBehaviour, IDissonancePlayer` is the per-player voice object.
- `PlayerCheater._voice2DToggle` switches to non-positional voice; useful for testing.

## The bell effect ("speechless", read from 1.6.0 signatures)

- `SpeechlessZone : MonoBehaviour` has `innerRadius`, `outerRadius`, a `playerZone` and a
  `noVisualZone`. `PlayerSpeechless` (on `pc.speechless`) holds the zone the player is in
  and computes `speechlessness` each frame with `GetDepth(zone, samplePoint)`, then
  `RefreshPostProcessing()`. `PostProcessingManager.speechlessPPVolume` is the colour drain;
  `SpeechlessSound`, `GlobalAudioEffects` and `PlayerLooks.SetSpeechlessness` follow it.
- The effect is computed on each client from that client's copy of the zone. Verified at
  run time: the zones are plain scenery with **no NetworkIdentity, Prop or Rigidbody**, so
  moving one on the host does not move it for unmodded clients.
- A 2-player world has two: `.../EndingGate 2Player/.../SecondGate/SpeechlessField` (inner 40,
  outer 70) and `.../SilentGauntlet 2Player/.../Level7/SpeechlessField` (inner 90, outer 120,
  with a `NoSpeechlessVisualsZone`). The `SpeechlessZone` component sits on a child named
  `SpeechlessFieldToggleable OnOrAnimating`; the `PlayerZone` trigger is on the parent.

## Useful networked player calls (1.6.0 signatures, on `PlayerNetworking`)

`CmdSetHeadState(Vector2)`, `CmdSetControlsVelocity(Vector3)`, `CmdPickUpPlayer(PlayerCharacter)`,
`CmdDropHeldPlayer()`, `RpcReactToBeingPickedUp`, `CmdFellToFar()` / `RpcFellTooFar()`,
`ServerDropPropAutomatic(bool)`, `CmdSetMute(bool)`, `CmdSetGhost`, `CmdSetAudioGhost`,
`CmdSet2DVoice`. `PlayerGrease.Teleport(Vector3, Quaternion, bool preserveRotation)` and
`Teleport(Transform)` exist. `Corpse` is the body left behind holding a player's items
(`CreateAndSpawn`, `ServerEmptyAllPockets`, `ExpireDueToRevival`).

## Dev and cheat leftovers

The input path is compiled out (`PlayerCheater.Update` is empty, `CheckForCheat` returns
false) and the dev menu controller is gone, so there is nothing to switch on. These
components still have working bodies and can be instantiated and driven by a plugin:

| Type | Use |
| --- | --- |
| `CameraCheatMover` | Free camera |
| `SpawnEmCheat` | Spawn entities (shared world state) |
| `TrainCheater` | Move the train (shared world state) |
| `DevMenuRow.Assign` | Row widget only: label plus button wiring |

## Known hazards

- A crash on quit (EOS teardown, then an access violation in UnityPlayer) has been seen on
  modded Windows runs. Whether the loader causes it is unknown.
- `BepInExConfigManager` (F1) auto-lists every `Config.Bind` entry. It is a separate mod
  and its key collides with any mod that also binds F1.

## Publishing

Thunderstore community: <https://thunderstore.io/c/big-walk/>. A package is a zip with
`manifest.json`, a 256×256 `icon.png` and `README.md` at the root, and the DLL under
`BepInEx/plugins/`. Dependency string form: `BepInEx-BepInExPack_IL2CPP-6.0.755`. A version
number cannot be uploaded twice; keep the csproj `<Version>` and `[BepInPlugin]` in step.
Publishing is the user's decision each time.

## Driving a second player body from the host (verified in game, 1.6.0)

- Spawn: `Instantiate(NetworkManager.singleton.playerPrefab)` then `NetworkServer.Spawn(go, NetworkServer.localConnection)`. The host's own camera, controls and `WorldManager.localPlayerCharacter` are unaffected. The body counts in `PlayerCharacter.allPlayerCharacters`.
- A body runs its own movement only when `netIdentity.isLocalPlayer` is true (`PlayerMover.FixedUpdate` checks it; otherwise it is a smoothed remote puppet). Setting that flag about a second after spawn makes the game simulate the body on the host. Its commands (`CmdSetControlsVelocity`, `CmdSetHeadState`) sync it to clients because the host connection owns it.
- Input is read per body through Rewired `Player.GetAxis/GetButton/GetButtonDown(int actionId)`. All per-body logic runs inside `PlayerCharacter.Update/FixedUpdate/LateUpdate`, so a Harmony prefix/finalizer pair on those three sets a "this is my body" flag, and prefixes on the Rewired calls answer with synthetic input while it is set.
- Rewired action ids: 8 `moveY` (forward), 9 `moveX`, 11/12 `mouseLookX/Y`, 13/14 `stickLookX/Y` (13 turns the body), 15 `sprint`, 16 `jump`, 17 `use`, 20 `crouch`, 10 `drop`, 26 `sit`.
- A body with no camera throws in `PlayerCameraMinder.Update` every frame, which aborts the rest of `PlayerCharacter.Update` (no animation). Skip `PlayerCameraMinder.Update`, `PlayerSpeechless.Update`, `PlayerCaster.LocalUpdate` and `PlayerDecisions.Update` for that body.
- Destroying a player body runs `PlayerCharacter.OnStopClient`, which spawns a `Corpse` and empties pockets (`PlayerMisc.blockCorpse` exists). Prefer hiding a body over destroying it.
- The game's teleporter switch (`PeckEffectTeleporter.Peck`) does `misc.EmptyAllPockets()` then `grease.Teleport(...)` on the local player: the built-in "lose your things and move" path.
- `PlayerSpeechless.Update` sets strength from the distance between the player and `speechlessZone.transform`, using `innerRadius`/`outerRadius`, then reads `zone.playerZone.playersInZone` (must not be null).

## Reading native code offline

`tools/IsilDump` runs the Cpp2IL bundled in `BepInEx/core` over `GameAssembly.dll` + `global-metadata.dat` and writes per-type ISIL listings to `out/isil/IsilDump/<Assembly>/<Type>.txt` (about 2 minutes, 640 MB). `python3 tools/isil-summary.py <Type> <Method> [assembly] [--raw]` prints a method's named calls, string literals and fields. Use it to answer "who calls X" and "what gates Y" without a game launch.

## Player parts and how they update (1.6.0)

`PlayerArms`, `PlayerGestures`, `PlayerHead`, `PlayerRegistry`, `PlayerDecisions` and most
other `Player*` parts are plain classes (`: Il2CppSystem.Object` in the dump), not
MonoBehaviours. `PlayerCharacter.Update/FixedUpdate/LateUpdate` calls them by hand.

- **Head** (in game): `PlayerHead.SetHeadStateLocal` computes `headState` (a `Vector2`) from
  look input and the game syncs it. Overwriting `headState` in a postfix aims the head; the
  values behave as degrees, x sideways and y up. The head bone is `pc.registry.headBone`.
- **Model root** (in game): `pc.registry.root` is a transform named `dummy`, pivot 0.75 m
  below the body's. Scaling it resizes the model only; collision and speed do not change.
  Nothing about scale is synced, so each machine scales its own copy. `pc.kernal` is a
  separate child of the body.
- **Arms** (in game): Rewired buttons `waveLeft` = 18 and `waveRight` = 19 are read in
  `PlayerGestures.Update`. Pointing comes from `pc.decisions.leftHandIsPointing` /
  `rightHandIsPointing`. Synced state: `playerNetworking.NetworkleftArmWaving`,
  `NetworkrightArmWaving`, `NetworkleftArmPointing`, `NetworkrightArmPointing`. Wave alone
  raises the arm, point alone holds it forward, both together hold it out to the side.
- **A body the host drives is treated as the host's own player** (in game). The game then
  draws its arm HUD (`PlayerGestures.RefreshHud`) and first-person arms
  (`PlayerArms.LateUpdate` -> `UpdateScreenSpaceArms`, meshes `arms.localLeftArmSpline` /
  `localRightArmSpline`) on the host's screen. Skip `RefreshHud` for that body, set
  `netIdentity.isLocalPlayer` false for the length of `PlayerArms.LateUpdate`, and force the
  local arm renderers off; the world arms are `leftArmLimbSpline` / `rightArmLimbSpline`.
- **Colour** (in game): bodies are coloured through per-renderer property blocks
  (`PlayerLooks.lookColorPropertyName`, also `_Color` and `_BaseColor`), and the game
  reapplies its own, so an override must be put back regularly.
- **Carrying a player** (log): on the host, `carrier.playerNetworking.UserCode_CmdPickUpPlayer__PlayerCharacter(victim)`
  puts the victim into the carrier's `registry.grabPose` (a `PlayerPose`); the victim's
  `poser.currentPose` then equals it. The victim leaves through `PlayerActions.ActionExitPose`,
  which `PlayerDecisions.Update`, `PlayerGrease.Teleport` and `PlayerPoser.Update` call;
  a prefix on it can hold them. `UserCode_CmdDropHeldPlayer()` exists (not tried).
- `me.actions.ActionDropPropOrPlayer()` and `me.misc.EmptyAllPockets()` drop what the local
  player carries (in game).
- Speeds measured in game: walk about 2.0 m/s, sprint about 3.5 m/s.
- Every use of a switch, including the one a held item fires when used, passes through
  `TrackedPeckState.DoPeck(PeckContext peckContext, bool isPrediction)` on the host; `peckContext.GetProp()` and
  `GetPlayerCharacter()` say what and who (hook installed; item names not yet checked).

## World and time (1.6.0)

- `NetworkManager.startPositions[0]` is where a session starts (in game).
- Night: `Enviro.EnviroManager.instance.isNight` (assembly `Enviro3.Runtime`; compiles, not tried).
- `Mirror.NetworkTime.time` is a clock all machines share. Deriving "when" and "which" from
  it lets every machine make the same random choice with nothing sent (not tried with two players).
- Layers to leave out of world raycasts: `Player`, `PlayerSegment`, `GhostPlayer`, `Ignore Raycast`, `UI`.

## Sound (1.6.0)

`AudioPlayHelper`, `AudioSourceController`, `AudioAsset`, `AudioScatterContainer`,
`AudioRandomContainer` and `SoundCue` are in the `AudioSystem` assembly (`out/AudioSystem.txt`).

- A plain Unity `AudioSource` with `spatialBlend = 1` plays fine in game (log). The game's
  own route is `AudioPlayHelper.Play(AudioAsset, ...)`, returning an `AudioSourceController`
  with `FadeOut` (in game: the bell drone plays the `AudioAsset` in the field
  `SpeechlessSound.EmitterLoop`).
- Ambience: `AmbiencePlayer.Instance.SoundData` (`AmbienceSoundData`) has `Sounds[]`, one
  `AmbienceSound` per biome (`BiomeName`, layer containers, `ScatterSounds`).
  `AudioScatterContainer : AudioRandomContainer` has `Cues` (`SoundCue[]`, each with a
  `Clip`) and `MinInterval` / `MaxInterval`. `Resources.FindObjectsOfTypeAll<AudioScatterContainer>()`
  finds them by name in a loaded world.
- Animal sets, named `ambScatter_<x>_scrt` or `_sctr`: `bird_kookaburra` (25 clips, up to
  22 s), `bird_magpie` (14), `bird_magpie_quiet`, `bird_woodland_chirp`, `bird_woodland_quiet`,
  `bird_woodland_sing`, `bird_heath_chirp`, `bird_heath_quiet`, `bird_heath_whip`,
  `bird_marsh_chirp`, `bird_marsh_sing`, `bird_coastal_gull`, `bird_coastal_gull_quiet`,
  `frog_rainforest`, `frog_marsh`, `cricket`. Other cues include `sfx_flare*` and `sfx_foliage*`.
- Full list for a world: `BigScary.DevTools` writes `BepInEx/audio-dump.txt`.

## Microphone and voice (1.6.0)

- `Dissonance.Audio.Capture.BasicMicrophoneCapture` has `IsRecording`, `Device` and `Clip`,
  the looping Unity microphone `AudioClip`. Read recent samples with
  `Microphone.GetPosition(device)` and `clip.GetData(Il2CppStructArray<float>, offset)`,
  which wraps (log: capture and playback worked on the speaker's own machine).
- This reads only the local player's voice. Other players' voices arrive through
  `PlayerVoicePlaybackControl` (`voicePlayback`, `dissonanceSampleProvider`,
  `playerCharacter`, `FindByPlayerName`); not tried.
- The game's own cave echo: `SelfEcho`, `LocalVoicePlayer`, `EchoRemote`.

