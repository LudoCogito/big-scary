---
name: modding-big-walk
description: Use when making, building, installing, testing or debugging a mod for the game Big Walk (House House, Steam appid 1478500), setting this repo up on a new machine, or reverse engineering the game - BepInEx, IL2CPP, Il2CppInterop, Harmony patch, Cpp2IL, ISIL, Mirror, Dissonance, Rewired, interop assemblies, LogOutput.log, Proton, winhttp, plugin does not load.
---

# Modding Big Walk

## Overview

Big Walk is Unity `6000.3.17f1`, **IL2CPP**, metadata **v39** (game 1.6.0). There is no
managed `Assembly-CSharp.dll`: a mod is a C# plugin loaded by **BepInEx 6 bleeding-edge
(IL2CPP), build be.794**, that patches the game at run time. Mods here are code only.

The working route is the **Windows build of the game**, on Windows or on Linux through
Proton. The plugin can be built on any machine with a .NET SDK, including a Mac. Running
the macOS build of the game with a loader was tried and abandoned
(`references/macos-loader.md`); do not restart that unless asked.

For the hunter mod specifically, use the `making-a-hunter` skill on top of this one.

## Rules

1. **Ask the user before** putting the loader or a plugin into a game folder, and before
   removing them. Refuse to swap files while the game is running (`pgrep -f "Big Walk.exe"`;
   on Windows `tasklist | findstr /i "Big Walk"`).
2. **The user launches and plays.** You build, install, then read the log. Do not drive the game.
3. **Never commit or share decompiled game code, interop assemblies or anything under
   `out/`.** They are the game's property and regenerate locally. Ship only the plugin DLL.
4. **Check names against this build before coding.** Grep `out/Assembly-CSharp.txt`;
   IL2CPP strips methods the game never calls, and notes from other versions go stale.
5. **Say who a mod affects**: only you, the host, or every player. Put it in the README.
6. **Report what was run.** "Builds" is not "works". Say which behaviour the user saw, which
   only appears in the log, and which nobody has tried. Almost nothing here has been
   tested with a second player.
7. Never enter the user's Steam password or Steam Guard code. Publishing a mod is the
   user's decision each time.

## Repo layout

| Path | What |
|---|---|
| `mods/<Name>/` | One plugin per folder; all share `mods/Directory.Build.props` |
| `mods/BigScary.Hunter` | The hunter mod (see `making-a-hunter`) |
| `mods/BigScary.DevTools` | Test aid, not for release: F5/F7 teleport between landmarks, F6 dumps puzzle states, and 20 s after a world loads writes every sound name to `BepInEx/audio-dump.txt` |
| `mods/BigScary.Probe` | Read-only diagnostics plugin; the pattern for answering a one-off question in game |
| `tools/InteropDump`, `tools/IsilDump`, `tools/isil-summary.py` | Reading the game's classes and code offline |
| `mods/BigScary.MacFix`, `tools/funchook-macos` | Leftovers of the abandoned macOS attempt |
| `out/` | Gitignored. Game-derived files: `out/win/` to build against, text dumps, ISIL |
| `release/<Mod>-<version>/` | README plus `BepInEx/plugins/<dll>`, zipped for players |

## Set up from scratch

Needs: the game on Steam and a .NET SDK, version 6 or newer (`dotnet --version`).

The commands in this skill are written for bash with the SDK at `~/.dotnet/dotnet`, as on
the machine this repo grew on. Elsewhere use plain `dotnet`; on Windows run them in Git
Bash or translate them to PowerShell. The game folder is Steam -> Big Walk -> Manage ->
Browse local files.

**To build and run a mod, steps 1 to 3 are enough**, with only `core/` and `interop/`
copied. Step 4 and the other two files are for reading the game's code.

