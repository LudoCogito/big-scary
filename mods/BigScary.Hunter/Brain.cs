using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace BigScary.Hunter;

/// <summary>Host only: owns the hunter body and decides what it does.</summary>
internal static class Brain
{
    private enum Mode { None, Creating, Parked, Hunting, Fleeing, Watching, Roaming, Leaving }
    private enum Kind { Hunter, Watcher, Giant, Flailer, Echoer }

    private static bool reverse;            // true = travel backwards: face away from the goal and walk in reverse
    private static int armL, armR, sentL = -1, sentR = -1;
    private static float nextArmL, nextArmR;

    private static readonly Dictionary<IntPtr, float> openSince = new();
    private static Vector3 leaveDir;
    private static float nextGrab;
    private static float pace = 1f;
    private static bool Out => mode is Mode.Hunting or Mode.Fleeing or Mode.Watching or Mode.Roaming or Mode.Leaving;
    private static Mode ModeFor(Kind k) => k == Kind.Watcher ? Mode.Watching : k == Kind.Giant ? Mode.Roaming : Mode.Hunting;

    private static Kind kind, forcedKind;
    private static readonly Dictionary<IntPtr, (Vector3 at, float since)> gathered = new();
    private static bool frozen;
    private static float lastNoticed = -10f;
    private static string noticedBy = "-";

    private static Mode mode = Mode.None;
    private static PlayerCharacter body, target;
    private static float modeSince, nextHuntAt = -1f, lastLog, nextSense, nextStuckCheck, strafeUntil;
    private static readonly Dictionary<IntPtr, float> aloneSince = new();
    private static readonly List<Vector3> trail = new();
    private static int trailIndex = -1, stuck;
    private static Vector3 lastTargetPos, stuckPos, goal;
    private static float avoid, side = 1f, feet, yawErr, dist;
    private static bool sees, forced, forcedHunt, scared;
    private static string lastWhy = "";

    private static BepInEx.Logging.ManualLogSource Log => Plugin.Trace;

    internal static void Reset()
    {
        mode = Mode.None; body = null; target = null; nextHuntAt = -1f;
        HunterState.BodyPtr = IntPtr.Zero; HunterState.Clear();
        trail.Clear(); aloneSince.Clear(); gathered.Clear(); openSince.Clear(); pace = 1f; reverse = false; sentL = sentR = -1;
    }

    private static void Set(Mode m, string why)
    {
        Log.LogInfo($"{mode} -> {m}: {why}");
        mode = m; modeSince = Time.time; lastWhy = why;
    }

    internal static void Tick()
    {
        if (!NetworkServer.active) { if (mode != Mode.None || nextHuntAt >= 0f) Reset(); return; }
        var me = WorldManager.localPlayerCharacter;
        if (me == null) return;
        if (mode != Mode.None && body == null) { Plugin.Info("Hunter body is gone."); Reset(); }
        if (nextHuntAt < 0f) nextHuntAt = Time.time + Plugin.FirstDelay.Value;

        var real = Util.RealPlayers();
        var key = Input.GetKeyDown(Plugin.HuntKey.Value) ? 0 : Input.GetKeyDown(Plugin.WatchKey.Value) ? 1 : Input.GetKeyDown(Plugin.GiantKey.Value) ? 2 : Input.GetKeyDown(Plugin.FlailerKey.Value) ? 3 : Input.GetKeyDown(Plugin.EchoKey.Value) ? 4 : -1;
        if (key >= 0)
        {
            forced = true; forcedKind = (Kind)key; nextHuntAt = Time.time;
            if (Out) Park("key", 0f);
        }
        if (Input.GetKeyDown(Plugin.FleeKey.Value) && mode == Mode.Hunting) Set(Mode.Fleeing, "key");
        if (Input.GetKeyDown(Plugin.FleeKey.Value) && mode == Mode.Roaming) StartLeaving("key");
        if (Input.GetKeyDown(Plugin.ParkKey.Value) && Out) Park("key", Cooldown());

        switch (mode)
        {
            case Mode.None:
            case Mode.Parked:
                HunterState.Clear();
                // Both conditions are tracked all the time, so their timers keep running; one kind is out at a time.
                var lone = PickTarget(real);
                var group = PickGathered(real);
                if (Plugin.NightOnly.Value && !Util.IsNight()) lone = null;
                if (!Plugin.Watcher.Value || (Plugin.WatcherNightOnly.Value && !Util.IsNight())) group = null;
                var open = PickOpen(real);
                if (!Plugin.Giant.Value || (Plugin.GiantNightOnly.Value && !Util.IsNight())) open = null;
                var want = forcedKind; var pick = me;
                if (!forced)
                {
                    // Of the kinds whose condition is met right now, one is drawn at random.
                    var n = (lone != null ? 1 : 0) + (group != null ? 1 : 0) + (open != null ? 1 : 0);
                    if (n == 0) break;
                    var roll = UnityEngine.Random.Range(0, n);
                    if (lone != null && roll-- == 0) { want = LoneKind(); pick = lone; }
                    else if (group != null && roll-- == 0) { want = Kind.Watcher; pick = group; }
                    else { want = Kind.Giant; pick = open; }
                }
                if (pick == null || Time.time < nextHuntAt || !(forced || Plugin.AutoSpawn.Value)) break;
                Vector3 at;
                if (!(want == Kind.Watcher ? FindHiddenSpawn(pick.transform.position, real, Plugin.WatcherSpawnMin.Value, Plugin.WatcherSpawnMax.Value, out at)
                    : want == Kind.Giant ? FindOpenSpawn(pick.transform.position, out at) : FindSpawn(pick, out at)))
                { nextHuntAt = Time.time + 3f; Plugin.Info($"No spawn point found for the {want}; retrying."); break; }
                forcedHunt = forced; forced = false; kind = want;
                gathered.Clear(); openSince.Clear();
                StartHunt(pick, at);
                break;

            case Mode.Creating:
                HunterState.Clear();
                if (Time.time - modeSince < 1f) break;
                // From here the game simulates this body on this machine, like the host's own.
                body.netIdentity.isLocalPlayer = true;
                body.sleeper.preventSleeping = true;
                SetName();
                Set(ModeFor(kind), "body ready");
                break;

            case Mode.Hunting: Hunt(real); break;
            case Mode.Watching: Watch(real); break;
            case Mode.Roaming: Roam(real); break;
            case Mode.Leaving: Leave(real); break;
            case Mode.Fleeing: Flee(real); break;
        }

        var every = Out ? 2f : 15f;
        if (Plugin.Verbose.Value && Time.time - lastLog > every) Status(real.Count);
    }

