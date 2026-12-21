using System;
using Mirror;
using UnityEngine;

namespace BigScary.Hunter;

/// <summary>
/// Runs on every machine with the plugin: finds the hunter body, hides it while it is
/// parked, makes the bell effect follow it, and respawns the local player when caught.
/// </summary>
internal static class ClientSide
{
    private static PlayerCharacter hunter;
    internal static IntPtr HunterPtr = IntPtr.Zero;
    private static float nextScan, immuneUntil;
    private static GameObject zoneGo;
    private static SpeechlessZone zone;
    private static IntPtr hiddenBody = IntPtr.Zero;
    private static bool hidden;
    internal static bool haveHome;
    internal static Vector3 home;
    private static Quaternion homeRot;
    private static int emitterId;

    /// <summary>The hunter body, when one is out and visible on this machine.</summary>
    internal static PlayerCharacter ActiveHunter => hunter != null && !Parked(hunter) ? hunter : null;

    internal static bool Parked(PlayerCharacter h) => h.playerNetworking != null && h.playerNetworking.isGhost;

    internal static void Tick()
    {
        var me = WorldManager.localPlayerCharacter;
        if (me == null) { hunter = null; HunterPtr = IntPtr.Zero; haveHome = false; held = false; BlockExit = false; return; }
        if (!haveHome) { haveHome = true; home = me.transform.position; homeRot = me.transform.rotation; }

        if (Time.time >= nextScan || hunter == null)
        {
            nextScan = Time.time + 0.5f;
            hunter = null;
            var all = PlayerCharacter.allPlayerCharacters;
            for (var i = 0; all != null && i < all.Count; i++)
                if (all[i] != null && (all[i].Pointer == HunterState.BodyPtr || Util.HasHunterName(all[i]))) { hunter = all[i]; break; }
            HunterPtr = hunter == null ? IntPtr.Zero : hunter.Pointer;
            if (hunter != null) CheckVersion(hunter);
        }

        var active = hunter != null && !Parked(hunter);
        var kind = hunter == null ? 'H' : Util.KindOf(hunter);
        var watcher = kind is 'W' or 'w';
        var giant = kind is 'G' or 'g';
        if (hunter != null)
        {
            SetHidden(hunter, !active);
            Paint(hunter, watcher ? Plugin.WatcherColor.Value : giant ? Plugin.GiantColor.Value : kind == 'B' ? Plugin.FlailerColor.Value : kind == 'Y' ? Plugin.EchoColor.Value : Plugin.BodyColor.Value);
            try { ApplyScale(hunter, giant ? Plugin.GiantScale.Value : 1f); } catch (Exception e) { Plugin.Trace.LogWarning($"scale failed: {e.Message}"); }
        }
        UpdateBell(active && kind == 'H' && Plugin.Bell.Value);
        try { UpdateSound(active && kind == 'H'); } catch (Exception e) { Plugin.Trace.LogWarning($"bell sound failed: {e.Message}"); nextSoundTry = Time.time + 30f; }

        if (held)
        {
            // Picked up by the giant: stay in its grip until the time is up or it is gone.
            if (!active || !giant || Time.time >= heldUntil) { held = false; BlockExit = false; Caught(me); return; }
            // Normally the host has the giant pick this player up the game's own way, and the game carries them.
            // If that has not happened shortly after the grab, they are held in place here instead.
            var inGrip = InGrip(me, hunter);
            BlockExit = inGrip;
            if (inGrip != gripLogged) { gripLogged = inGrip; Plugin.Info(inGrip ? "Carried by the giant (game pickup)." : "Not in the giant's hands; held in place instead."); }
            var rb = me.rb;
            if (!inGrip && Time.time > heldSince + 1f && rb != null) { rb.position = Util.HoldPoint(hunter); rb.velocity = Vector3.zero; }
            return;
        }
        if (!active || Time.time < immuneUntil) return;
        var hp = hunter.transform.position;
        var mp = me.transform.position;
        if (kind == 'Y') return;   // the echo hunter only follows; it never catches
        if (giant)
        {
            if (kind == 'G' && Util.Flat(hp, mp) < Plugin.GiantGrabDistance.Value && mp.y - hp.y > -2.5f && mp.y - hp.y < Plugin.GiantHoldHeight.Value + 2f)
            {
                held = true; heldSince = Time.time; heldUntil = Time.time + Plugin.GiantHoldSeconds.Value; gripLogged = false;
                Plugin.Info($"Picked up by the giant at {mp}.");
            }
            return;
        }
        if (Util.Flat(hp, mp) >= Plugin.CatchDistance.Value || Mathf.Abs(hp.y - mp.y) >= 2.5f) return;
        // The hunter only takes players who are alone. The watcher takes anyone, but only while it is moving.
        if (watcher ? kind == 'W' && Plugin.WatcherCatches.Value : !Util.HasCompany(me, Util.RealPlayers(), Plugin.GroupRadius.Value))
            Caught(me);
    }

