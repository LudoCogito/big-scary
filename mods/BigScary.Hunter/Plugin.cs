using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace BigScary.Hunter;

/// <summary>
/// A player body that carries the silent bell's effect and hunts players who are alone.
/// The host runs the body (Brain.cs). Every player with the plugin shows the bell effect
/// around it and handles being caught themselves (ClientSide.cs).
/// </summary>
[BepInPlugin(Guid, "Big Scary — Hunter", Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "com.bigscary.hunter";
    public const string Version = "0.14.0";
    internal static ConfigEntry<bool> Verbose;
    /// <summary>Detail for working on the mod; off unless [Debug] Verbose is set.</summary>
    internal static void Info(string text) { if (Verbose.Value) Trace.LogInfo(text); }
    internal static BepInEx.Logging.ManualLogSource Trace;

    internal static ConfigEntry<KeyCode> HuntKey, FleeKey, ParkKey, WatchKey, GiantKey, FlailerKey;
    internal static ConfigEntry<bool> Flailer, RemoteArms;
    internal static ConfigEntry<KeyCode> EchoKey;
    internal static ConfigEntry<float> EchoSeconds, EchoDelay, EchoRange, EchoPitch, EchoPeak, EchoHearRange, EchoThreshold, EchoGap, EchoDistortion, EchoFollowDistance;
    internal static ConfigEntry<int> EchoCrush;
    internal static ConfigEntry<bool> Echoer, CallLog;
    internal static ConfigEntry<string> HunterCall, WatcherCall, GiantCall, FlailerCall, EchoCall;
    internal static ConfigEntry<float> HunterCallPitch, WatcherCallPitch, GiantCallPitch, FlailerCallPitch, EchoCallPitch, CallMin, CallMax, CallRange, CallVolume, CallMaxSeconds;
    internal static ConfigEntry<string> EchoColor;
    internal static ConfigEntry<string> FlailerColor;
    internal static ConfigEntry<float> FlailMin, FlailMax;
    internal static ConfigEntry<int> WaveLeftAction, WaveRightAction;
    internal static ConfigEntry<bool> Giant, GiantNightOnly;
    internal static ConfigEntry<string> GiantColor, GiantScaleMode;
    internal static ConfigEntry<float> GiantScale, GiantPace, GiantOpenSeconds, GiantSpawnMin, GiantSpawnMax, GiantClearance, GiantGrabDistance,
        GiantHoldSeconds, GiantHoldHeight, GiantRoamSeconds, GiantLeaveSeconds;
    internal static ConfigEntry<bool> Watcher, WatcherNightOnly, WatcherCatches;
    internal static ConfigEntry<int> WatcherMinPlayers;
    internal static ConfigEntry<string> WatcherColor;
    internal static ConfigEntry<float> WatcherGatherRadius, WatcherStayRadius, WatcherGatherSeconds, WatcherSpawnMin, WatcherSpawnMax,
        WatcherLeaveDistance, WatcherMaxSeconds, WatcherViewAngle, WatcherNoticeDistance, WatcherHeadLimit, WatcherHeadYawScale, WatcherHeadPitchScale, WatcherHeadJitter;
    internal static ConfigEntry<int> MoveXAction, MoveYAction, LookXAction, SprintAction, JumpAction;
    internal static ConfigEntry<string> BodyColor, BellSound, ScareProp;
    internal static ConfigEntry<float> ScareRadius, ScareCooldown;
    internal static ConfigEntry<bool> LogProps, NightOnly;
    internal static ConfigEntry<bool> AutoSpawn, SoloCountsAsAlone, Bell, SpawnZoneIsSafe;
    internal static ConfigEntry<float> FirstDelay, CooldownMin, CooldownMax, AloneRadius, AloneSeconds, GroupRadius,
        SpawnMin, SpawnMax, CatchDistance, GiveUpDistance, MaxHuntSeconds, SprintDuty, LookGain, SpawnZoneRadius, HeadJitter,
        BellInner, BellOuter, ChestHeight, FleeSeconds;

    public override void Load()
    {
        Trace = Log;
        Verbose = Config.Bind("Debug", "Verbose", false, "Write detailed status lines to the log. Only useful when working on the mod.");
        HuntKey = Config.Bind("Keys", "HuntKey", KeyCode.F9, "Host: start a hunt on yourself now.");
        FleeKey = Config.Bind("Keys", "FleeKey", KeyCode.F10, "Host: make the hunter run away now.");
        ParkKey = Config.Bind("Keys", "ParkKey", KeyCode.F11, "Host: make the hunter vanish now.");

        WatchKey = Config.Bind("Keys", "WatchKey", KeyCode.F8, "Host: start a watcher on yourself now.");

        Watcher = Config.Bind("Watcher", "Enabled", true, "The watcher: appears out of sight near players who stay together in one place, creeps closer while nobody looks at it, and stands still while anyone does.");
        WatcherNightOnly = Config.Bind("Watcher", "NightOnly", false, "The watcher only appears at night. WatchKey ignores it.");
        WatcherMinPlayers = Config.Bind("Watcher", "MinPlayers", 2, "How many players must be together for the watcher to appear.");
        WatcherGatherRadius = Config.Bind("Watcher", "GatherRadius", 15f, "Players within this many metres of each other count as together.");
        WatcherStayRadius = Config.Bind("Watcher", "StayRadius", 20f, "The players must stay within this many metres of where they gathered.");
        WatcherGatherSeconds = Config.Bind("Watcher", "GatherSeconds", 45f, "How long they must stay there before the watcher can appear.");
        WatcherSpawnMin = Config.Bind("Watcher", "SpawnMin", 10f, "Nearest the watcher appears to the players, metres.");
        WatcherSpawnMax = Config.Bind("Watcher", "SpawnMax", 28f, "Farthest the watcher appears from the players, metres.");
        WatcherLeaveDistance = Config.Bind("Watcher", "LeaveDistance", 40f, "The watcher vanishes when every player is at least this far from it.");
        WatcherMaxSeconds = Config.Bind("Watcher", "MaxSeconds", 600f, "After this long the watcher vanishes the next time nobody is looking.");
        WatcherViewAngle = Config.Bind("Watcher", "ViewAngle", 50f, "A player notices the watcher when it is within this many degrees of where they look, and nothing is in the way.");
        WatcherNoticeDistance = Config.Bind("Watcher", "NoticeDistance", 60f, "Beyond this distance the watcher is not noticed.");
        WatcherCatches = Config.Bind("Watcher", "Catches", true, "A watcher that reaches a player unnoticed catches them, like the hunter. False = it only stands next to them.");
        WatcherColor = Config.Bind("Watcher", "BodyColor", "FF0000", "Colour of the watcher's body as RRGGBB.");
        WatcherHeadLimit = Config.Bind("Watcher", "HeadLimit", 60f, "How far the watcher's head turns from straight ahead to keep looking at a player, degrees.");
        WatcherHeadYawScale = Config.Bind("Watcher", "HeadYawScale", 1f, "Head input per degree sideways. Negative flips the direction.");
        WatcherHeadPitchScale = Config.Bind("Watcher", "HeadPitchScale", 1f, "Head input per degree up. Negative flips the direction.");
        WatcherHeadJitter = Config.Bind("Watcher", "HeadJitter", 0f, "Head jitter while the watcher moves. 0 = it keeps looking at the nearest player.");

        GiantKey = Config.Bind("Keys", "GiantKey", KeyCode.F3, "Host: start a giant near yourself now.");

        Giant = Config.Bind("Giant", "Enabled", true, "The giant: appears in open ground near players who are outdoors, walks slowly after them, picks up anyone it reaches, and after a while walks off and vanishes.");
        GiantNightOnly = Config.Bind("Giant", "NightOnly", false, "The giant only appears at night. GiantKey ignores it.");
        GiantScale = Config.Bind("Giant", "Scale", 4f, "Size of the giant; 1 is a normal player.");
        GiantScaleMode = Config.Bind("Giant", "ScaleMode", "Visual", "Visual = only the model is enlarged and it moves and collides like a normal player. Body = the whole body including its collision is enlarged.");
        GiantColor = Config.Bind("Giant", "BodyColor", "00FF00", "Colour of the giant's body as RRGGBB.");
        GiantPace = Config.Bind("Giant", "Pace", 0.5f, "How fast the giant walks, as a share of normal walking speed.");
        GiantOpenSeconds = Config.Bind("Giant", "OpenSeconds", 30f, "How long a player must be outdoors, away from the spawn zone, before the giant can appear.");
        GiantSpawnMin = Config.Bind("Giant", "SpawnMin", 25f, "Nearest the giant appears to that player, metres.");
        GiantSpawnMax = Config.Bind("Giant", "SpawnMax", 45f, "Farthest the giant appears from that player, metres.");
        GiantClearance = Config.Bind("Giant", "Clearance", 2.5f, "Open ground needed around the spot where the giant appears, metres. It also needs open sky.");
        GiantGrabDistance = Config.Bind("Giant", "GrabDistance", 3f, "The giant picks up a player this close, metres.");
        GiantHoldSeconds = Config.Bind("Giant", "HoldSeconds", 6f, "How long a picked-up player is held before they are sent back to the start without their things.");
        GiantHoldHeight = Config.Bind("Giant", "HoldHeight", 4.5f, "How high above the giant's feet a picked-up player is held, metres.");
        GiantRoamSeconds = Config.Bind("Giant", "RoamSeconds", 120f, "How long the giant goes after players before it walks away.");
        GiantLeaveSeconds = Config.Bind("Giant", "LeaveSeconds", 45f, "How long the giant walks away before it vanishes.");

        FlailerKey = Config.Bind("Keys", "FlailerKey", KeyCode.F4, "Host: start a flailer on yourself now.");

        Flailer = Config.Bind("Flailer", "Enabled", true, "The flailer: follows the hunter's rules, but walks backwards toward its target and throws its arms about.");
        FlailerColor = Config.Bind("Flailer", "BodyColor", "0000FF", "Colour of the flailer's body as RRGGBB.");
        FlailMin = Config.Bind("Flailer", "FlailMin", 0.12f, "Shortest time an arm stays in one position, seconds.");
        FlailMax = Config.Bind("Flailer", "FlailMax", 0.45f, "Longest time an arm stays in one position, seconds.");

        EchoKey = Config.Bind("Keys", "EchoKey", KeyCode.F2, "Host: start an echo hunter on yourself now.");
        Echoer = Config.Bind("Echo", "Enabled", true, "The echo hunter: comes for a lone player, follows them at a walk without ever touching them, and repeats back what they say.");
        EchoFollowDistance = Config.Bind("Echo", "FollowDistance", 4f, "It stops this far from the player it follows, metres.");
        EchoColor = Config.Bind("Echo", "BodyColor", "FFFF00", "Colour of the echo hunter's body as RRGGBB.");
        EchoHearRange = Config.Bind("Echo", "HearRange", 30f, "It listens to a player within this many metres.");
        EchoThreshold = Config.Bind("Echo", "Threshold", 0.03f, "How loud the microphone must get before a recording starts, 0..1. Raise it if it records background noise.");
        EchoGap = Config.Bind("Echo", "Gap", 1.5f, "Pause after an echo before it listens again, seconds.");
        EchoSeconds = Config.Bind("Echo", "Seconds", 3f, "How long to record, seconds (up to about 9).");
        EchoDelay = Config.Bind("Echo", "Delay", 2f, "Wait between the end of the recording and the playback, seconds.");
        EchoRange = Config.Bind("Echo", "Range", 40f, "The playback fades to silence at this distance, metres.");
        EchoPitch = Config.Bind("Echo", "Pitch", 0.7f, "Playback speed and pitch; 1 is unchanged, lower is deeper and slower.");
        EchoDistortion = Config.Bind("Echo", "Distortion", 0.5f, "How heavily the voice is distorted, 0..1. 0 leaves it clean.");
        EchoCrush = Config.Bind("Echo", "Crush", 3, "Adds a gritty low-fidelity edge; 1 is off, higher is rougher.");
        EchoPeak = Config.Bind("Echo", "Peak", 0.8f, "The recording is made louder until its loudest point reaches this level, 0..1.");

        const string sets = "Part of a sound set's name: bird_kookaburra, bird_magpie, bird_magpie_quiet, bird_woodland_chirp, bird_woodland_quiet, bird_woodland_sing, bird_heath_chirp, bird_heath_quiet, bird_heath_whip, bird_marsh_chirp, bird_marsh_sing, bird_coastal_gull, bird_coastal_gull_quiet, frog_rainforest, frog_marsh, cricket. Empty = silent.";
        HunterCall = Config.Bind("Calls", "Hunter", "", "Animal call the black hunter makes. " + sets);
        HunterCallPitch = Config.Bind("Calls", "HunterPitch", 0.5f, "Pitch of the black hunter's call; 1 is natural, lower is deeper and slower.");
        WatcherCall = Config.Bind("Calls", "Watcher", "", "Animal call the red watcher makes. " + sets);
        WatcherCallPitch = Config.Bind("Calls", "WatcherPitch", 1f, "Pitch of the red watcher's call.");
        GiantCall = Config.Bind("Calls", "Giant", "bird_magpie", "Animal call the green giant makes. " + sets);
        GiantCallPitch = Config.Bind("Calls", "GiantPitch", 0.4f, "Pitch of the green giant's call.");
        FlailerCall = Config.Bind("Calls", "Flailer", "bird_kookaburra", "Animal call the blue flailer makes. " + sets);
        FlailerCallPitch = Config.Bind("Calls", "FlailerPitch", 1f, "Pitch of the blue flailer's call.");
        EchoCall = Config.Bind("Calls", "Echo", "", "Animal call the yellow echo hunter makes. " + sets);
        EchoCallPitch = Config.Bind("Calls", "EchoPitch", 1f, "Pitch of the yellow echo hunter's call.");
        CallMin = Config.Bind("Calls", "MinInterval", 5f, "Shortest time between calls, seconds.");
        CallMax = Config.Bind("Calls", "MaxInterval", 11f, "Longest time between calls, seconds.");
        CallMaxSeconds = Config.Bind("Calls", "MaxClipSeconds", 9f, "Clips longer than this are not used.");
        CallRange = Config.Bind("Calls", "Range", 70f, "A call fades to silence at this distance, metres.");
        CallVolume = Config.Bind("Calls", "Volume", 1f, "Loudness of the calls, 0..1.");
        CallLog = Config.Bind("Calls", "Log", false, "Write each call to the log.");

        AutoSpawn = Config.Bind("Hunt", "AutoSpawn", true, "Start hunts automatically. False = only with HuntKey.");
        NightOnly = Config.Bind("Hunt", "NightOnly", false, "Hunts only start at night, and a hunt under way ends when day breaks. Hunts started with HuntKey ignore it.");
        SoloCountsAsAlone = Config.Bind("Hunt", "SoloCountsAsAlone", true, "A player in a one-player session counts as alone.");
        FirstDelay = Config.Bind("Hunt", "FirstDelay", 30f, "Seconds after the session starts before the first hunt.");
        CooldownMin = Config.Bind("Hunt", "CooldownMin", 60f, "Shortest wait between hunts, seconds.");
        CooldownMax = Config.Bind("Hunt", "CooldownMax", 180f, "Longest wait between hunts, seconds.");
        AloneRadius = Config.Bind("Hunt", "AloneRadius", 30f, "A player is alone when no other player is within this many metres.");
        AloneSeconds = Config.Bind("Hunt", "AloneSeconds", 20f, "How long a player must be alone before a hunt can start.");
        GroupRadius = Config.Bind("Hunt", "GroupRadius", 10f, "The hunter flees when another player is this close to its target.");
        SpawnZoneRadius = Config.Bind("Hunt", "SpawnZoneRadius", 40f, "Hunts never start on a player within this many metres of a session start position. 0 turns the limit off. Hunts started with HuntKey ignore it.");
        SpawnZoneIsSafe = Config.Bind("Hunt", "SpawnZoneIsSafe", true, "The hunter runs away when its target reaches the spawn zone. Hunts started with HuntKey ignore it.");
        SpawnMin = Config.Bind("Hunt", "SpawnMin", 22f, "Nearest the hunter appears to its target, metres.");
        SpawnMax = Config.Bind("Hunt", "SpawnMax", 34f, "Farthest the hunter appears from its target, metres.");
        CatchDistance = Config.Bind("Hunt", "CatchDistance", 1.6f, "The hunter catches a player this close, metres.");
        GiveUpDistance = Config.Bind("Hunt", "GiveUpDistance", 70f, "The hunter gives up when its target is this far away.");
        MaxHuntSeconds = Config.Bind("Hunt", "MaxHuntSeconds", 180f, "Longest a single hunt lasts.");
        FleeSeconds = Config.Bind("Hunt", "FleeSeconds", 20f, "Longest the hunter runs away before it vanishes anyway.");
        SprintDuty = Config.Bind("Hunt", "SprintDuty", 0.5f, "Share of the time the hunter sprints while hunting, 0..1. Lower is easier to outrun.");

        ScareProp = Config.Bind("Scare", "ScareProp", "flare", "Using a held item whose name contains this text scares the hunter away. Empty turns it off.");
        ScareRadius = Config.Bind("Scare", "ScareRadius", 50f, "The hunter is scared when the item is used within this many metres of it.");
        ScareCooldown = Config.Bind("Scare", "ScareCooldown", 300f, "Seconds before the next hunt after the hunter has been scared away.");
        LogProps = Config.Bind("Scare", "LogProps", false, "Log every use of a held item, to find item names.");

        Bell = Config.Bind("Effect", "Bell", true, "Show the silent bell effect around the hunter.");
        BellInner = Config.Bind("Effect", "BellInner", 8f, "Inside this distance the bell effect is at full strength.");
        BellOuter = Config.Bind("Effect", "BellOuter", 26f, "Outside this distance there is no bell effect.");
        BodyColor = Config.Bind("Effect", "BodyColor", "000000", "Colour of the hunter's body as RRGGBB. Empty leaves the game's own colours.");
        BellSound = Config.Bind("Effect", "BellSound", "EmitterLoop", "Which of the bell's sound loops follows the hunter: EmitterLoop, BaseLoop, OnLoop, BellRoomLoop, OrbSpotLoop. Empty = no sound.");
        HeadJitter = Config.Bind("Effect", "HeadJitter", 20f, "How far the hunter's head jitters each frame. 0 turns it off.");

        MoveXAction = Config.Bind("Input", "MoveXAction", 9, "Rewired action id: moveX.");
        MoveYAction = Config.Bind("Input", "MoveYAction", 8, "Rewired action id: moveY.");
        LookXAction = Config.Bind("Input", "LookXAction", 13, "Rewired action id: stickLookX.");
        SprintAction = Config.Bind("Input", "SprintAction", 15, "Rewired action id: sprint.");
        JumpAction = Config.Bind("Input", "JumpAction", 16, "Rewired action id: jump.");
        WaveLeftAction = Config.Bind("Input", "WaveLeftAction", 18, "Rewired action id: waveLeft.");
        WaveRightAction = Config.Bind("Input", "WaveRightAction", 19, "Rewired action id: waveRight.");
        RemoteArms = Config.Bind("Input", "RemoteArms", true, "Pose the hunter's arms the way another player's are posed, in the world, instead of as first-person arms on the host's screen.");
        LookGain = Config.Bind("Input", "LookGain", 1f / 45f, "Turn input per degree of heading error.");
        ChestHeight = Config.Bind("Input", "ChestHeight", 1.0f, "Height above a player's ground point used for line-of-sight checks.");

        var harmony = new Harmony(Guid);
        harmony.PatchAll(typeof(ContextPatches));
        harmony.PatchAll(typeof(InputPatches));
        harmony.PatchAll(typeof(SkipPatches));
        try { harmony.PatchAll(typeof(ScarePatch)); } catch (Exception e) { Log.LogWarning($"scare hook not installed: {e.Message}"); }

        ClassInjector.RegisterTypeInIl2Cpp<HunterBehaviour>();
        var host = new GameObject("BigScary.Hunter") { hideFlags = HideFlags.HideAndDontSave };
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<HunterBehaviour>();
        Log.LogInfo($"Loaded version {Version}.");
    }
}

/// <summary>Synthetic input for the hunter body, written by Brain each frame.</summary>
internal static class HunterState
{
    internal static IntPtr BodyPtr = IntPtr.Zero;   // PlayerCharacter pointer of the body this machine drives
    internal static bool InContext;                 // true while that body's own update methods run
    internal static float MoveX, MoveY, LookX, Jitter;
    internal static bool Sprint, WaveL, WaveR;
    internal static int SprintDownFrame = -10, JumpDownFrame = -10, WaveLDownFrame = -10, WaveRDownFrame = -10;
    internal static float JumpHeldUntil;
    internal static bool HeadLook;                  // true = hold the head at HeadAim instead
    internal static Vector2 HeadAim;

    internal static void Clear() { MoveX = MoveY = LookX = Jitter = 0f; Sprint = WaveL = WaveR = false; HeadLook = false; }
}

// All of a body's per-frame logic runs inside these three methods, so an input read made
// while one of them runs for the hunter body is the hunter's input.
[HarmonyPatch]
internal static class ContextPatches
{
    private static void Enter(PlayerCharacter pc) => HunterState.InContext = HunterState.BodyPtr != IntPtr.Zero && pc.Pointer == HunterState.BodyPtr;

    [HarmonyPatch(typeof(PlayerCharacter), nameof(PlayerCharacter.Update)), HarmonyPrefix] private static void UpdatePre(PlayerCharacter __instance) => Enter(__instance);
    [HarmonyPatch(typeof(PlayerCharacter), nameof(PlayerCharacter.Update)), HarmonyFinalizer] private static void UpdatePost() => HunterState.InContext = false;
    [HarmonyPatch(typeof(PlayerCharacter), nameof(PlayerCharacter.FixedUpdate)), HarmonyPrefix] private static void FixedPre(PlayerCharacter __instance) => Enter(__instance);
    [HarmonyPatch(typeof(PlayerCharacter), nameof(PlayerCharacter.FixedUpdate)), HarmonyFinalizer] private static void FixedPost() => HunterState.InContext = false;
    [HarmonyPatch(typeof(PlayerCharacter), nameof(PlayerCharacter.LateUpdate)), HarmonyPrefix] private static void LatePre(PlayerCharacter __instance) => Enter(__instance);
    [HarmonyPatch(typeof(PlayerCharacter), nameof(PlayerCharacter.LateUpdate)), HarmonyFinalizer] private static void LatePost() => HunterState.InContext = false;
}

[HarmonyPatch]
internal static class InputPatches
{
    private static bool Axis(int id, ref float result)
    {
        if (!HunterState.InContext) return true;
        result = id == Plugin.MoveXAction.Value ? HunterState.MoveX
               : id == Plugin.MoveYAction.Value ? HunterState.MoveY
               : id == Plugin.LookXAction.Value ? HunterState.LookX : 0f;
        return false;
    }

    private static bool Held(int id, ref bool result)
    {
        if (!HunterState.InContext) return true;
        result = (id == Plugin.SprintAction.Value && HunterState.Sprint)
              || (id == Plugin.WaveLeftAction.Value && HunterState.WaveL)
              || (id == Plugin.WaveRightAction.Value && HunterState.WaveR)
              || (id == Plugin.JumpAction.Value && Time.time < HunterState.JumpHeldUntil);
        return false;
    }

    private static bool Down(int id, ref bool result)
    {
        if (!HunterState.InContext) return true;
        var f = Time.frameCount;
        result = (id == Plugin.SprintAction.Value && f - HunterState.SprintDownFrame <= 1)
              || (id == Plugin.WaveLeftAction.Value && f - HunterState.WaveLDownFrame <= 1)
              || (id == Plugin.WaveRightAction.Value && f - HunterState.WaveRDownFrame <= 1)
              || (id == Plugin.JumpAction.Value && f - HunterState.JumpDownFrame <= 1);
        return false;
    }

    private static bool Never(ref bool result)
    {
        if (!HunterState.InContext) return true;
        result = false;
        return false;
    }

    [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetAxis), typeof(int)), HarmonyPrefix] private static bool GetAxis(int actionId, ref float __result) => Axis(actionId, ref __result);
    [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetAxisRaw), typeof(int)), HarmonyPrefix] private static bool GetAxisRaw(int actionId, ref float __result) => Axis(actionId, ref __result);
    [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetButton), typeof(int)), HarmonyPrefix] private static bool GetButton(int actionId, ref bool __result) => Held(actionId, ref __result);
    [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetButtonDown), typeof(int)), HarmonyPrefix] private static bool GetButtonDown(int actionId, ref bool __result) => Down(actionId, ref __result);
    [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetButtonUp), typeof(int)), HarmonyPrefix] private static bool GetButtonUp(ref bool __result) => Never(ref __result);
    [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetNegativeButton), typeof(int)), HarmonyPrefix] private static bool GetNegativeButton(ref bool __result) => Never(ref __result);
    [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetNegativeButtonDown), typeof(int)), HarmonyPrefix] private static bool GetNegativeButtonDown(ref bool __result) => Never(ref __result);
}