    internal static void LocalPlayerCaught() { if (mode is Mode.Hunting or Mode.Watching) Park("caught the host", Cooldown()); }

    // The letter after the marker tells every machine which kind is out; lower case = a watcher standing still.
    private static void SetName()
    {
        var name = Util.Marker + (kind == Kind.Hunter ? "H" : kind == Kind.Flailer ? "B" : kind == Kind.Echoer ? "Y" : kind == Kind.Giant ? (mode == Mode.Leaving ? "g" : "G") : frozen ? "w" : "W") + Plugin.Version;
        if (body.playerNetworking.username != name) body.playerNetworking.Networkusername = name;
    }

    /// <summary>A player who has been outdoors, away from the spawn zone, for long enough.</summary>
    private static PlayerCharacter PickOpen(List<PlayerCharacter> real)
    {
        PlayerCharacter best = null; var bestSince = float.MaxValue;
        foreach (var p in real)
        {
            var pos = p.transform.position;
            if (Util.InSpawnZone(pos) || !Util.Outdoors(pos)) { openSince.Remove(p.Pointer); continue; }
            if (!openSince.TryGetValue(p.Pointer, out var since)) openSince[p.Pointer] = since = Time.time;
            if (Time.time - since >= Plugin.GiantOpenSeconds.Value && since < bestSince) { best = p; bestSince = since; }
        }
        return best;
    }

    /// <summary>Level ground under open sky with room around it, at about the players' height.</summary>
    private static bool FindOpenSpawn(Vector3 around, out Vector3 at)
    {
        at = default;
        var c = Plugin.GiantClearance.Value;
        for (var i = 0; i < 40; i++)
        {
            var dir = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
            var p = around + dir * UnityEngine.Random.Range(Plugin.GiantSpawnMin.Value, Mathf.Max(Plugin.GiantSpawnMin.Value, Plugin.GiantSpawnMax.Value));
            // From far overhead: the first thing the ray meets must be the ground itself, which makes the sky above it open.
            if (!Physics.Raycast(p + Vector3.up * 60f, Vector3.down, out var hit, 90f, Util.WorldMask, QueryTriggerInteraction.Ignore)) continue;
            if (hit.normal.y < 0.8f || Mathf.Abs(hit.point.y - around.y) > 12f) continue;
            if (Physics.CheckCapsule(hit.point + Vector3.up * (c + 0.6f), hit.point + Vector3.up * (c + 6f), c, Util.WorldMask, QueryTriggerInteraction.Ignore)) continue;
            at = hit.point + Vector3.up * 1.2f;
            return true;
        }
        return false;
    }

