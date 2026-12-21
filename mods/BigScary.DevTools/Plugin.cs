using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace BigScary.DevTools;

/// <summary>
/// Testing aids, not part of the mod: jump between the world's landmarks, and list the
/// world's saved puzzle states (gates and the like) to the log.
/// </summary>
[BepInPlugin("com.bigscary.devtools", "Big Scary — Dev Tools", "0.2.0")]
public class Plugin : BasePlugin
{
    internal static BepInEx.Logging.ManualLogSource Trace;
    internal static ConfigEntry<KeyCode> PrevKey, NextKey, DumpKey;

    public override void Load()
    {
        Trace = Log;
        PrevKey = Config.Bind("Keys", "PrevLandmark", KeyCode.F5, "Teleport to the previous landmark.");
        NextKey = Config.Bind("Keys", "NextLandmark", KeyCode.F7, "Teleport to the next landmark.");
        DumpKey = Config.Bind("Keys", "DumpStates", KeyCode.F6, "Write every saved puzzle state in the world to the log.");
        ClassInjector.RegisterTypeInIl2Cpp<DevBehaviour>();
        var go = new GameObject("BigScary.DevTools") { hideFlags = HideFlags.HideAndDontSave };
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<DevBehaviour>();
        Log.LogInfo("Loaded.");
    }
}

public class DevBehaviour : MonoBehaviour
{
    public DevBehaviour(IntPtr ptr) : base(ptr) { }

    private static int index = -1;

    private void Update()
    {
        try
        {
            if (Input.GetKeyDown(Plugin.NextKey.Value)) Go(+1);
            if (Input.GetKeyDown(Plugin.PrevKey.Value)) Go(-1);
            if (Input.GetKeyDown(Plugin.DumpKey.Value)) Dump();
            // Once per world, a little after it has loaded: list the game's sounds to a file.
            if (WorldManager.localPlayerCharacter == null) { audioAt = -1f; }
            else if (audioAt < 0f) audioAt = Time.time + 20f;
            else if (audioAt > 0f && Time.time > audioAt) { audioAt = 0f; AudioDump(); }
        }
        catch (Exception e) { Plugin.Trace.LogError(e.ToString()); }
    }

    private static float audioAt = -1f;

    private static string Cue(SoundCue c)
    {
        if (c == null) return "-";
        var clip = c.Clip;
        return clip == null ? $"{c.name} (no clip)" : $"{c.name} [clip {clip.name}, {clip.length:F1} s{(c._loop ? ", loop" : "")}]";
    }