// Parts of a locally controlled body that drive the camera, HUD and screen effects. The
// hunter has no camera of its own, so these are skipped while its update runs.
[HarmonyPatch]
internal static class SkipPatches
{
    [HarmonyPatch(typeof(PlayerCameraMinder), nameof(PlayerCameraMinder.Update)), HarmonyPrefix] private static bool Camera() => !HunterState.InContext;
    [HarmonyPatch(typeof(PlayerSpeechless), nameof(PlayerSpeechless.Update)), HarmonyPrefix] private static bool Speechless() => !HunterState.InContext;
    [HarmonyPatch(typeof(PlayerCaster), nameof(PlayerCaster.LocalUpdate)), HarmonyPrefix] private static bool Caster() => !HunterState.InContext;
    [HarmonyPatch(typeof(PlayerDecisions), nameof(PlayerDecisions.Update)), HarmonyPrefix] private static bool Decisions() => !HunterState.InContext;

    // The hunter's arm switches are not the host's: keep them off the host's HUD.
    [HarmonyPatch(typeof(PlayerGestures), nameof(PlayerGestures.RefreshHud)), HarmonyPrefix]
    private static bool ArmHud(PlayerGestures __instance)
    {
        var pc = __instance.playerCharacter;
        return HunterState.BodyPtr == IntPtr.Zero || pc == null || pc.Pointer != HunterState.BodyPtr;
    }