    private static void StartLeaving(string why)
    {
        var bp = body.transform.position;
        var starts = NetworkManager.startPositions;
        var centre = starts != null && starts.Count > 0 && starts[0] != null ? starts[0].position : ClientSide.home;
        leaveDir = bp - centre; leaveDir.y = 0f;
        if (leaveDir.sqrMagnitude < 1f) leaveDir = body.transform.forward;
        leaveDir.Normalize();
        Set(Mode.Leaving, why);
        SetName();
    }

    // Goes after the nearest player who is outdoors and not already in its grip. Picking up is done by each player's own machine.
    private static void Roam(List<PlayerCharacter> real)
    {
        var bp = body.transform.position;
        if (Time.time - modeSince > Plugin.GiantRoamSeconds.Value) { StartLeaving("roamed long enough"); return; }
        var hold = Util.HoldPoint(body);
        PlayerCharacter nearest = null; var nd = float.MaxValue; var holding = false;
        foreach (var p in real)
        {
            var pp = p.transform.position;
            if (ClientSide.InGrip(p, body)) { holding = true; continue; }
            if (Vector3.Distance(pp, hold) < 1.5f) { holding = true; continue; }
            // Close enough to grab: the giant picks them up the way one player picks up another, arms and all.
            if (Util.Flat(pp, bp) < Plugin.GiantGrabDistance.Value && Mathf.Abs(pp.y - bp.y) < 2.5f && Time.time > nextGrab)
            {
                nextGrab = Time.time + 2f;
                try { body.playerNetworking.UserCode_CmdPickUpPlayer__PlayerCharacter(p); Plugin.Info($"Giant pickup of {p.name}: in its hands = {ClientSide.InGrip(p, body)}"); }
                catch (Exception e) { Log.LogWarning($"giant pickup failed: {e.Message}"); nextGrab = Time.time + 30f; }
                holding = true; continue;
            }
            if (!Util.Outdoors(pp)) continue;
            if (!forcedHunt && Plugin.SpawnZoneIsSafe.Value && Util.InSpawnZone(pp)) continue;
            var d = Vector3.Distance(pp, bp);
            if (d < nd) { nd = d; nearest = p; }
        }
        if (nearest == null || nd > Plugin.GiveUpDistance.Value) { HunterState.Clear(); if (!holding && Time.time - modeSince > 8f) StartLeaving("nobody in the open nearby"); return; }
        target = nearest;
        if (Time.time >= nextSense) { nextSense = Time.time + 0.1f; Feel(); }
        pace = Mathf.Clamp(Plugin.GiantPace.Value, 0.1f, 1f);
        Steer(nearest.transform.position, false, 0.5f);
        pace = 1f;
        Unstick(() => { if (!FindOpenSpawn(nearest.transform.position, out var at)) return false; body.grease.Teleport(at, body.transform.rotation, false); return true; });
    }

    // Walks outward, away from where the session started, and vanishes.
    private static void Leave(List<PlayerCharacter> real)
    {
        var bp = body.transform.position;
        var nearest = float.MaxValue;
        foreach (var p in real) nearest = Mathf.Min(nearest, Vector3.Distance(p.transform.position, bp));
        if (Time.time - modeSince > Plugin.GiantLeaveSeconds.Value) { Park("walked away", Cooldown()); return; }
        if (Time.time - modeSince > 5f && nearest > 90f) { Park("walked away, nobody near", Cooldown()); return; }
        if (Time.time >= nextSense) { nextSense = Time.time + 0.1f; Feel(); }
        pace = Mathf.Clamp(Plugin.GiantPace.Value, 0.1f, 1f);
        Steer(bp + leaveDir * 20f, false, 0f);
        pace = 1f;
        Unstick(() => false);
    }

    /// <summary>A player who has stayed in one place with enough others for long enough.</summary>
    private static PlayerCharacter PickGathered(List<PlayerCharacter> real)
    {
        PlayerCharacter best = null; var bestSince = float.MaxValue;
        foreach (var p in real)
        {
            var pos = p.transform.position;
            var near = 1;
            foreach (var o in real) if (o.Pointer != p.Pointer && Vector3.Distance(o.transform.position, pos) < Plugin.WatcherGatherRadius.Value) near++;
            if (near < Plugin.WatcherMinPlayers.Value || Util.InSpawnZone(pos)) { gathered.Remove(p.Pointer); continue; }
            if (!gathered.TryGetValue(p.Pointer, out var g) || Vector3.Distance(g.at, pos) > Plugin.WatcherStayRadius.Value) gathered[p.Pointer] = g = (pos, Time.time);
            if (Time.time - g.since >= Plugin.WatcherGatherSeconds.Value && g.since < bestSince) { best = p; bestSince = g.since; }
        }
        return best;
    }

