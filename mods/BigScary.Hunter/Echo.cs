using System;
using Dissonance.Audio.Capture;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BigScary.Hunter;

/// <summary>
/// While the yellow hunter is out and near this machine's player: waits for the player to speak,
/// records a few seconds of it, waits, and plays the recording back from the hunter.
/// The samples come from the looping clip the voice system already records the microphone into
/// (or from a microphone opened here, when the voice system is not recording).
/// For now each machine echoes only its own player, to itself.
/// </summary>
internal static class Echo
{
    private enum Step { Idle, Recording, Waiting, Playing, Resting }
    private static Step step;
    private static float stepUntil, nextMicTry, nextListen;
    private static AudioClip micClip, echoClip;
    private static string device;
    private static int startPos;
    private static bool ownMic, listeningLogged;
    private static GameObject go;
    private static AudioSource source;
    private static Il2CppStructArray<float> window;

    private static BepInEx.Logging.ManualLogSource Log => Plugin.Trace;

    internal static void Tick()
    {
        var me = WorldManager.localPlayerCharacter;
        var h = ClientSide.ActiveHunter;
        var on = me != null && h != null && Util.KindOf(h) == 'Y' && Vector3.Distance(h.transform.position, me.transform.position) < Plugin.EchoHearRange.Value;
        if (go != null && h != null) go.transform.position = h.transform.position + Vector3.up * 1.5f;
        if (!on)
        {
            if (step is Step.Recording or Step.Waiting) step = Step.Idle;
            if (step == Step.Playing && h == null && source != null) { source.Stop(); step = Step.Idle; }
            if (step != Step.Playing) CloseMic();
            if (step == Step.Playing && Time.time >= stepUntil) step = Step.Idle;
            return;
        }
        if (!EnsureMic()) return;

        if (step == Step.Idle)
        {
            if (Time.time < nextListen) return;
            nextListen = Time.time + 0.05f;
            var pos = Microphone.GetPosition(device);
            var level = Level(pos);
            if (level < Plugin.EchoThreshold.Value) return;
            // Start a little before the sound that tripped it, so the first syllable is kept.
            var total = micClip.samples;
            startPos = ((pos - (int)(0.3f * micClip.frequency)) % total + total) % total;
            step = Step.Recording; stepUntil = Time.time + Mathf.Clamp(Plugin.EchoSeconds.Value, 0.5f, micClip.length - 1.5f);
            Plugin.Info($"Echo: heard you (level {level:F3}); recording.");
            return;
        }
        if (Time.time < stepUntil) return;
        switch (step)
        {
            case Step.Recording: Capture(); break;
            case Step.Waiting: Play(h, me); break;
            case Step.Playing: step = Step.Resting; stepUntil = Time.time + Mathf.Max(0.2f, Plugin.EchoGap.Value); break;
            case Step.Resting: step = Step.Idle; break;
        }
    }

    private static bool EnsureMic()
    {
        if (micClip != null && device != null) return true;
        if (Time.time < nextMicTry) return false;
        nextMicTry = Time.time + 5f;
        ownMic = false; micClip = null; device = null;
        var caps = Resources.FindObjectsOfTypeAll<BasicMicrophoneCapture>();
        foreach (var c in caps)
        {
            Plugin.Info($"Echo: voice capture '{c.name}' recording={c.IsRecording} device='{c.Device}' clip={(c.Clip == null ? "none" : $"{c.Clip.samples} samples, {c.Clip.frequency} Hz, {c.Clip.channels} ch")}");
            if (micClip == null && c.IsRecording && c.Clip != null) { micClip = c.Clip; device = c.Device; }
        }
        if (micClip == null)
        {
            // The voice system is not recording (it may only run with other players present): open the default microphone here.
            var devs = Microphone.devices;
            Plugin.Info($"Echo: voice system is not recording ({caps.Length} capture objects); microphones seen: {(devs == null ? 0 : devs.Length)}");
            if (devs == null || devs.Length == 0) { Log.LogWarning("Echo: no microphone found."); return false; }
            device = devs[0];
            micClip = Microphone.Start(device, true, 10, 48000);
            ownMic = true;
            if (micClip == null) { Log.LogWarning($"Echo: could not open microphone '{device}'."); device = null; return false; }
        }
        listeningLogged = false;
        Plugin.Info($"Echo: listening on '{device}' (opened here: {ownMic}), threshold {Plugin.EchoThreshold.Value:F3}.");
        return true;
    }

