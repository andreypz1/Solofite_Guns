using HarmonyLib;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using TheForest.Utils;

namespace SolafiteGuns;

// Предел носимого 9392 выбран: ванильный Collect уничтожил бы пикап, не добавив предмет.
// ClearOut(true) — ванильная функция «убрать пикап, выбросив копию». Guard по _isCollected:
// игра продолжает звать Collect на том же пикапе, без guard'а каждая попытка плодит копию.
[HarmonyPatch(typeof(PickUp), "Collect")]
internal static class UpgradedStickPickupGate
{
    // Префаб пикапа унаследован от 392, настоящий предмет lives в ItemInstance.
    private static int ResolveId(PickUp p)
    {
        var inst = p.GetItemInstance(false);
        if (inst != null) return inst._itemID;
        var data = p.GetItemData();
        return data != null ? data._id : -1;
    }

    private static bool Prefix(PickUp __instance)
    {
        if (__instance == null || ResolveId(__instance) != StickSpecific.Id) return true;

        var inv = LocalPlayer.Inventory;
        if (inv == null) return true;

        var data = ItemDatabaseManager.ItemById(StickSpecific.Id);
        int max = data != null ? data._maxAmount : 0;
        if (max <= 0 || inv.AmountOf(StickSpecific.Id) < max) return true;

        if (__instance._isCollected) return false;   // повтор на том же пикапе — не плодим
        __instance.ClearOut(true);                   // ванильный выброс + удаление оригинала
        return false;
    }
}