    /// <summary>A standing spot on the players' own floor that none of them can see: behind something, or failing that behind all their backs.</summary>
    private static bool FindHiddenSpawn(Vector3 around, List<PlayerCharacter> real, float min, float max, out Vector3 at)
    {
        at = default;
        var fallback = false;
        for (var i = 0; i < 40; i++)
        {
            var dir = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
            var p = around + dir * UnityEngine.Random.Range(min, Mathf.Max(min, max));
            // Start at head height, so indoors the ray finds the same floor and not the roof.
            if (!Physics.Raycast(p + Vector3.up * 2.2f, Vector3.down, out var hit, 8f, Util.WorldMask, QueryTriggerInteraction.Ignore)) continue;
            if (hit.normal.y < 0.7f || hit.distance < 0.8f) continue;
            var feetAt = hit.point;
            if (Physics.CheckCapsule(feetAt + Vector3.up * 0.5f, feetAt + Vector3.up * 1.5f, 0.3f, Util.WorldMask, QueryTriggerInteraction.Ignore)) continue;
            bool occluded = true, unseen = true;
            foreach (var pl in real)
            {
                var eye = Util.Eye(pl);
                if (Vector3.Distance(eye, feetAt) > 90f) continue;
                if (!Util.Blocked(eye, feetAt + Vector3.up) || !Util.Blocked(eye, feetAt + Vector3.up * 1.7f)) occluded = false;
                if (Util.CanSee(pl, feetAt, 100f, 90f)) unseen = false;
                if (Util.Flat(pl.transform.position, feetAt) < Mathf.Min(min, 6f)) { occluded = unseen = false; }
            }
            if (occluded) { at = feetAt + Vector3.up * 1.2f; return true; }
            if (unseen && !fallback) { at = feetAt + Vector3.up * 1.2f; fallback = true; }
        }
        return fallback;
    }

    private static void Watch(List<PlayerCharacter> real)
    {
        var bp = body.transform.position;
        PlayerCharacter nearest = null; var nd = float.MaxValue; var noticed = false;
        foreach (var p in real)
        {
            var d = Vector3.Distance(p.transform.position, bp);
            if (d < nd) { nd = d; nearest = p; }
            if (Util.CanSee(p, bp, Plugin.WatcherViewAngle.Value, Plugin.WatcherNoticeDistance.Value)) { noticed = true; noticedBy = p.name; }
        }
        if (nearest == null) { Park("no players", Cooldown()); return; }
        if (nd > Plugin.WatcherLeaveDistance.Value) { Park("players moved away", Cooldown()); return; }

        var np = nearest.transform.position;
        if (target != null && target.Pointer == nearest.Pointer && Vector3.Distance(np, lastTargetPos) > 25f) { Park("a player was caught or teleported", Cooldown()); return; }
        target = nearest; lastTargetPos = np;

        if (noticed) lastNoticed = Time.time;
        var freeze = Time.time - lastNoticed < 0.3f;
        if (!freeze && Time.time - modeSince > Plugin.WatcherMaxSeconds.Value) { Park("watched long enough", Cooldown()); return; }
        if (freeze != frozen) { frozen = freeze; Plugin.Info(frozen ? $"Watcher noticed by {noticedBy} at {nd:F0} m: standing still." : $"Watcher unnoticed again at {nd:F0} m: moving."); }
        SetName();

        if (frozen)
        {
            HunterState.Clear();
            stuck = 0; stuckPos = bp; nextStuckCheck = Time.time + 1.5f;
        }
        else
        {
            if (Time.time >= nextSense) { nextSense = Time.time + 0.1f; Feel(); }
            Steer(np, false, 0.6f);
            HunterState.Jitter = Plugin.WatcherHeadJitter.Value;
            // Nobody is looking, so when stuck it can quietly start again from another hidden spot, no farther than it was.
            Unstick(() =>
            {
                if (!FindHiddenSpawn(np, real, Mathf.Min(Plugin.WatcherSpawnMin.Value, nd * 0.5f), Mathf.Max(nd, 4f), out var at)) return false;
                body.grease.Teleport(at, body.transform.rotation, false);
                return true;
            });
        }
        if (frozen || HunterState.Jitter <= 0f) AimHead(nearest);
    }