    // A body this machine controls gets first-person arms, drawn in front of this machine's camera.
    // For the length of the arm update the hunter is passed off as someone else's body, so its arms
    // are posed in the world like any other player's.
    private static bool armsFlipped;

    [HarmonyPatch(typeof(PlayerArms), nameof(PlayerArms.LateUpdate)), HarmonyPrefix]
    private static void ArmsPre(PlayerArms __instance)
    {
        armsFlipped = false;
        if (HunterState.BodyPtr == IntPtr.Zero || !Plugin.RemoteArms.Value) return;
        var pc = __instance.playerCharacter;
        if (pc == null || pc.Pointer != HunterState.BodyPtr || !pc.netIdentity.isLocalPlayer) return;
        pc.netIdentity.isLocalPlayer = false;
        armsFlipped = true;
    }

    [HarmonyPatch(typeof(PlayerArms), nameof(PlayerArms.LateUpdate)), HarmonyFinalizer]
    private static void ArmsPost(PlayerArms __instance)
    {
        if (!armsFlipped) return;
        armsFlipped = false;
        var pc = __instance.playerCharacter;
        if (pc != null) pc.netIdentity.isLocalPlayer = true;
    }

    // A player in the giant's grip cannot wriggle out; the timer in ClientSide lets them go.
    [HarmonyPatch(typeof(PlayerActions), nameof(PlayerActions.ActionExitPose)), HarmonyPrefix]
    private static bool ExitPose(PlayerActions __instance)
    {
        if (!ClientSide.BlockExit) return true;
        var me = WorldManager.localPlayerCharacter;
        return me == null || __instance.playerCharacter == null || __instance.playerCharacter.Pointer != me.Pointer;
    }

