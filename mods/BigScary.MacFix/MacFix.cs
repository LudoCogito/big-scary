using System;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using BepInEx.Preloader.Core.Patching;
using HarmonyLib;

namespace BigScary.MacFix;

/// <summary>
/// Preloader patcher (goes in BepInEx/patchers). On macOS, .NET's Process.Modules lists only
/// the main executable, so Il2CppInterop cannot find GameAssembly.dylib and class injection
/// fails with "Sequence contains no matching element". This adds the missing entry, built
/// from dyld's own image list.
/// </summary>
[PatcherPluginInfo("com.bigscary.macfix", "Big Scary macOS module fix", "0.1.0")]
public class MacFix : BasePatcher
{
    private const string ModuleName = "GameAssembly.dylib";
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static ManualLogSource log;
    private static ProcessModule gameAssembly;

    [DllImport("libSystem.dylib")] private static extern uint _dyld_image_count();
    [DllImport("libSystem.dylib")] private static extern IntPtr _dyld_get_image_name(uint index);
    [DllImport("libSystem.dylib")] private static extern IntPtr _dyld_get_image_header(uint index);

    public override void Initialize()
    {
        log = Log;
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) return;
        try
        {
            gameAssembly = BuildModule();
            if (gameAssembly == null) { log.LogError($"{ModuleName} is not loaded; nothing patched."); return; }

            var harmony = new Harmony("com.bigscary.macfix");
            var postfix = new HarmonyMethod(typeof(MacFix).GetMethod(nameof(AddGameAssembly), All));
            var patched = 0;
            // The property getter is small enough to be inlined, so also patch what it calls.
            var getter = typeof(Process).GetProperty(nameof(Process.Modules))?.GetGetMethod();
            if (getter != null) { harmony.Patch(getter, postfix: postfix); patched++; }
            var manager = typeof(Process).Assembly.GetType("System.Diagnostics.ProcessManager");
            foreach (var m in manager?.GetMethods(All) ?? Array.Empty<MethodInfo>())
                if (m.Name == "GetModules" && m.ReturnType == typeof(ProcessModuleCollection)) { harmony.Patch(m, postfix: postfix); patched++; }

            var check = false;
            foreach (ProcessModule m in Process.GetCurrentProcess().Modules) check |= m.ModuleName == ModuleName;
            log.LogInfo($"Patched {patched} method(s); {ModuleName} base=0x{gameAssembly.BaseAddress.ToInt64():X} size=0x{gameAssembly.ModuleMemorySize:X}; visible in Process.Modules: {check}");
        }
        catch (Exception e) { log.LogError($"macOS module fix failed: {e}"); }
    }

    private static void AddGameAssembly(ProcessModuleCollection __result)
    {
        if (__result == null || gameAssembly == null) return;
        foreach (ProcessModule m in __result) if (m.ModuleName == ModuleName) return;
        var inner = (ArrayList) typeof(ReadOnlyCollectionBase).GetProperty("InnerList", All).GetValue(__result);
        inner.Add(gameAssembly);
    }

    private static ProcessModule BuildModule()
    {
        for (uint i = 0, n = _dyld_image_count(); i < n; i++)
        {
            var path = Marshal.PtrToStringUTF8(_dyld_get_image_name(i));
            if (path == null || !path.EndsWith("/" + ModuleName, StringComparison.Ordinal)) continue;
            var header = _dyld_get_image_header(i);
            var module = Create(path);
            Set(module, "BaseAddress", header);
            Set(module, "EntryPointAddress", IntPtr.Zero);
            Set(module, "ModuleMemorySize", checked((int) ImageSize(header)));
            return module;
        }
        return null;
    }

    // Span of all mapped segments of a 64-bit Mach-O image, from its load commands.
    private static long ImageSize(IntPtr header)
    {
        const uint LcSegment64 = 0x19;
        var ncmds = Marshal.ReadInt32(header, 16);
        var cmd = header + 32;
        long lo = long.MaxValue, hi = 0;
        for (var i = 0; i < ncmds; i++)
        {
            var type = (uint) Marshal.ReadInt32(cmd, 0);
            var size = Marshal.ReadInt32(cmd, 4);
            if (type == LcSegment64)
            {
                var name = Marshal.PtrToStringAnsi(cmd + 8, 16).TrimEnd('\0');
                long vmaddr = Marshal.ReadInt64(cmd, 24), vmsize = Marshal.ReadInt64(cmd, 32);
                if (name != "__PAGEZERO" && vmsize > 0) { lo = Math.Min(lo, vmaddr); hi = Math.Max(hi, vmaddr + vmsize); }
            }
            cmd += size;
        }
        return hi - lo;
    }

    private static ProcessModule Create(string path)
    {
        var t = typeof(ProcessModule);
        var name = System.IO.Path.GetFileName(path);
        var two = t.GetConstructor(All, null, new[] { typeof(string), typeof(string) }, null);
        if (two != null) return (ProcessModule) two.Invoke(new object[] { path, name });
        var module = (ProcessModule) t.GetConstructor(All, null, Type.EmptyTypes, null).Invoke(null);
        Set(module, "FileName", path);
        Set(module, "ModuleName", name);
        return module;
    }

    private static void Set(ProcessModule module, string property, object value)
    {
        var t = typeof(ProcessModule);
        var setter = t.GetProperty(property, All)?.GetSetMethod(true);
        if (setter != null) { setter.Invoke(module, new[] { value }); return; }
        var field = t.GetField($"<{property}>k__BackingField", All) ?? t.GetField("_" + char.ToLowerInvariant(property[0]) + property.Substring(1), All);
        if (field == null) throw new MissingMemberException(t.FullName, property);
        field.SetValue(module, value);
    }
}