    // Head input is taken to be degrees from straight ahead: x sideways, y up. The scales in the config correct it if not.
    private static void AimHead(PlayerCharacter at)
    {
        var from = body.transform.position + Vector3.up * 1.5f;
        var to = Util.Eye(at) - from;
        var fwd = body.transform.forward; fwd.y = 0f;
        var flat = to; flat.y = 0f;
        var lim = Plugin.WatcherHeadLimit.Value;
        var yaw = flat.sqrMagnitude < 0.01f ? 0f : Mathf.Clamp(Vector3.SignedAngle(fwd, flat, Vector3.up), -lim, lim);
        var pitch = Mathf.Clamp(Mathf.Atan2(to.y, Mathf.Max(flat.magnitude, 0.1f)) * Mathf.Rad2Deg, -lim, lim);
        HunterState.HeadAim = new Vector2(yaw * Plugin.WatcherHeadYawScale.Value, pitch * Plugin.WatcherHeadPitchScale.Value);
        HunterState.HeadLook = true;
    }

    /// <summary>A player used the scare item. Only counts while the hunter is out and near them.</summary>
    internal static void Scare(PlayerCharacter by)
    {
        if (mode != Mode.Hunting || body == null || Util.IsHunter(by)) return;
        var d = Vector3.Distance(by.transform.position, body.transform.position);
        if (d > Plugin.ScareRadius.Value) { Plugin.Info($"Scare item used {d:F0} m away: too far."); return; }
        scared = true;
        Set(Mode.Fleeing, $"scared by {by.name} from {d:F0} m");
    }

    private static float Cooldown() => scared ? Plugin.ScareCooldown.Value : UnityEngine.Random.Range(Plugin.CooldownMin.Value, Mathf.Max(Plugin.CooldownMin.Value, Plugin.CooldownMax.Value));

    private static PlayerCharacter PickTarget(List<PlayerCharacter> real)
    {
        PlayerCharacter best = null; var bestSince = float.MaxValue;
        foreach (var p in real)
        {
            var alone = real.Count == 1 ? Plugin.SoloCountsAsAlone.Value : !Util.HasCompany(p, real, Plugin.AloneRadius.Value);
            if (!alone || Util.InSpawnZone(p.transform.position)) { aloneSince.Remove(p.Pointer); continue; }
            if (!aloneSince.TryGetValue(p.Pointer, out var since)) aloneSince[p.Pointer] = since = Time.time;
            if (Time.time - since >= Plugin.AloneSeconds.Value && since < bestSince) { best = p; bestSince = since; }
        }
        return best;
    }

    /// <summary>A point on the ground near the target, behind them and out of their sight if possible.</summary>
    private static bool FindSpawn(PlayerCharacter t, out Vector3 at)
    {
        at = default;
        var tp = t.transform.position;
        var back = -t.transform.forward; back.y = 0f;
        if (back.sqrMagnitude < 0.01f) back = Vector3.forward;
        var found = false;
        for (var i = 0; i < 16; i++)
        {
            var dir = Quaternion.AngleAxis(UnityEngine.Random.Range(-1f, 1f) * (40f + i * 9f), Vector3.up) * back.normalized;
            var p = tp + dir * UnityEngine.Random.Range(Plugin.SpawnMin.Value, Plugin.SpawnMax.Value);
            // Start just above the target's own height, so roofs, treetops and cliffs overhead are not picked.
            if (!Physics.Raycast(p + Vector3.up * 8f, Vector3.down, out var hit, 20f, Util.WorldMask, QueryTriggerInteraction.Ignore)) continue;
            if (hit.normal.y < 0.7f || hit.distance < 1f) continue;
            at = hit.point + Vector3.up * 1.2f; found = true;
            if (Util.Blocked(Util.Chest(t), at)) return true;   // hidden from the target: take it
        }
        return found;
    }

    private static void StartHunt(PlayerCharacter t, Vector3 at)
    {
        target = t; trail.Clear(); trailIndex = -1; stuck = 0; avoid = 0f; frozen = false; lastNoticed = -10f;
        lastTargetPos = t.transform.position; stuckPos = at; nextStuckCheck = Time.time + 2f;
        var look = t.transform.position - at; look.y = 0f;
        var rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;

        if (body == null)
        {
            var go = UnityEngine.Object.Instantiate(NetworkManager.singleton.playerPrefab, at, rot);
            go.name = "BigScaryHunter";
            NetworkServer.Spawn(go, NetworkServer.localConnection);
            body = go.GetComponent<PlayerCharacter>();
            HunterState.BodyPtr = body.Pointer;
            Set(Mode.Creating, $"spawned body at {at}, {Vector3.Distance(at, t.transform.position):F0} m from target");
            return;
        }
        body.grease.Teleport(at, rot, false);
        body.playerNetworking.NetworkisGhost = false;
        SetName();
        Set(ModeFor(kind), $"{kind} appeared at {at}, {Vector3.Distance(at, t.transform.position):F0} m from target");
    }