**1. Loader into the game (with the user's agreement).** Download
`BepInEx-Unity.IL2CPP-win-x64` build 794 from <https://builds.bepinex.dev/projects/bepinex_be>
and unzip it into the game folder, so `winhttp.dll` sits beside `Big Walk.exe`. The stable
`6.0.0-pre.2` release predates this Unity version and does not work.

On Linux/Proton, Wine must load that `winhttp.dll`. Either set the Steam launch option
`WINEDLLOVERRIDES="winhttp=n,b" %command%` (the usual way; not yet tried here), or add
`"winhttp"="native,builtin"` under `[Software\\Wine\\DllOverrides]` in
`steamapps/compatdata/1478500/pfx/user.reg` with the game closed (works; keep a backup).

**2. First launch, by the user.** It takes a few minutes and needs internet. A good run ends
with `Chainloader initialized` in `BepInEx/LogOutput.log` and about 155 files in
`BepInEx/interop/`.

**3. Copy the build references into the repo.** `out/` is not in the repo: create
`out/win/`, then copy from the game folder (any copy method):

```
<game>/BepInEx/core/                                   -> out/win/core/
<game>/BepInEx/interop/                                -> out/win/interop/
<game>/GameAssembly.dll                                -> out/win/GameAssembly.dll      (only for IsilDump)
<game>/Big Walk_Data/il2cpp_data/Metadata/global-metadata.dat -> out/win/global-metadata.dat  (only for IsilDump)
```

**4. Make the text dumps** (once, and again after a game update):

```bash
~/.dotnet/dotnet build tools/InteropDump -c Release -v q
for a in Assembly-CSharp Mirror Rewired_Core AudioSystem DissonanceVoip; do
  ~/.dotnet/dotnet tools/InteropDump/bin/Release/net7.0/InteropDump.dll out/win/interop/$a.dll out/$a.txt
done
~/.dotnet/dotnet build tools/IsilDump -c Release -v q
~/.dotnet/dotnet tools/IsilDump/bin/Release/net7.0/IsilDump.dll out/win/GameAssembly.dll out/win/global-metadata.dat 6000.3.17f1 out/isil   # ~2 min, ~640 MB
```

After a game update: delete `BepInEx/interop/` in the game folder, have the user launch
once, then repeat steps 3 and 4 and rebuild every mod.

## Build, install, read the log

```bash
cd mods/BigScary.Hunter && ~/.dotnet/dotnet build -c Release -v q
grep -c -a 'SomeMethodYouAdded' bin/Release/BigScary.Hunter.dll   # proves the build is fresh
```

- Check for a **symbol** name. String literals are UTF-16 in the DLL and never match.
- Bump the `[BepInPlugin]` version with each change. After the user launches, the log has
  `Loading [<plugin name> <version>]`; that line proves the plugin loaded and which build ran.
- Install: game closed, copy the DLL to `<game>/BepInEx/plugins/`. If the game is running,
  leave the file somewhere else and say so.
- Over ssh to another machine, send scripts as `ssh -o BatchMode=yes <host> bash -s <<'EOF'`
  so the remote login shell does not matter. Connection details for this project's test
  machine, if there is one, are in the session's memory notes; otherwise ask the user.
- Log: `<game>/BepInEx/LogOutput.log`, overwritten at every launch. Read it before the next one.
- Config: `<game>/BepInEx/config/<guid>.cfg`, written on first run. **Saved values override
  new defaults**, so a changed default needs the file edited or the key removed. The file
  uses CRLF: match with `sed -E 's/^Key = old(\r?)$/Key = new\1/'`.

A new plugin: copy the shape of `mods/BigScary.Probe` (csproj with `AssemblyName` and
`Version`; a `BasePlugin` with `Load()`; per-frame code as a `MonoBehaviour` registered with
`ClassInjector.RegisterTypeInIl2Cpp<T>()`, given an `IntPtr` constructor, and added to a
`DontDestroyOnLoad` object). For Harmony patches (`PatchAll(typeof(X))`, prefix, postfix,
finalizer) see `mods/BigScary.Hunter/Plugin.cs`. Wrap patch and `Update`
bodies in try/catch so a mistake cannot break the game's own frame. To use another game
assembly, add its `<Reference>` to `mods/Directory.Build.props`.

## Finding out how the game works

Work offline first; a launch costs the user minutes.

| Question | Where |
|---|---|
| Does this type, field or method exist; what is its signature | `grep` in `out/Assembly-CSharp.txt` (also `Mirror`, `Rewired_Core`, `AudioSystem`, `DissonanceVoip`) |
| What does a method do; who calls X; what gates Y | `python3 tools/isil-summary.py <Type> <Method> [assembly] [--raw]`: named calls in order, strings, fields. `grep -l` across `out/isil/IsilDump/Assembly-CSharp/` finds callers. |
| What exists in a loaded world (objects, sounds, values) | A read-only plugin that logs or writes a file; see `BigScary.Probe` and the audio dump in `BigScary.DevTools` |
| Does it work, does it look right | Only the user playing. Ask for one specific thing to try, then read the log. |

What has been learned about the game is in `references/game-internals.md`. Read it before
designing anything that touches players, input, networking, sound or voice, and add to it,
with how you know, whenever something new is confirmed or disproved.

## IL2CPP interop gotchas

| Symptom or temptation | What is true |
|---|---|
| `using Il2Cpp;` or `Il2CppUnityEngine` | BepInEx does not prefix game or Unity namespaces. Only BCL types move, to `Il2CppSystem.*`. |
| `a == b` on two game objects is false | Proxies differ per wrap. Compare `a.Pointer == b.Pointer`; key dictionaries by `Pointer`. |
| `AddComponent<T>` throws for your type | `ClassInjector.RegisterTypeInIl2Cpp<T>()` first, and give `T` an `IntPtr` constructor. |
| Passing a C# lambda to a game method | `DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(...)`. |
| A method is in the dump but missing at build | Stripped or inlined in this build. Find another hook. |
| A class in the dump derives `Il2CppSystem.Object`, not `MonoBehaviour` | It has no Unity `Update`. The game calls it by hand, for players from `PlayerCharacter.Update/FixedUpdate/LateUpdate`. Patch it directly or patch the caller. |
| A game list or array | `Il2CppSystem.Collections.Generic.List<T>` and `Il2CppStructArray<T>` / `Il2CppReferenceArray<T>`, not the .NET ones. Index them; LINQ does not apply. |
| `name.StartsWith("\u200B")` is always true | Culture-sensitive comparison ignores invisible characters. Pass `StringComparison.Ordinal`. |
| Reaching for Il2CppDumper | It cannot read metadata v39. The Cpp2IL inside `BepInEx/core` can; `tools/IsilDump` uses it. |
| Decompiled bodies are all `throw null` | Expected from dummy DLLs. Real logic needs the ISIL dump. |
| Hotkeys | Legacy `UnityEngine.Input.GetKeyDown` works. F1 is taken by the common BepInExConfigManager mod. |

## Packaging for players

`release/<Mod>-<version>/` holds `README.md` and `BepInEx/plugins/<dll>`, zipped so it
unpacks straight into the game folder. The README says who needs the mod, the install
steps (loader build 794, the Linux launch option), keys, settings and known limits.
Thunderstore's package format is in `references/game-internals.md`.

## Sources

Started from `dougwithseismic/bigwalk-mods` and `iameli/big-walk-practice` (both MIT), then
this repo's own work on game 1.6.0. Big Walk belongs to House House; mods are unofficial.
Real mods live on <https://thunderstore.io/c/big-walk/>; GitHub repos named
"Big Walk Trainer Mod 2026" are bait.
