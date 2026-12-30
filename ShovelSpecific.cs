using HarmonyLib;
using RedLoader;
using Sons;
using UnityEngine;

namespace SolafiteGuns;

// Копание лопатой 2×: второй вызов CreateTerrainDigHole в той же точке за удар.
// _inExtra обязателен: наш собственный вызов повторно входит в этот же postfix.
[HarmonyPatch(typeof(ShovelAnimController), "CreateTerrainDigHole")]
internal static class ShovelDigBoost
{
    private static bool _inExtra;

    private static void Postfix(ShovelAnimController __instance, GameObject __0, ref Vector3 __1, ref Quaternion __2)
    {
        if (_inExtra) return;
        if (__instance == null || !__instance.IsLocalPlayer()) return;
        if (BoltNetwork.isClient) return;
        if (!PlatedWeapons.IsToolPlated(PlatedWeapons.Shovel)) return;

        _inExtra = true;
        try
        {
            Vector3 pos; Quaternion rot;
            __instance.CreateTerrainDigHole(__0, out pos, out rot);
        }
        catch (System.Exception e) { RLog.Warning("[ShovelBoost] extra hole failed: " + e.Message); }
        finally { _inExtra = false; }
    }
}