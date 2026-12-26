using HarmonyLib;
using RedLoader;
using Sons;
using UnityEngine;

namespace SolafiteGuns;

// ---------------------------------------------------------------------------------------------
// Shovel dig boost 1.5x, step 1: probe only. One log line per dig swing of the LOCAL player, so we
// can see the dig cycle for graves / coffins / tilling / free ground before touching any progress
// counter. Every patched member and every accessed property is from SolafiteDump_TypeDetails.txt:
// TryDig CC=1, CreateTerrainDigHole CC=1, FinalizeDig CC=4; IsDigging / _currentDigIndex /
// _terrainHoleCount / IsLocalPlayer are members of ShovelAnimController / HeldControllerBase.
// The boost patches land only after the probe log and the second F6 dump (CallerCount of the
// dig-count consumers) confirm their targets.
// ---------------------------------------------------------------------------------------------
internal static class ShovelProbe
{
    public static string State(ShovelAnimController c) =>
        $"isDigging={c.IsDigging} digIndex={c._currentDigIndex} holes={c._terrainHoleCount} " +
        $"plated={PlatedWeapons.IsToolPlated(PlatedWeapons.Shovel)}";
}

[HarmonyPatch(typeof(ShovelAnimController), "TryDig")]
internal static class ShovelTryDigProbe
{
    private static void Postfix(ShovelAnimController __instance)
    {
        if (__instance == null || !__instance.IsLocalPlayer()) return;
        RLog.Msg("[ShovelProbe] TryDig " + ShovelProbe.State(__instance));
    }
}

[HarmonyPatch(typeof(ShovelAnimController), "CreateTerrainDigHole")]
internal static class ShovelHoleProbe
{
    private static void Postfix(ShovelAnimController __instance, GameObject __0, ref Vector3 __1, ref Quaternion __2)
    {
        if (__instance == null || !__instance.IsLocalPlayer()) return;
        RLog.Msg($"[ShovelProbe] TerrainDigHole at ({__1.x:0.##}, {__1.y:0.##}, {__1.z:0.##}) " +
                 $"projector={(__0 != null ? __0.name : "null")} {ShovelProbe.State(__instance)}");
    }
}

[HarmonyPatch(typeof(ShovelAnimController), "FinalizeDig")]
internal static class ShovelFinalizeProbe
{
    private static void Postfix(ShovelAnimController __instance)
    {
        if (__instance == null || !__instance.IsLocalPlayer()) return;
        RLog.Msg("[ShovelProbe] FinalizeDig " + ShovelProbe.State(__instance));
    }
}
[HarmonyPatch(typeof(ShovelAnimController), "CreateTerrainDigHole")]
internal static class ShovelDigBoost
{
    private static bool _inExtra;
    private static bool _aliveLogged;
    private static void Postfix(ShovelAnimController __instance, GameObject __0, ref Vector3 __1, ref Quaternion __2)
    {
        if (!_aliveLogged) { _aliveLogged = true; RLog.Msg("[ShovelBoost] postfix alive"); }
        if (_inExtra) return;                                       // наш собственный вызов — не удваиваем снова
        if (__instance == null || !__instance.IsLocalPlayer()) return;
        if (BoltNetwork.isClient) return;                           // МП отложен
        if (!PlatedWeapons.IsToolPlated(PlatedWeapons.Shovel)) return;
        _inExtra = true;
        try
        {
            Vector3 pos; Quaternion rot;
            __instance.CreateTerrainDigHole(__0, out pos, out rot); // вторая яма в той же точке = 2× грунта за удар
            RLog.Msg("[ShovelBoost] extra hole (2x)");
        }
        catch (System.Exception e) { RLog.Warning("[ShovelBoost] extra hole failed: " + e.Message); }
        finally { _inExtra = false; }
    }
}