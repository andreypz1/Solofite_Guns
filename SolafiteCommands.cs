using System;
using System.Reflection;
using RedLoader;
using SonsSdk;
using SonsSdk.Attributes;

namespace SolafiteGuns;

// Все дампы как консольные команды. Регистрируется ЯВНО из OnGameStart:
// SDK сам сканирует только класс мода, отдельные классы — нет.
public static class SolafiteCommands
{
    private const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static void Run(Type owner, string exact, string contains, string label)
    {
        try
        {
            var m = owner.GetMethod(exact, F);
            if (m == null)
                foreach (var c in owner.GetMethods(F))
                    if (c.Name.IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0) { m = c; break; }
            if (m == null) { RLog.Warning($"[Cmd] {label}: handler not found on {owner.Name}"); return; }
            var ps = m.GetParameters();
            object[] argv = ps.Length == 0 ? null : new object[ps.Length];
            if (argv != null)
                for (int i = 0; i < ps.Length; i++)
                    argv[i] = ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
            m.Invoke(null, argv);
        }
        catch (Exception e) { RLog.Error($"[Cmd] {label}: {e.InnerException ?? e}"); }
    }

    [DebugCommand("sfheld")]    public static void Held(string a)    => Run(typeof(SolafiteDebug), "DumpHeld", "DumpHeld", "sfheld");
    [DebugCommand("sfcomps")]   public static void Comps(string a)   => Run(typeof(SolafiteDebug), "DumpHeldComponents", "HeldComponents", "sfcomps");
    [DebugCommand("sfmats")]    public static void Mats(string a)    => Run(typeof(SolafiteDebug), "DumpMaterials", "Materials", "sfmats");
    [DebugCommand("sfgold")]    public static void Gold(string a)    => Run(typeof(SolafiteDebug), "DumpGoldTest", "Gold", "sfgold");
    [DebugCommand("sftypes")]   public static void Types(string a)   => Run(typeof(SolafiteDebug), "DumpTypes", "DumpTypes", "sftypes");
    [DebugCommand("sftype")]    public static void TypeDet(string a) => Run(typeof(SolafiteDebug), "DumpTypeDetails", "TypeDetails", "sftype");
    [DebugCommand("sfplater")]  public static void Plater(string a)  => Run(typeof(SolafiteDebug), "DumpPlater", "Plater", "sfplater");
    [DebugCommand("sfrender")]  public static void Render(string a)  => Run(typeof(SolafiteDebug), "DumpRenderables", "Renderables", "sfrender");
    [DebugCommand("sfitems")]   public static void Items(string a)   => Run(typeof(SolafiteDebug), "DumpItems", "Items", "sfitems");
    [DebugCommand("sfmethods")] public static void Methods(string a) => Run(typeof(SolafiteDebug), "DumpMethods", "Methods", "sfmethods");
    [DebugCommand("sfshovel")]  public static void Shovel(string a)  => Run(typeof(SolafiteDebug), "DumpShovelVisuals", "ShovelVisuals", "sfshovel");
    [DebugCommand("sfracks")]   public static void Racks(string a)   => Run(typeof(RackDump), "Dump", "Dump", "sfracks");
    [DebugCommand("sfrack")]    public static void Rack(string a)    => Run(typeof(RackDump), "DumpWeaponRack", "WeaponRack", "sfrack");
    [DebugCommand("sfcorpse")]  public static void Corpse(string a)  => Run(typeof(RackDump), "DumpCorpseAndSkin", "Corpse", "sfcorpse");
    [DebugCommand("sfcapture")] public static void Capture(string a) => Run(typeof(SpawnTools), "CaptureSpawnPoint", "Capture", "sfcapture");
    [DebugCommand("sfstickmat")]     public static void StickMat(string a)  => Run(typeof(StickProbe), "Mat", "Mat", "sfstickmat");
    [DebugCommand("sfstickprefabs")] public static void StickPref(string a) => Run(typeof(StickProbe), "Prefabs", "Prefabs", "sfstickprefabs");
    [DebugCommand("sfstickpos")] public static void StickPos(string a) => StickSpecific.CmdPos(a);
    [DebugCommand("sfstickrot")] public static void StickRot(string a) => StickSpecific.CmdRot(a);
    [DebugCommand("sfstickinfo")] public static void StickInfo(string a) => StickSpecific.CmdInfo(a);
    [DebugCommand("sfstickhand")] public static void StickHand(string a) => StickSpecific.CmdHand(a);
    [DebugCommand("sfstickpose")] public static void StickPose(string a) => StickSpecific.CmdPose(a);
    [DebugCommand("sftrace")] public static void Trace(string a) => Diag.CmdTrace(a);
}