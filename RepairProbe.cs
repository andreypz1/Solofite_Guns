using Construction;
using HarmonyLib;
using RedLoader;
using Sons;
using UnityEngine;

namespace SolafiteGuns;

// Проба ремонта. БЕЗ патча на базовый Structure.ApplyRepair:
// его нативный указатель — общий танк, детур перехватывал чужие вызовы на титуле.
[HarmonyPatch(typeof(StructureDestructionManager), "TryRepair")]
internal static class RepairTryRepairProbe
{
    private static void Postfix(Structure __0, ref bool __1, bool __result)
    {
        if (!__result) return; // кадровый скан не логируем
        RLog.Msg($"[RepairProbe] TryRepair APPLIED structure={(__0 != null ? __0.name : "null")} out={__1} platedRepair={PlatedWeapons.IsToolPlated(PlatedWeapons.Repair)}");
    }
}

[HarmonyPatch(typeof(PlayerSfx), "PlayBuildingRepair")]
internal static class RepairSfxProbe
{
    private static void Prefix(GameObject __0) =>
        RLog.Msg($"[RepairProbe] PlayBuildingRepair on '{(__0 != null ? __0.name : "null")}'");
}

[HarmonyPatch(typeof(RockStructureUtils), "Repair")]
internal static class RepairRockProbe
{
    private static void Prefix(IRockStructure __0, float __1) =>
        RLog.Msg($"[RepairProbe] RockStructureUtils.Repair amount={__1} on '{(__0 != null ? __0.ToString() : "null")}'");
}
[HarmonyPatch(typeof(WallStructure), "ApplyRepair")]
internal static class RepairApplyWallProbe
{
    private static void Prefix(WallStructure __instance, float __0) =>
        RLog.Msg($"[RepairProbe] WallStructure.ApplyRepair amount={__0} on '{(__instance != null ? __instance.name : "null")}'");
}

[HarmonyPatch(typeof(FloorStructure), "ApplyRepair")]
internal static class RepairApplyFloorProbe
{
    private static void Prefix(FloorStructure __instance, float __0) =>
        RLog.Msg($"[RepairProbe] FloorStructure.ApplyRepair amount={__0} on '{(__instance != null ? __instance.name : "null")}'");
}

[HarmonyPatch(typeof(BeamStructure), "ApplyRepair")]
internal static class RepairApplyBeamProbe
{
    private static void Prefix(BeamStructure __instance, float __0) =>
        RLog.Msg($"[RepairProbe] BeamStructure.ApplyRepair amount={__0} on '{(__instance != null ? __instance.name : "null")}'");
}