    private static void AudioDump()
    {
        var sb = new System.Text.StringBuilder();
        var amb = AmbiencePlayer.Instance;
        var data = amb == null ? null : amb.SoundData;
        sb.AppendLine($"# Ambience (ambience player present: {amb != null}, data: {(data == null ? "-" : data.name)})");
        if (data != null)
        {
            var sounds = data.Sounds;
            for (var i = 0; sounds != null && i < sounds.Length; i++)
            {
                var s = sounds[i];
                if (s == null) continue;
                sb.AppendLine($"BIOME '{s.BiomeName}': bed centre={(s.Center == null ? "-" : s.Center.name)} side1={(s.Side1 == null ? "-" : s.Side1.name)} side2={(s.Side2 == null ? "-" : s.Side2.name)}");
                var sc = s.ScatterSounds;
                for (var j = 0; sc != null && j < sc.Length; j++)
                {
                    var k = sc[j];
                    if (k == null) continue;
                    sb.AppendLine($"  SCATTER {k.name}: every {k.MinInterval:F0}-{k.MaxInterval:F0} s, {k.MinDistance:F0}-{k.MaxDistance:F0} m away");
                    var cues = k.Cues;
                    for (var c = 0; cues != null && c < cues.Length; c++) sb.AppendLine("    " + Cue(cues[c]));
                }
            }
            void List(string title, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<SoundCue> arr)
            {
                for (var i = 0; arr != null && i < arr.Length; i++) sb.AppendLine($"{title}: {Cue(arr[i])}");
            }
            List("BEACH close", data.BeachCloseSounds); List("BEACH surrounded", data.BeachSurroundedSounds); List("BEACH far", data.BeachFarSounds);
            List("WIND high", data.WindElevationSoundsHigh); List("WIND low", data.WindElevationSoundsLow);
            sb.AppendLine($"INTERIOR bed: {Cue(data.InteriorBedSound)}"); sb.AppendLine($"INTERIOR wind: {Cue(data.InteriorWindSound)}");
            sb.AppendLine($"OCEAN reflection: {Cue(data.OceanReflection)}");
        }
        sb.AppendLine("# Every scatter container loaded");
        foreach (var k in Resources.FindObjectsOfTypeAll<AudioScatterContainer>())
        {
            sb.AppendLine($"SCATTERALL {k.name}: every {k.MinInterval:F0}-{k.MaxInterval:F0} s");
            var cues = k.Cues;
            for (var c = 0; cues != null && c < cues.Length; c++) sb.AppendLine("    " + Cue(cues[c]));
        }
        sb.AppendLine("# Every random container loaded");
        foreach (var k in Resources.FindObjectsOfTypeAll<AudioRandomContainer>())
        {
            var cues = k.Cues;
            sb.AppendLine($"RANDOM {k.name}: {(cues == null ? 0 : cues.Length)} cues");
        }
        sb.AppendLine("# Every sound cue loaded");
        foreach (var c in Resources.FindObjectsOfTypeAll<SoundCue>()) sb.AppendLine("CUE " + Cue(c));
        sb.AppendLine("# Every audio clip loaded");
        foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>()) sb.AppendLine($"CLIP {c.name}, {c.length:F1} s");
        var path = System.IO.Path.Combine(Paths.BepInExRootPath, "audio-dump.txt");
        System.IO.File.WriteAllText(path, sb.ToString());
        Plugin.Trace.LogInfo($"Sound list written to {path} ({sb.Length} characters).");
    }

    private static string Path(Transform t)
    {
        var s = t.name;
        for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
        return s;
    }

    // Landmarks sit under "Landmarks.../Contents" in the world's hierarchy.
    private static List<Transform> Landmarks()
    {
        var list = new List<Transform>();
        foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
        {
            var p = t.parent;
            if (p == null || p.name != "Contents" || p.parent == null || !p.parent.name.StartsWith("Landmarks", StringComparison.Ordinal)) continue;
            if (!t.gameObject.activeInHierarchy || !t.gameObject.scene.IsValid()) continue;
            list.Add(t);
        }
        list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return list;
    }

    private static void Go(int step)
    {
        var me = WorldManager.localPlayerCharacter;
        if (me == null) return;
        var marks = Landmarks();
        if (marks.Count == 0) { Plugin.Trace.LogInfo("No landmarks found."); return; }
        if (index < 0)
        {
            Plugin.Trace.LogInfo($"{marks.Count} landmarks:");
            for (var i = 0; i < marks.Count; i++) Plugin.Trace.LogInfo($"  {i}: {Path(marks[i])} at {marks[i].position}");
        }
        index = ((index < 0 && step < 0 ? 0 : index) + step + marks.Count) % marks.Count;
        var at = marks[index].position;
        // Land on top of whatever is there rather than inside it.
        var pos = Physics.Raycast(at + Vector3.up * 80f, Vector3.down, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point + Vector3.up * 1.5f : at + Vector3.up * 3f;
        me.grease.Teleport(pos, me.transform.rotation, false);
        Plugin.Trace.LogInfo($"Teleported to landmark {index}: {marks[index].name} at {pos}");
    }

    private static void Dump()
    {
        var all = Resources.FindObjectsOfTypeAll<TrackedPeckState>();
        Plugin.Trace.LogInfo($"{all.Length} tracked states:");
        foreach (var s in all)
        {
            if (!s.gameObject.scene.IsValid()) continue;
            var id = s.saveIdentity;
            Plugin.Trace.LogInfo($"  STATE guid={(id == null ? "-" : id.saveGuid)} label='{s.label}' state={s.currentPeckContext.state} initial={(s.hasInitialState ? s.initialState.ToString() : "-")} " +
                                 $"init={s.isInitialized} active={s.gameObject.activeInHierarchy} effects={(s.systemRefences == null ? 0 : s.systemRefences.Count)} path={Path(s.transform)}");
        }
    }
}
