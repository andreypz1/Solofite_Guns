using System.Collections.Generic;
using HarmonyLib;
using Sons.Gameplay;
using Sons.Inventory;
using UnityEngine;

namespace SolafiteGuns;

// Игра иногда гасит фактор покрытия у реально покрытого предмета (катана гаснет
// через несколько секунд, передостановка чинит). Не даём опускать фактор ниже 1.
internal static class GoldGuard
{
    private static readonly Dictionary<System.IntPtr, ItemInstance> Bound = new();

    internal static void Bind(ItemPlatingRendererUpdater upd, ItemInstance item)
    {
        if (upd == null || item == null) return;
        Bound[upd.Pointer] = item;
    }

    internal static bool IsPlated(System.IntPtr updPtr)
    {
        if (!Bound.TryGetValue(updPtr, out var item) || item == null) return false;
        if (item._modules == null) return false;
        foreach (var m in item._modules)
        {
            var p = m != null ? m.TryCast<ItemPlatingItemInstanceModule>() : null;
            if (p != null && p.IsPlated) return true;
        }
        return false;
    }

    internal static void ResetWorld() { Bound.Clear(); }
}

// Привязываем апдейтер к предмету на КАЖДОМ refresh, без фильтра по дефу —
// иначе ванильная катана (Get(367)==null) никогда не попадёт в карту.
[HarmonyPatch(typeof(ItemPlatingItemInstanceModule), "Refresh")]
internal static class GoldGuardBindPatch
{
    private static void Postfix(ItemInstance __0, GameObject __1)
    {
        if (__0 == null || __1 == null) return;
        foreach (var u in __1.GetComponentsInChildren<ItemPlatingRendererUpdater>(true))
            GoldGuard.Bind(u, __0);
    }
}

[HarmonyPatch(typeof(ItemPlatingRendererUpdater), "SetPlatingFactor")]
internal static class GoldGuardFactorPatch
{
    private static void Prefix(ItemPlatingRendererUpdater __instance, ref float __0)
    {
        if (__0 >= 1f) return;
        if (GoldGuard.IsPlated(__instance.Pointer)) __0 = 1f;
    }
}