    private static string warnedVersion;

    // The host writes its version after the kind letter in the hunter's synced name.
    private static void CheckVersion(PlayerCharacter h)
    {
        var pn = h.playerNetworking;
        var name = pn == null ? null : pn.username;
        if (name == null || !name.StartsWith(Util.Marker, StringComparison.Ordinal) || name.Length <= Util.Marker.Length) return;
        var theirs = name.Substring(Util.Marker.Length + 1);
        if (theirs == Plugin.Version || theirs == warnedVersion) return;
        warnedVersion = theirs;
        Plugin.Trace.LogWarning($"Version mismatch: the host runs Big Scary Hunter {(theirs.Length == 0 ? "older than 0.14.0" : theirs)}, this machine runs {Plugin.Version}. Everyone should use the same version.");
    }

    private static void SetHidden(PlayerCharacter h, bool hide)
    {
        if (hiddenBody == h.Pointer && hidden == hide) return;
        hiddenBody = h.Pointer; hidden = hide;
        foreach (var r in h.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = hide;
        var k = h.kernal;
        if (k != null && !k.IsChildOf(h.transform))
            foreach (var r in k.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = hide;
    }

    private static bool held, gripLogged;
    private static float heldUntil, heldSince;
    internal static bool BlockExit;

    /// <summary>True when the player sits in the carry pose of that body, which is how the game carries players.</summary>
    internal static bool InGrip(PlayerCharacter p, PlayerCharacter carrier)
    {
        var poser = p.poser; var reg = carrier.registry;
        if (poser == null || reg == null) return false;
        var cur = poser.currentPose; var grab = reg.grabPose;
        return cur != null && grab != null && cur.Pointer == grab.Pointer;
    }
    private static readonly System.Collections.Generic.Dictionary<IntPtr, (Transform t, Vector3 orig)> scaled = new();
    private static string scaleLogged = "";

    // Every machine resizes its own copy of the body; nothing about size is synced by the game.
    private static void ApplyScale(PlayerCharacter h, float s)
    {
        var whole = Plugin.GiantScaleMode.Value.Trim().Equals("Body", StringComparison.OrdinalIgnoreCase);
        var reg = h.registry;
        var target = whole || reg == null || reg.root == null ? h.transform : reg.root;
        if (s != 1f && !scaled.ContainsKey(target.Pointer)) scaled[target.Pointer] = (target, target.localScale);
        foreach (var kv in scaled)
        {
            var t = kv.Value.t;
            if (t == null) continue;
            var want = kv.Key == target.Pointer ? kv.Value.orig * s : kv.Value.orig;
            if (t.localScale != want) t.localScale = want;
        }
        var tag = $"{h.Pointer}/{target.Pointer}/{s}";
        if (s == 1f || tag == scaleLogged) return;
        scaleLogged = tag;
        var k = h.kernal;
        Plugin.Info($"Scaled '{target.name}' x{s} (mode {(whole ? "Body" : "Visual")}); its pivot is {target.position - h.transform.position} from the body's; parent '{(target.parent == null ? "-" : target.parent.name)}'; " +
                             $"kernal '{(k == null ? "-" : k.name)}' child of body: {(k != null && k.IsChildOf(h.transform))}, child of scaled part: {(k != null && k.IsChildOf(target))}");
    }

    private static IntPtr paintedBody = IntPtr.Zero;
    private static float nextPaint;
    private static MaterialPropertyBlock block;

    // The game colours bodies through per-renderer property overrides and may reapply its
    // own at any time, so the hunter's colour is put back twice a second.
    private static string paintedHex = "";
    private static void Paint(PlayerCharacter h, string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return;
        if (hex != paintedHex) { paintedHex = hex; nextPaint = 0f; paintedBody = IntPtr.Zero; }
        if (Time.time < nextPaint) return;
        nextPaint = Time.time + 0.5f;
        if (!ColorUtility.TryParseHtmlString("#" + hex.Trim().TrimStart('#'), out var colour)) return;
        block ??= new MaterialPropertyBlock();
        var lookName = PlayerLooks.lookColorPropertyName;
        var first = paintedBody != h.Pointer;
        paintedBody = h.Pointer;
        var names = new System.Collections.Generic.HashSet<string>();
        void Do(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.GetIl2CppType().Name == "ParticleSystemRenderer") continue;
                r.GetPropertyBlock(block);
                if (!string.IsNullOrEmpty(lookName)) block.SetColor(lookName, colour);
                block.SetColor("_Color", colour);
                block.SetColor("_BaseColor", colour);
                r.SetPropertyBlock(block);
                if (first && r.sharedMaterial != null && r.sharedMaterial.shader != null) names.Add(r.sharedMaterial.shader.name);
            }
        }
        Do(h.transform);
        var k = h.kernal;
        if (k != null && !k.IsChildOf(h.transform)) Do(k);
        // On the machine that runs the body, its first-person arm meshes must never draw.
        if (h.Pointer == HunterState.BodyPtr && Plugin.RemoteArms.Value)
        {
            var arms = h.arms;
            if (arms != null)
            {
                foreach (var s in new[] { arms.localLeftArmSpline, arms.localRightArmSpline })
                    if (s != null && s.meshRenderer != null) s.meshRenderer.forceRenderingOff = true;
                foreach (var s in new[] { arms.leftArmLimbSpline, arms.rightArmLimbSpline })
                    if (s != null && s.meshRenderer != null && !s.meshRenderer.enabled) { s.meshRenderer.enabled = true; if (first) Plugin.Info("World arm mesh was off; turned on."); }
                if (first) Plugin.Info($"Arms: local splines {(arms.localLeftArmSpline != null)}/{(arms.localRightArmSpline != null)}, world splines {(arms.leftArmLimbSpline != null)}/{(arms.rightArmLimbSpline != null)}, " +
                                                $"world active {(arms.leftArmLimbSpline != null && arms.leftArmLimbSpline.gameObject.activeInHierarchy)}, local active {(arms.localLeftArmSpline != null && arms.localLeftArmSpline.gameObject.activeInHierarchy)}");
            }
        }
        if (first) Plugin.Info($"Painted hunter {hex}; look colour property '{lookName}'; shaders: {string.Join(", ", names)}");
    }

