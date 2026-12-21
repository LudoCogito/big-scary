using System.Collections.Generic;
using UnityEngine;

namespace BigScary.Hunter;

internal static class Util
{
    /// <summary>Prefix of the hunter body's synced player name; how other machines recognise it.</summary>
    internal const string Marker = "\u200B";

    private static int worldMask;

    /// <summary>Everything except player bodies, for obstacle and line-of-sight checks.</summary>
    internal static int WorldMask
    {
        get
        {
            if (worldMask != 0) return worldMask;
            var m = ~0;
            foreach (var n in new[] { "Player", "PlayerSegment", "GhostPlayer", "Ignore Raycast", "UI" })
            {
                var l = LayerMask.NameToLayer(n);
                if (l >= 0) m &= ~(1 << l);
            }
            return worldMask = m;
        }
    }

    internal static Vector3 Chest(PlayerCharacter p) => p.transform.position + Vector3.up * Plugin.ChestHeight.Value;

    internal static bool Blocked(Vector3 a, Vector3 b) => Physics.Linecast(a, b, WorldMask, QueryTriggerInteraction.Ignore);

    internal static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

    internal static bool IsHunter(PlayerCharacter p)
    {
        if (p.Pointer == HunterState.BodyPtr || p.Pointer == ClientSide.HunterPtr) return true;
        return false;
    }

    /// <summary>The slow check, by synced name. ClientSide runs it twice a second and caches the answer.</summary>
    internal static bool HasHunterName(PlayerCharacter p)
    {
        var pn = p.playerNetworking;
        if (pn == null) return false;
        var name = pn.username;
        return name != null && name.StartsWith(Marker, System.StringComparison.Ordinal);
    }

    /// <summary>Within SpawnZoneRadius of a session start position (or of where the host first stood, if none are known).</summary>
    internal static bool InSpawnZone(Vector3 pos)
    {
        var r = Plugin.SpawnZoneRadius.Value;
        if (r <= 0f) return false;
        var starts = Mirror.NetworkManager.startPositions;
        var any = false;
        for (var i = 0; starts != null && i < starts.Count; i++)
        {
            if (starts[i] == null) continue;
            any = true;
            if (Vector3.Distance(starts[i].position, pos) < r) return true;
        }
        return !any && ClientSide.haveHome && Vector3.Distance(ClientSide.home, pos) < r;
    }

    /// <summary>The sky system's own night flag. Counts as day if the sky system is not there.</summary>
    internal static bool IsNight()
    {
        var env = Enviro.EnviroManager.instance;
        return env != null && env.isNight;
    }

    internal static List<PlayerCharacter> RealPlayers()
    {
        var list = new List<PlayerCharacter>();
        var all = PlayerCharacter.allPlayerCharacters;
        if (all == null) return list;
        for (var i = 0; i < all.Count; i++)
        {
            var p = all[i];
            if (p != null && !IsHunter(p)) list.Add(p);
        }
        return list;
    }

    /// <summary>Which kind of hunter a body is, from the letter after the marker in its synced name. 'w' is a watcher standing still.</summary>
    internal static char KindOf(PlayerCharacter p)
    {
        var pn = p.playerNetworking;
        var name = pn == null ? null : pn.username;
        return name != null && name.Length > Marker.Length ? name[Marker.Length] : 'H';
    }

    internal static Vector3 Eye(PlayerCharacter p) => p.transform.position + Vector3.up * 1.5f;

    /// <summary>Where a player is looking: the real camera for this machine's player, body heading plus head turn for the others.</summary>
    internal static Vector3 ViewDir(PlayerCharacter p)
    {
        var me = WorldManager.localPlayerCharacter;
        if (me != null && me.Pointer == p.Pointer && Camera.main != null) return Camera.main.transform.forward;
        var f = p.transform.forward; f.y = 0f;
        var head = p.head;
        var yaw = head == null ? 0f : head.headState.x * Mathf.Sign(Plugin.WatcherHeadYawScale.Value);
        return Quaternion.AngleAxis(Mathf.Clamp(yaw, -90f, 90f), Vector3.up) * f.normalized;
    }

    /// <summary>True when the point is inside the player's view and at least one of two heights on it is unobstructed.</summary>
    internal static bool CanSee(PlayerCharacter p, Vector3 feet, float halfAngle, float maxDist)
    {
        var eye = Eye(p);
        var to = feet + Vector3.up - eye;
        if (to.magnitude > maxDist) return false;
        var dir = ViewDir(p);
        var me = WorldManager.localPlayerCharacter;
        var local = me != null && me.Pointer == p.Pointer;
        if (!local) to.y = 0f;   // only the heading of other players is known well
        if (to.sqrMagnitude > 0.25f && Vector3.Angle(dir, to) > halfAngle) return false;
        return !Blocked(eye, feet + Vector3.up * 1.0f) || !Blocked(eye, feet + Vector3.up * 1.7f);
    }

    /// <summary>Nothing overhead for 60 m.</summary>
    internal static bool Outdoors(Vector3 feet) => !Physics.Raycast(feet + Vector3.up * 1.5f, Vector3.up, 60f, WorldMask, QueryTriggerInteraction.Ignore);

    /// <summary>Where the giant holds a picked-up player. Every machine works it out the same way.</summary>
    internal static Vector3 HoldPoint(PlayerCharacter giant)
    {
        var t = giant.transform;
        var f = t.forward; f.y = 0f;
        return t.position + Vector3.up * Plugin.GiantHoldHeight.Value + f.normalized * 1.2f;
    }

    internal static bool HasCompany(PlayerCharacter p, List<PlayerCharacter> real, float radius)
    {
        foreach (var o in real)
            if (o.Pointer != p.Pointer && Vector3.Distance(o.transform.position, p.transform.position) < radius) return true;
        return false;
    }
}