    // Each arm has two switches in the game, raise and point: raise alone is up, point alone is forwards, both is out to the side.
    private static void Flail()
    {
        if (Time.time >= nextArmL) { armL = UnityEngine.Random.Range(1, 4); nextArmL = Time.time + UnityEngine.Random.Range(Plugin.FlailMin.Value, Mathf.Max(Plugin.FlailMin.Value, Plugin.FlailMax.Value)); }
        if (Time.time >= nextArmR) { armR = UnityEngine.Random.Range(1, 4); nextArmR = Time.time + UnityEngine.Random.Range(Plugin.FlailMin.Value, Mathf.Max(Plugin.FlailMin.Value, Plugin.FlailMax.Value)); }
        SetArms(armL, armR);
    }

    // The kinds that come for a lone player share that condition equally.
    private static Kind LoneKind()
    {
        var n = 1 + (Plugin.Flailer.Value ? 1 : 0) + (Plugin.Echoer.Value ? 1 : 0);
        var roll = UnityEngine.Random.Range(0, n);
        if (roll == 0) return Kind.Hunter;
        if (Plugin.Flailer.Value && --roll == 0) return Kind.Flailer;
        return Kind.Echoer;
    }

    private static void SetArms(int l, int r)
    {
        if (body == null) return;
        bool wl = l is 1 or 3, pl = l is 2 or 3, wr = r is 1 or 3, pr = r is 2 or 3;
        if (wl && !HunterState.WaveL) HunterState.WaveLDownFrame = Time.frameCount + 1;
        if (wr && !HunterState.WaveR) HunterState.WaveRDownFrame = Time.frameCount + 1;
        HunterState.WaveL = wl; HunterState.WaveR = wr;
        if (l == sentL && r == sentR) return;
        sentL = l; sentR = r;
        var d = body.decisions;
        if (d != null) { d.leftHandIsPointing = pl; d.rightHandIsPointing = pr; }
        // Also written straight into the synced state, so other machines see it whatever the input path does.
        var pn = body.playerNetworking;
        pn.NetworkleftArmWaving = wl; pn.NetworkrightArmWaving = wr; pn.NetworkleftArmPointing = pl; pn.NetworkrightArmPointing = pr;
    }

    private static void Park(string why, float cooldown)
    {
        HunterState.Clear(); reverse = false;
        try { SetArms(0, 0); } catch (Exception e) { Log.LogWarning($"arms reset failed: {e.Message}"); }
        if (body != null) body.playerNetworking.NetworkisGhost = true;
        target = null; nextHuntAt = Time.time + cooldown; scared = false;
        Set(Mode.Parked, $"{why}; next hunt in {cooldown:F0} s");
    }

    private static void Hunt(List<PlayerCharacter> real)
    {
        if (target == null) { Park("target left", Cooldown()); return; }
        var tp = target.transform.position;
        var bp = body.transform.position;

        if (Vector3.Distance(tp, lastTargetPos) > 25f) { Park("target was caught or teleported", Cooldown()); return; }
        lastTargetPos = tp;
        if (Util.HasCompany(target, real, Plugin.GroupRadius.Value)) { Set(Mode.Fleeing, "target has company"); return; }
        if (!forcedHunt && Plugin.SpawnZoneIsSafe.Value && Util.InSpawnZone(tp)) { Set(Mode.Fleeing, "target reached the spawn zone"); return; }
        if (!forcedHunt && Plugin.NightOnly.Value && !Util.IsNight()) { Set(Mode.Fleeing, "day broke"); return; }
        if (Vector3.Distance(tp, bp) > Plugin.GiveUpDistance.Value) { Park("outrun", Cooldown()); return; }
        if (Time.time - modeSince > Plugin.MaxHuntSeconds.Value) { Set(Mode.Fleeing, "hunt timed out"); return; }

        reverse = kind == Kind.Flailer;
        if (trail.Count == 0 || Vector3.Distance(trail[trail.Count - 1], tp) > 1.5f)
        {
            trail.Add(tp);
            if (trail.Count > 400) { trail.RemoveAt(0); if (trailIndex > 0) trailIndex--; }
        }

        if (Time.time >= nextSense)
        {
            nextSense = Time.time + 0.1f;
            sees = !Util.Blocked(Util.Chest(body), Util.Chest(target)) && Mathf.Abs(tp.y - bp.y) < 4f;
            if (sees) { goal = tp; trailIndex = -1; }
            else goal = TrailGoal(bp, tp);
            Feel();
        }
        else if (sees) goal = tp;

        var flailer = kind == Kind.Flailer;
        var plain = flailer || kind == Kind.Echoer;   // these walk, and keep their heads still
        var sprint = !plain && Time.time % 6f < 6f * Mathf.Clamp01(Plugin.SprintDuty.Value) && Util.Flat(bp, tp) > 5f;
        // The echo hunter never closes in: once it can see its target it stops a few steps short and just keeps facing them.
        var echoer = kind == Kind.Echoer;
        Steer(goal, sprint, echoer && sees ? Mathf.Max(0.6f, Plugin.EchoFollowDistance.Value) : 0.6f);
        HunterState.Jitter = plain ? 0f : Plugin.HeadJitter.Value;
        if (flailer) Flail();
        if (echoer) AimHead(target);
        Unstick(() => { if (!FindSpawn(target, out var at)) return false; body.grease.Teleport(at, body.transform.rotation, false); trailIndex = -1; return true; });
    }

