# The macOS loader attempt (abandoned)

Kept so nobody repeats it blind. Result: BepInEx starts and plugins load on the macOS build
of the game, then the game crashes near the main menu. The project moved to the Windows
build (native or Proton) instead.

What was true on an Apple Silicon Mac, game 1.6.0:

- The game root holds only `Big Walk.app`. The binary is
  `Big Walk.app/Contents/Frameworks/GameAssembly.dylib` (universal x86_64 + arm64); metadata is at
  `Big Walk.app/Contents/Resources/Data/il2cpp_data/Metadata/global-metadata.dat`.
- The app is signed with hardened runtime but entitled with `allow-dyld-environment-variables`
  and `disable-library-validation`, so a loader beside the app can inject. **Never re-sign,
  strip or edit anything inside `Big Walk.app`.**
- Loader: `BepInEx-Unity.IL2CPP-macos-x64` be.794 unzipped beside the app; in
  `run_bepinex.sh` set `executable_name="Big Walk.app"` and `archpreference="x86_64"` (the
  bundled CoreCLR and hook library are x86_64, so the game runs under Rosetta).
- Two links in the game root: `ln -s "Big Walk.app/Contents/Resources/Data" Data` and
  `ln -s "Big Walk.app/Contents/Frameworks/GameAssembly.dylib" GameAssembly.dylib`.
- `BepInEx/config/BepInEx.cfg`: `[IL2CPP] ScanMethodRefs = false` (the scan crashes on the
  universal binary) and `[Detours] DetourProviderType = Funchook` (Dobby hooks never fire
  under Rosetta), with the library built from `tools/funchook-macos`.
- `mods/BigScary.MacFix`: a preloader patcher, needed because `Process.Modules` does not list
  `GameAssembly.dylib`.
- Steam launch option: `"<game root>/run_bepinex.sh" %command%`. Clearing it runs vanilla.

| Symptom | Cause |
| --- | --- |
| No `BepInEx/LogOutput.log`; a `preloader_*.log` inside `Big Walk.app/Contents/MacOS/` saying `gameDataPath` is null | `Data` link missing. Delete that log from the bundle. |
| `Failed to generate Il2Cpp interop assemblies ... XrefScannerLowLevel` | `ScanMethodRefs` still true |
| `Could not locate Il2Cpp game assembly` | `GameAssembly.dylib` link missing |

Uninstall: delete everything in the game root except `Big Walk.app`, and clear the launch option.
