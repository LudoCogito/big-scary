using System;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using Mirror;
using UnityEngine;

namespace BigScary.Probe;

/// <summary>
/// Read-only diagnostics for the hunter mod. Logs where the bell's SpeechlessZone lives,
/// whether it is a networked object, and basic player state. Changes nothing in the game.
/// Runs once about 15 seconds after a player body exists, and again on F8.
/// </summary>
[BepInPlugin(Guid, "Big Scary — Probe", "0.1.0")]
public class Plugin : BasePlugin
{
    public const string Guid = "com.bigscary.probe";
    internal static BepInEx.Logging.ManualLogSource Trace;

    public override void Load()
    {
        Trace = Log;
        ClassInjector.RegisterTypeInIl2Cpp<ProbeBehaviour>();
        var host = new GameObject("BigScary.Probe") { hideFlags = HideFlags.HideAndDontSave };
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<ProbeBehaviour>();
        Log.LogInfo("Probe loaded.");
    }
}

public class ProbeBehaviour : MonoBehaviour
{
    public ProbeBehaviour(IntPtr ptr) : base(ptr) { }

    private float firstPlayerSeenAt = -1f;
    private bool autoRan;
    private bool inputBroken;

    private void Update()
    {
        try
        {
            var players = PlayerCharacter.allPlayerCharacters;
            if (!autoRan && players != null && players.Count > 0)
            {
                if (firstPlayerSeenAt < 0f) firstPlayerSeenAt = Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup - firstPlayerSeenAt > 15f)
                {
                    autoRan = true;
                    Report("auto");
                }
            }
        }
        catch (Exception e) { Plugin.Trace.LogError($"auto probe failed: {e}"); autoRan = true; }

        if (inputBroken) return;
        try { if (Input.GetKeyDown(KeyCode.F8)) Report("F8"); }
        catch (Exception e) { inputBroken = true; Plugin.Trace.LogWarning($"Legacy Input unavailable: {e.Message}"); }
    }

    private static string PathOf(Transform t)
    {
        var s = t.name;
        for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
        return s;
    }

    private static void Report(string why)
    {
        var log = Plugin.Trace;
        try
        {
            log.LogInfo($"==== probe ({why}) ====");
            log.LogInfo($"NetworkServer.active={NetworkServer.active} NetworkClient.active={NetworkClient.active}");

            var players = PlayerCharacter.allPlayerCharacters;
            log.LogInfo($"players: {(players == null ? -1 : players.Count)}");
            if (players != null)
                foreach (var pc in players)
                {
                    if (pc == null) continue;
                    var sp = pc.speechless;
                    log.LogInfo($"  player '{pc.name}' netId={pc.netId} local={pc.isLocalPlayer} pos={pc.transform.position} " +
                                $"speechlessness={(sp == null ? -1f : sp.speechlessness)} inNoVisual={(sp != null && sp._isInNoVisualZone)}");
                }

            var zones = UnityEngine.Object.FindObjectsOfType<SpeechlessZone>(true);
            log.LogInfo($"SpeechlessZone objects: {zones.Length}");
            foreach (var z in zones)
            {
                var t = z.transform;
                var ni = z.GetComponentInParent<NetworkIdentity>(true);
                var prop = z.GetComponentInParent<Prop>(true);
                var rb = z.GetComponentInParent<Rigidbody>(true);
                log.LogInfo($"  zone path='{PathOf(t)}' active={z.gameObject.activeInHierarchy} pos={t.position} inner={z.innerRadius} outer={z.outerRadius}");
                log.LogInfo($"    scene='{z.gameObject.scene.name}' networkIdentity={(ni == null ? "none" : $"{ni.name} netId={ni.netId}")} " +
                            $"prop={(prop == null ? "none" : prop.name)} rigidbody={(rb == null ? "none" : rb.name)}");
                var pz = z.playerZone;
                if (pz != null) log.LogInfo($"    playerZone path='{PathOf(pz.transform)}' playersInZone={(pz.playersInZone == null ? -1 : pz.playersInZone.Count)}");
                var nv = z.noVisualZone;
                if (nv != null) log.LogInfo($"    noVisualZone path='{PathOf(nv.transform)}'");
                foreach (var c in z.gameObject.GetComponents<Component>())
                    if (c != null) log.LogInfo($"    component {c.GetIl2CppType().Name}");
            }

            var sounds = UnityEngine.Object.FindObjectsOfType<SpeechlessSound>(true);
            foreach (var s in sounds) log.LogInfo($"  SpeechlessSound path='{PathOf(s.transform)}'");
            log.LogInfo("==== probe end ====");
        }
        catch (Exception e) { log.LogError($"probe failed: {e}"); }
    }
}