    // Walk the target's own footsteps: wherever they went was walkable.
    private static Vector3 TrailGoal(Vector3 bp, Vector3 tp)
    {
        if (trail.Count == 0) return tp;
        if (trailIndex < 0 || trailIndex >= trail.Count)
        {
            var best = float.MaxValue;
            for (var i = 0; i < trail.Count; i++)
            {
                var d = Vector3.Distance(trail[i], bp);
                if (d <= best) { best = d; trailIndex = i; }
            }
        }
        // Skip ahead to the newest footprint the hunter can see from here.
        var chest = Util.Chest(body);
        for (var i = trail.Count - 1; i > trailIndex; i -= 3)
            if (Vector3.Distance(trail[i], bp) < 40f && !Util.Blocked(chest, trail[i] + Vector3.up * Plugin.ChestHeight.Value)) { trailIndex = i; break; }
        while (trailIndex < trail.Count - 1 && Util.Flat(trail[trailIndex], bp) < 1.5f) trailIndex++;
        return trail[trailIndex];
    }

    private static void Flee(List<PlayerCharacter> real)
    {
        var bp = body.transform.position;
        reverse = false;
        var away = Vector3.zero; var seen = false; var nearest = float.MaxValue;
        foreach (var p in real)
        {
            var pp = p.transform.position;
            var d = Vector3.Distance(pp, bp);
            nearest = Mathf.Min(nearest, d);
            if (d < 80f) away += (bp - pp).normalized / Mathf.Max(d, 1f);
            if (d < 80f && !Util.Blocked(Util.Chest(p), Util.Chest(body))) seen = true;
        }
        if (Time.time - modeSince > 2f && (!seen || nearest > 60f)) { Park("fled out of sight", Cooldown()); return; }
        if (Time.time - modeSince > Plugin.FleeSeconds.Value) { Park("fled long enough", Cooldown()); return; }

        away.y = 0f;
        if (away.sqrMagnitude < 1e-6f) away = body.transform.forward;
        if (Time.time >= nextSense) { nextSense = Time.time + 0.1f; Feel(); }
        Steer(bp + away.normalized * 10f, true, 0f);
        HunterState.Jitter = kind is Kind.Flailer or Kind.Echoer ? 0f : Plugin.HeadJitter.Value;
        if (kind == Kind.Flailer) Flail();
        Unstick(() => false);
    }

    /// <summary>Short rays ahead: steer around what is in the way, jump what is low.</summary>
    private static void Feel()
    {
        var t = body.transform; var pos = t.position;
        feet = Physics.Raycast(pos + Vector3.up, Vector3.down, out var g, 4f, Util.WorldMask, QueryTriggerInteraction.Ignore) ? g.point.y : pos.y;
        var fwd = t.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) return;
        fwd.Normalize();
        if (reverse) fwd = -fwd;   // feel along the direction of travel
        var o = new Vector3(pos.x, feet + 0.9f, pos.z);
        bool Hit(Vector3 from, Vector3 dir, float len) => Physics.SphereCast(from, 0.2f, dir, out _, len, Util.WorldMask, QueryTriggerInteraction.Ignore);

        var centre = Hit(o, fwd, 1.8f);
        var left = Hit(o, Quaternion.AngleAxis(-40f, Vector3.up) * fwd, 2f);
        var right = Hit(o, Quaternion.AngleAxis(40f, Vector3.up) * fwd, 2f);
        avoid = (left ? 1f : 0f) - (right ? 1f : 0f);
        if (centre && avoid == 0f) avoid = side;