    // The game works out the head direction from look input here. Overwriting it afterwards
    // with a new random direction every frame is the jitter; the game syncs it to everyone.
    [HarmonyPatch(typeof(PlayerHead), nameof(PlayerHead.SetHeadStateLocal)), HarmonyPostfix]
    private static void Jitter(PlayerHead __instance)
    {
        if (!HunterState.InContext) return;
        if (HunterState.HeadLook) { __instance.headState = HunterState.HeadAim; return; }
        if (HunterState.Jitter <= 0f) return;
        var a = HunterState.Jitter;
        __instance.headState = new Vector2(UnityEngine.Random.Range(-a, a), UnityEngine.Random.Range(-a, a));
    }
}

// Every switch press in the game, including the one a held item fires when used, passes
// through here on the host with the player and item involved.
[HarmonyPatch]
internal static class ScarePatch
{
    private static string lastLogged = "";
    private static float lastLoggedAt;

    [HarmonyPatch(typeof(TrackedPeckState), nameof(TrackedPeckState.DoPeck)), HarmonyPostfix]
    private static void DoPeck(TrackedPeckState __instance, PeckContext peckContext)
    {
        try
        {
            if (!Mirror.NetworkServer.active || peckContext == null) return;
            var prop = peckContext.GetProp();
            if (prop == null) return;
            var player = peckContext.GetPlayerCharacter();
            var names = prop.name + " | " + __instance.name + " | " + __instance.label;
            if (Plugin.LogProps.Value && (names != lastLogged || Time.time - lastLoggedAt > 1f))
            {
                lastLogged = names; lastLoggedAt = Time.time;
                Plugin.Info($"Item event: item='{prop.name}' switch='{__instance.name}' label='{__instance.label}' state={peckContext.state} player={(player == null ? "-" : player.name)}");
            }
            var want = Plugin.ScareProp.Value;
            if (player == null || string.IsNullOrWhiteSpace(want)) return;
            if (names.IndexOf(want.Trim(), StringComparison.OrdinalIgnoreCase) >= 0) Brain.Scare(player);
        }
        catch (Exception e) { Plugin.Trace.LogWarning($"scare hook failed: {e.Message}"); }
    }
}

public class HunterBehaviour : MonoBehaviour
{
    public HunterBehaviour(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        try { Brain.Tick(); } catch (Exception e) { Plugin.Trace.LogError($"brain failed: {e}"); Brain.Reset(); }
        try { ClientSide.Tick(); } catch (Exception e) { Plugin.Trace.LogError($"client side failed: {e}"); }
        try { Calls.Tick(); } catch (Exception e) { Plugin.Trace.LogWarning($"calls failed: {e.Message}"); }
        try { Echo.Tick(); } catch (Exception e) { Plugin.Trace.LogError($"echo failed: {e}"); Echo.Abort(); }
    }
}