    private static AudioSourceController drone;
    private static GameObject soundGo;
    private static float nextSoundTry;

    // The bell's own sound object lends its audio assets; the loop is played through the
    // game's audio system on a point that follows the hunter.
    private static void UpdateSound(bool on)
    {
        if (!on)
        {
            if (drone != null) { drone.FadeOut(-1f); drone = null; Plugin.Info("Bell sound stopped."); }
            return;
        }
        if (soundGo == null) { soundGo = new GameObject("BigScaryBellSound"); UnityEngine.Object.DontDestroyOnLoad(soundGo); }
        soundGo.transform.position = hunter.transform.position + Vector3.up;
        var which = Plugin.BellSound.Value;
        if (drone != null || string.IsNullOrWhiteSpace(which) || Time.time < nextSoundTry) return;
        nextSoundTry = Time.time + 10f;

        AudioAsset asset = null; var seen = 0;
        foreach (var s in Resources.FindObjectsOfTypeAll<SpeechlessSound>())
        {
            seen++;
            var a = which.Trim() switch { "BaseLoop" => s.BaseLoop, "OnLoop" => s.OnLoop, "BellRoomLoop" => s.BellRoomLoop, "OrbSpotLoop" => s.OrbSpotLoop, _ => s.EmitterLoop };
            if (seen == 1) Plugin.Info($"Bell sounds: Base='{N(s.BaseLoop)}' On='{N(s.OnLoop)}' Emitter='{N(s.EmitterLoop)}' BellRoom='{N(s.BellRoomLoop)}' OrbSpot='{N(s.OrbSpotLoop)}'");
            if (a != null) { asset = a; break; }
        }
        if (asset == null) { Plugin.Info($"No bell sound '{which}' found in this world ({seen} bell sound objects)."); return; }
        drone = AudioPlayHelper.Play(asset, soundGo.transform.position, soundGo, null, soundGo.transform, false, 0.0, -1f, null, null, false, null);
        Plugin.Info($"Bell sound '{asset.name}' started: {(drone != null)}");
    }

