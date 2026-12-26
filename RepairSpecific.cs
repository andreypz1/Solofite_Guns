using Construction;
using HarmonyLib;
using RedLoader;
using TheForest.Utils;
using UnityEngine;

namespace SolafiteGuns;

// 2x ремонта: удваиваем alpha-аргумент ApplyRepair у конкретных override'ов,
// только если структура в радиусе удара игрока (отсекает ремонт NPC вдали).
public static class RepairBoost
{
    private const float MaxDist = 3f;

    private static bool Active(Structure s)
    {
        if (BoltNetwork.isClient) return false;
        if (!PlatedWeapons.IsToolPlated(PlatedWeapons.Repair)) return false;
        var lp = LocalPlayer.Transform;
        if (lp == null || s == null) return false;
        return (lp.position - s.transform.position).sqrMagnitude <= MaxDist * MaxDist;
    }

    public static void Double(Structure s, ref float amount)
    {
        if (!Active(s)) return;
        amount = Mathf.Min(1f, amount * 2f);
        RLog.Msg($"[RepairBoost] ApplyRepair amount x2 -> {amount:0.###} on '{s.name}'");
    }
}

[HarmonyPatch(typeof(WallStructure), "ApplyRepair")]
internal static class RepairWallDouble
{
    private static void Prefix(WallStructure __instance, ref float __0) => RepairBoost.Double(__instance, ref __0);
}

[HarmonyPatch(typeof(FloorStructure), "ApplyRepair")]
internal static class RepairFloorDouble
{
    private static void Prefix(FloorStructure __instance, ref float __0) => RepairBoost.Double(__instance, ref __0);
}

[HarmonyPatch(typeof(BeamStructure), "ApplyRepair")]
internal static class RepairBeamDouble
{
    private static void Prefix(BeamStructure __instance, ref float __0) => RepairBoost.Double(__instance, ref __0);
}