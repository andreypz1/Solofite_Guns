using HarmonyLib;
using Sons.Gameplay;
using Sons.Inventory;

namespace SolafiteGuns;

// Повторный запуск покрытия на уже покрытом оружии. Ваниль это разрешает:
// сгорает 6 солафита и приходит лишняя волна мутантов. Отдаём True сами.
// Действует только на наши 6 дефов; ванильные оружия не трогаем.
[HarmonyPatch(typeof(ItemPlatingStructure), "PlacedItemIsPlated")]
internal static class AlreadyPlatedPatch
{
    private static bool Prefix(ItemPlatingStructure __instance, ref bool __result)
    {
        var hook = __instance._itemStorageHookPoint;
        var cur = hook != null ? hook._layoutItemGroup : null;
        if (cur == null) return true;

        var def = PlatedWeapons.Get(cur._itemId);
        if (def == null) return true;   // не наше оружие — решает ваниль

        // 9392 покрыт по факту существования — повторно покрывать нельзя никогда.
        if (cur._itemId == StickSpecific.Id)
        {
            LogOnChange.Log($"PlatedQuery {cur._itemId}", "True");
            __result = true;
            return false;
        }

        // 392 в станке: стаковый, модуль на экземпляре не живёт — решаем по флагу.
        if (cur._itemId == StickSpecific.BaseId)
        {
            bool armed = StickGold.PlatedInMachine &&
                         (__instance.transform.position - StickSpecific.PlatedPlaterPos).sqrMagnitude <= 1f;
            LogOnChange.Log($"PlatedQuery {cur._itemId}", armed ? "True" : "False");
            if (!armed) return true;
            __result = true;
            return false;
        }

        // Дубинка/нож/лопата/ремонт: читаем модуль с экземпляра в слоте.
        if (cur.GetCurrentCount() <= 0) return true;
        var storage = cur._storage;
        var mgr = storage != null ? storage.ItemInstanceManager : null;
        if (mgr == null) return true;

        var items = mgr.GetAllItemsOfType(cur._itemId);
        bool plated = false;
        if (items != null)
            for (int i = 0; i < items.Count; i++)
                if (StickSpecific.IsPlated(items[i])) { plated = true; break; }

        LogOnChange.Log($"PlatedQuery {cur._itemId}", plated ? "True" : "False");
        if (!plated) return true;
        __result = true;
        return false;
    }
}