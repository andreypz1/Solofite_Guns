using HarmonyLib;
using Sons.Gameplay;
using Sons.Inventory;

namespace SolafiteGuns;

// Префаб пикапа унаследован от 392, а instance — 9392. Приводим поле к реальному
// предмету в момент, когда он становится известен, чтобы ваниль считала вместимость
// по 9392 и сама применяла своё поведение при переполнении.
[HarmonyPatch(typeof(PickUp), "SetItemInstance")]
internal static class UpgradedStickPickupIdSync
{
    private static void Postfix(PickUp __instance, ItemInstance __0)
    {
        if (__instance == null || __0 == null) return;
        if (__0._itemID != StickSpecific.Id) return;
        if (__instance._itemId == StickSpecific.Id) return;
        __instance._itemId = StickSpecific.Id;
        LogOnChange.Log("StickPickupId", "synced");
    }
}