        var low = Physics.Raycast(new Vector3(pos.x, feet + 0.35f, pos.z), fwd, 1.2f, Util.WorldMask, QueryTriggerInteraction.Ignore);
        var high = Physics.Raycast(new Vector3(pos.x, feet + 1.6f, pos.z), fwd, 1.8f, Util.WorldMask, QueryTriggerInteraction.Ignore);
        if (low && !high) Jump();
    }

    private static void Jump()
    {
        if (Time.time < HunterState.JumpHeldUntil + 0.6f) return;
        HunterState.JumpDownFrame = Time.frameCount + 1;
        HunterState.JumpHeldUntil = Time.time + 0.3f;
    }

    private static void Steer(Vector3 to, bool sprint, float stopAt)
    {
        var t = body.transform;
        var d = to - t.position; d.y = 0f;
        dist = d.magnitude;
        var fwd = t.forward; fwd.y = 0f;
        // Backwards: the back is what gets pointed at the goal, and sideways input is mirrored.
        var dir = reverse ? -1f : 1f;
        yawErr = dist > 0.05f ? Vector3.SignedAngle(fwd * dir, d, Vector3.up) : 0f;
        HunterState.LookX = Mathf.Clamp(yawErr * Plugin.LookGain.Value + avoid * 0.9f, -1f, 1f);
        HunterState.MoveY = (dist <= stopAt ? 0f : Mathf.Abs(yawErr) < 60f ? 1f : 0.3f) * pace * dir;
        HunterState.MoveX = (Time.time < strafeUntil ? side : avoid * 0.6f) * dir;
        if (sprint && !HunterState.Sprint) HunterState.SprintDownFrame = Time.frameCount + 1;
        HunterState.Sprint = sprint;
    }

    private static void Unstick(Func<bool> relocate)
    {
        if (Time.time < nextStuckCheck) return;
        nextStuckCheck = Time.time + 1.5f;
        var bp = body.transform.position;
        var moved = Vector3.Distance(bp, stuckPos);
        stuckPos = bp;
        if (moved > 0.4f || Mathf.Abs(HunterState.MoveY) < 0.4f) { stuck = 0; return; }
        stuck++;
        side = -side; strafeUntil = Time.time + 1f; Jump();
        if (stuck < 5) return;
        stuck = 0;
        if (mode is Mode.Hunting or Mode.Watching or Mode.Roaming && relocate()) Plugin.Info("Stuck: moved to a new spot near the target.");
        else Park("stuck", Cooldown());
    }

    private static void Status(int players)
    {
        lastLog = Time.time;
        if (body == null) { Plugin.Info($"[{mode}] no body yet; players={players}; night={Util.IsNight()}; next hunt in {Mathf.Max(0f, nextHuntAt - Time.time):F0} s"); return; }
        var rb = body.rb;
        var me = WorldManager.localPlayerCharacter;
        var v = rb == null ? Vector3.zero : rb.velocity; v.y = 0f;
        var hb = body.registry == null ? null : body.registry.headBone;
        var aim = "";
        if (mode == Mode.Watching && hb != null && target != null)
        {
            // For checking the head aim against what the head bone really does.
            var to = (Util.Eye(target) - hb.position).normalized;
            aim = $"frozen={frozen} noticedBy={noticedBy} aim={HunterState.HeadAim} boneVsTarget(f/u/r)={Vector3.Angle(hb.forward, to):F0}/{Vector3.Angle(hb.up, to):F0}/{Vector3.Angle(hb.right, to):F0} ";
        }
        if (kind == Kind.Flailer && Out)
        {
            var pn = body.playerNetworking; var ge = body.gestures;
            aim += $"arms={armL}/{armR} synced(wave L/R, point L/R)={pn.leftArmWaving}/{pn.rightArmWaving},{pn.leftArmPointing}/{pn.rightArmPointing} local point L/R={(ge == null ? "-" : ge.leftArmPointing + "/" + ge.rightArmPointing)} ";
        }
        Plugin.Info($"[{mode}] {aim}pos={body.transform.position} feet={feet:F1} speed={v.magnitude:F1} dist={dist:F1} yawErr={yawErr:F0} sees={sees} trail={trailIndex}/{trail.Count} " +
                    $"avoid={avoid:F0} stuck={stuck} in=({HunterState.MoveX:F1},{HunterState.MoveY:F1},look {HunterState.LookX:F2},sprint {HunterState.Sprint}) " +
                    $"night={Util.IsNight()} inSpawnZone={(me != null && Util.InSpawnZone(me.transform.position))} ghost={body.playerNetworking.isGhost} head={body.head.headState} players={players} next={Mathf.Max(0f, nextHuntAt - Time.time):F0}s " +
                    $"myHead={(me == null ? Vector2.zero : me.head.headState)} mySpeed={(me == null || me.rb == null ? 0f : new Vector3(me.rb.velocity.x, 0f, me.rb.velocity.z).magnitude):F1} mySpeechless={(me == null ? 0f : me.speechless.speechlessness):F2}");
    }
}
