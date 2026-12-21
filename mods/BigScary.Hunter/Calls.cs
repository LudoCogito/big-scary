using System;
using UnityEngine;

namespace BigScary.Hunter;

/// <summary>
/// Gives a hunter a voice from the game's own animal calls: every so often one clip from the
/// chosen set plays from the hunter's position. When and which clip is worked out from the
/// session's shared clock, so every machine hears the same call at the same moment.
/// </summary>
internal static class Calls
{
    private static GameObject go;
    private static AudioSource source;
    private static string loadedSet = "";
    private static AudioScatterContainer set;
    private static float nextLookup;
    private static long lastSlot = long.MinValue;

    internal static void Tick()
    {
        var h = ClientSide.ActiveHunter;
        if (h == null) { if (source != null && source.isPlaying) source.Stop(); lastSlot = long.MinValue; return; }
        if (go != null) go.transform.position = h.transform.position + Vector3.up * 1.5f;

        string want; float pitch;
        switch (Util.KindOf(h))
        {
            case 'H': want = Plugin.HunterCall.Value; pitch = Plugin.HunterCallPitch.Value; break;
            case 'G': case 'g': want = Plugin.GiantCall.Value; pitch = Plugin.GiantCallPitch.Value; break;
            case 'B': want = Plugin.FlailerCall.Value; pitch = Plugin.FlailerCallPitch.Value; break;
            case 'W': case 'w': want = Plugin.WatcherCall.Value; pitch = Plugin.WatcherCallPitch.Value; break;
            case 'Y': want = Plugin.EchoCall.Value; pitch = Plugin.EchoCallPitch.Value; break;
            default: return;
        }
        want = (want ?? "").Trim();
        if (want.Length == 0) return;

        if (want != loadedSet || set == null)
        {
            if (Time.time < nextLookup) return;
            nextLookup = Time.time + 10f;
            set = null; loadedSet = want;
            foreach (var s in Resources.FindObjectsOfTypeAll<AudioScatterContainer>())
                if (s != null && s.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 && s.Cues != null && s.Cues.Length > 0)
                    if (set == null || s.name.Length < set.name.Length) set = s;   // shortest match: "magpie" is not "magpie_quiet"
            Plugin.Info(set == null ? $"Calls: no sound set matching '{want}' is loaded." : $"Calls: using '{set.name}' ({set.Cues.Length} clips) for '{want}'.");
            if (set == null) return;
        }

        // One call per time slot; a slot's number seeds both the moment inside it and the clip.
        var period = Math.Max(2.0, (Plugin.CallMin.Value + Plugin.CallMax.Value) * 0.5);
        var now = Mirror.NetworkTime.time;
        var slot = (long)Math.Floor(now / period);
        if (lastSlot == long.MinValue) { lastSlot = slot; return; }   // just appeared: wait for the next slot
        if (slot == lastSlot) return;
        var rng = new System.Random(unchecked((int)(slot * 7919)));
        var offset = rng.NextDouble() * period * 0.6;
        var pick = rng.Next(set.Cues.Length);
        if (now < slot * period + offset) return;
        lastSlot = slot;
        if (source != null && source.isPlaying) return;

        // Skip very long clips: take the next one in the set that is short enough.
        AudioClip clip = null;
        for (var i = 0; i < set.Cues.Length; i++)
        {
            var cue = set.Cues[(pick + i) % set.Cues.Length];
            var c = cue == null ? null : cue.Clip;
            if (c != null && c.length <= Plugin.CallMaxSeconds.Value) { clip = c; break; }
        }
        if (clip == null) return;

        if (go == null)
        {
            go = new GameObject("BigScaryCall");
            UnityEngine.Object.DontDestroyOnLoad(go);
            source = go.AddComponent<AudioSource>();
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 3f;
            source.dopplerLevel = 0f;
            source.playOnAwake = false;
            go.transform.position = h.transform.position + Vector3.up * 1.5f;
        }
        source.maxDistance = Plugin.CallRange.Value;
        source.volume = Mathf.Clamp01(Plugin.CallVolume.Value);
        source.pitch = Mathf.Clamp(pitch, 0.1f, 3f);
        source.clip = clip;
        source.Play();
        if (Plugin.CallLog.Value) Plugin.Trace.LogInfo($"Calls: '{clip.name}' at pitch {source.pitch:F2}, playing={source.isPlaying}, load state {clip.loadState}.");
    }
}