    private static void CloseMic()
    {
        if (micClip == null) return;
        if (ownMic && device != null) { try { Microphone.End(device); } catch { } }
        micClip = null; device = null; ownMic = false;
    }

    /// <summary>Loudest sample in the last few hundredths of a second before the microphone's write position.</summary>
    private static float Level(int pos)
    {
        const int n = 2048;
        window ??= new Il2CppStructArray<float>(n * 2);
        var total = micClip.samples;
        if (total < n * 2) return 0f;
        micClip.GetData(window, ((pos - n) % total + total) % total);
        float peak = 0f;
        var count = Mathf.Min(window.Length, n * micClip.channels);
        for (var i = 0; i < count; i += 4) peak = Mathf.Max(peak, Mathf.Abs(window[i]));
        if (!listeningLogged) { listeningLogged = true; Plugin.Info($"Echo: first reading: position {pos} of {total}, level {peak:F4}."); }
        return peak;
    }

    private static void Capture()
    {
        var end = Microphone.GetPosition(device);
        var total = micClip.samples;
        var n = ((end - startPos) % total + total) % total;
        if (n <= 0) { Log.LogWarning($"Echo: microphone position did not move ({startPos} -> {end}); nothing recorded."); step = Step.Idle; return; }
        var data = new Il2CppStructArray<float>(n * micClip.channels);
        var ok = micClip.GetData(data, startPos);
        float peak = 0f;
        for (var i = 0; i < data.Length; i += 7) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        // Voice is quiet straight off the microphone; bring the loudest point up to a fixed level.
        var gain = peak > 0.0005f ? Mathf.Min(Plugin.EchoPeak.Value / peak, 40f) : 1f;
        // Distortion: push the level hard into a soft clipper, which squares the voice off into a growl,
        // and optionally hold each sample for several, which adds a gritty, low-fidelity edge.
        var drive = 1f + Mathf.Clamp01(Plugin.EchoDistortion.Value) * 24f;
        var hold = Mathf.Max(1, Plugin.EchoCrush.Value) * micClip.channels;
        var outLevel = Plugin.EchoPeak.Value;
        var norm = peak > 0.0005f ? gain / Mathf.Max(outLevel, 0.01f) : 1f;   // to full scale before shaping
        float held = 0f;
        for (var i = 0; i < data.Length; i++)
        {
            var x = (float)Math.Tanh(data[i] * norm * drive);
            if (hold > micClip.channels) { if (i % hold < micClip.channels) held = x; else x = held; }
            data[i] = x * outLevel;
        }

        if (echoClip != null) UnityEngine.Object.Destroy(echoClip);
        echoClip = AudioClip.Create("BigScaryEcho", n, micClip.channels, micClip.frequency, false);
        echoClip.SetData(data, 0);
        Plugin.Info($"Echo: captured {(float)n / micClip.frequency:F1} s, read ok={ok}, peak={peak:F3}, gain x{gain:F1}, distortion drive x{drive:F0}, crush {Plugin.EchoCrush.Value}, pitch {Plugin.EchoPitch.Value:F2}. Playing in {Plugin.EchoDelay.Value:F1} s.");
        step = Step.Waiting; stepUntil = Time.time + Mathf.Max(0f, Plugin.EchoDelay.Value);
    }

    private static void Play(PlayerCharacter h, PlayerCharacter me)
    {
        if (go == null)
        {
            go = new GameObject("BigScaryEcho");
            UnityEngine.Object.DontDestroyOnLoad(go);
            source = go.AddComponent<AudioSource>();
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.dopplerLevel = 0f;
            source.playOnAwake = false;
        }
        go.transform.position = h.transform.position + Vector3.up * 1.5f;
        source.maxDistance = Plugin.EchoRange.Value;
        source.pitch = Plugin.EchoPitch.Value;
        source.volume = 1f;
        source.clip = echoClip;
        source.Play();
        Plugin.Info($"Echo: playing from the hunter, {Vector3.Distance(go.transform.position, me.transform.position):F1} m away; isPlaying={source.isPlaying}; " +
                    $"audio listeners: {Resources.FindObjectsOfTypeAll<AudioListener>().Length}; listener volume {AudioListener.volume:F2}, paused {AudioListener.pause}");
        step = Step.Playing; stepUntil = Time.time + echoClip.length / Mathf.Max(0.1f, Mathf.Abs(source.pitch)) + 0.2f;
    }

    internal static void Abort() { step = Step.Idle; try { CloseMic(); } catch { micClip = null; device = null; } nextMicTry = Time.time + 10f; }
}