    private static string N(AudioAsset a) => a == null ? "-" : a.name;

    private static void EnsureZone()
    {
        if (zoneGo != null) return;
        // Left inactive on purpose: the zone's own trigger and enable logic never runs. The
        // game only reads its position and radii once a player has been handed the zone.
        zoneGo = new GameObject("BigScaryBellZone");
        zoneGo.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(zoneGo);
        var pz = zoneGo.AddComponent<PlayerZone>();
        if (pz._playersInZone_k__BackingField == null)
            pz._playersInZone_k__BackingField = new Il2CppSystem.Collections.Generic.List<PlayerCharacter>();
        zone = zoneGo.AddComponent<SpeechlessZone>();
        zone.playerZone = pz;
        emitterId = Shader.PropertyToID("EmitterPosition");
    }

    private static void UpdateBell(bool on)
    {
        if (!on && zoneGo == null) return;
        EnsureZone();
        zone.innerRadius = Plugin.BellInner.Value;
        zone.outerRadius = Mathf.Max(Plugin.BellOuter.Value, Plugin.BellInner.Value + 1f);
        var hp = on ? hunter.transform.position : Vector3.zero;
        if (on) zoneGo.transform.position = hp;

        var me = WorldManager.localPlayerCharacter;
        var all = PlayerCharacter.allPlayerCharacters;
        for (var i = 0; all != null && i < all.Count; i++)
        {
            var p = all[i];
            if (p == null) continue;
            var ps = p.speechless;
            if (ps == null) continue;
            var cur = ps.speechlessZone;
            var ours = cur != null && cur.Pointer == zone.Pointer;
            var inside = on && !Util.IsHunter(p) && Vector3.Distance(p.transform.position, hp) < zone.outerRadius;
            if (inside && cur == null) { ps.speechlessZone = zone; ours = true; }
            else if (ours && !inside) { ps.speechlessZone = null; ours = false; }
            if (ours && me != null && p.Pointer == me.Pointer) Shader.SetGlobalVector(emitterId, new Vector4(hp.x, hp.y, hp.z, 1f));
        }
    }

    /// <summary>What the game's own teleporter switch does: drop everything, then teleport.</summary>
    private static void Caught(PlayerCharacter me)
    {
        immuneUntil = Time.time + 15f;
        Plugin.Info($"Caught at {me.transform.position}.");
        try { me.actions.ActionDropPropOrPlayer(); } catch (Exception e) { Plugin.Trace.LogWarning($"drop held failed: {e.Message}"); }
        try { me.misc.EmptyAllPockets(); } catch (Exception e) { Plugin.Trace.LogWarning($"empty pockets failed: {e.Message}"); }

        var pos = home; var rot = homeRot;
        var starts = NetworkManager.startPositions;
        if (starts != null && starts.Count > 0 && starts[0] != null) { pos = starts[0].position; rot = starts[0].rotation; }
        me.grease.Teleport(pos, rot, false);
        Brain.LocalPlayerCaught();
        Plugin.Info($"Respawned at {pos} (start positions known: {(starts == null ? 0 : starts.Count)}).");
    }
}
