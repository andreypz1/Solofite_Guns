using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Inventory;
using TheForest.Items.Inventory;
using UnityEngine;

namespace SolafiteGuns;

// Золото палки через MaterialPropertyBlock: не трогает материалы (нет инстансинга,
// не ломает ссылки игры) и переживает подмену материала при наведении курсора.
internal static class StickGold
{
    private static readonly List<GameObject> Roots = new();
    private static readonly Dictionary<System.IntPtr, Renderer[]> Cached = new();
    private static readonly Dictionary<System.IntPtr, float> RescanAt = new();
    private static MaterialPropertyBlock _block;
    private static InWorldLayoutItemGroup _slotGroup;

    internal static bool PlatedInMachine;
    internal static float PlatedTakeoutAt = -100f;
    internal static bool SwapPending;
    internal static bool Swapping;
    internal static int SwapBaseline;
    internal static float SwapPendingAt;

    private static readonly int GoldId = Shader.PropertyToID("_GoldAmount");
    private static readonly int AlbedoId = Shader.PropertyToID("_GoldAlbedo");
    private static readonly int SmoothId = Shader.PropertyToID("_GoldSmoothness");
    private static readonly int MetalId = Shader.PropertyToID("_GoldMetallness");
    private static readonly int MaskId = Shader.PropertyToID("_GoldRevealMask");

    internal static void Track(GameObject root)
    {
        if (root == null) return;
        var ptr = root.Pointer;
        for (int i = Roots.Count - 1; i >= 0; i--)
        {
            if (Roots[i] == null)
            {
                Cached.Remove(Roots[i].Pointer); RescanAt.Remove(Roots[i].Pointer);
                Roots.RemoveAt(i); continue;
            }
            if (Roots[i].Pointer == ptr) return;
        }
        Roots.Add(root);
    }

    internal static void TrackSlot(InWorldLayoutItemGroup g) { if (g != null) _slotGroup = g; }

    internal static bool SlotEmpty()
    {
        return _slotGroup != null && _slotGroup.GetCurrentCount() == 0;
    }

    // Каждый кадр: при наведении игра сбрасывает золото постоянно, редкий поллинг не успевает.
    internal static void Poll()
    {
        TrySwap();
        for (int i = Roots.Count - 1; i >= 0; i--)
        {
            var g = Roots[i];
            if (g == null) { Roots.RemoveAt(i); continue; }
            EnsureGold(g);
        }

        if (_slotGroup == null || !PlatedInMachine) return;
        foreach (var t in _slotGroup.GetComponentsInChildren<Transform>(true))
            if (t != null && t.name == "Stick(Clone)") { EnsureGold(t.gameObject); break; }
    }

    private static void EnsureGold(GameObject root)
    {
        var ptr = root.Pointer;
        if (!Cached.TryGetValue(ptr, out var rs) || rs == null || rs.Length == 0 ||
            !RescanAt.TryGetValue(ptr, out var at) || Time.unscaledTime >= at)
        {
            rs = root.GetComponentsInChildren<Renderer>(true);
            Cached[ptr] = rs;
            RescanAt[ptr] = Time.unscaledTime + 1f;
        }
        if (rs == null) return;

        if (_block == null) _block = new MaterialPropertyBlock();
        foreach (var r in rs)
        {
            if (r == null) continue;
            bool hasGold = false;
            foreach (var m in r.sharedMaterials)
                if (m != null && m.HasProperty("_GoldAmount")) { hasGold = true; break; }
            if (!hasGold) continue;

            r.GetPropertyBlock(_block);
            if (_block.GetFloat(GoldId) > 0.5f) continue;
            _block.SetFloat(GoldId, 1f);
            _block.SetColor(AlbedoId, new Color(0.821f, 0.701f, 0.430f, 0f));
            _block.SetFloat(SmoothId, 0.81f);
            _block.SetFloat(MetalId, 0.958f);
            _block.SetTexture(MaskId, Texture2D.whiteTexture);
            r.SetPropertyBlock(_block);
            LogOnChange.Log($"StickGold {root.name}/{r.name}", "gold via property block");
        }
    }
    // Добавление предмета асинхронное: сразу после AddItem счётчик ещё старый.
    // Ждём, пока палка реально осядет, и только тогда меняем её на клон.
    private static void TrySwap()
    {
        if (!SwapPending || Swapping) return;
        var inv = TheForest.Utils.LocalPlayer.Inventory;
        if (inv == null) return;

        int now = inv.AmountOf(StickSpecific.BaseId);
        if (now > SwapBaseline)
        {
            Swapping = true;
            try
            {
                inv.RemoveItem(StickSpecific.BaseId, 1);
                inv.AddItem(StickSpecific.Id, 1, true, false, null);
                PlatedInMachine = false;
                PlatedTakeoutAt = -100f;
                RLog.Msg($"[Stick] swapped 392 -> 9392; now392={inv.AmountOf(StickSpecific.BaseId)} " +
                         $"now9392={inv.AmountOf(StickSpecific.Id)}");
            }
            catch (System.Exception e) { RLog.Error("[Stick] swap: " + e); }
            finally { Swapping = false; SwapPending = false; }
            return;
        }

        if (Time.unscaledTime - SwapPendingAt > 2f)
        {
            SwapPending = false;
            RLog.Msg("[Stick] swap timeout — stick never landed");
        }
    }

    internal static void ResetWorld()
    {
        Roots.Clear(); Cached.Clear(); RescanAt.Clear();
        _slotGroup = null; PlatedInMachine = false; PlatedTakeoutAt = -100f;
        SwapPending = false; Swapping = false;
    }
}

// Force-plating ДО базового Refresh.
[HarmonyPatch(typeof(ItemPlatingItemInstanceModule), "Refresh")]
internal static class StickForcePlatedPrefix
{
    private static void Prefix(ItemPlatingItemInstanceModule __instance, ItemInstance __0)
    {
        if (__0 == null || __0._itemID != StickSpecific.Id) return;
        if (__instance != null && !__instance.IsPlated) __instance.SetIsPlated(true);
    }
}

[HarmonyPatch(typeof(ItemPlatingItemInstanceModule), "Refresh")]
internal static class StickGoldTrackPatch
{
    private static void Postfix(ItemInstance __0, GameObject __1)
    {
        if (__0 == null || __1 == null || __0._itemID != StickSpecific.Id) return;
        StickGold.Track(__1);
    }
}

[HarmonyPatch(typeof(ItemStorageHookPoint), "CreateLayoutGroupForItem")]
internal static class StickSlotTrackPatch
{
    private static void Postfix(int __0, InWorldLayoutItemGroup __result)
    {
        if (__result != null && __0 == StickSpecific.BaseId) StickGold.TrackSlot(__result);
    }
}

// Флаг «достали палку из станка». Без проверки модуля: у стаковой палки modules=0.
[HarmonyPatch(typeof(InWorldLayoutItemGroup), "RemoveItem", new[] { typeof(bool) })]
internal static class StickTakeoutFlagPatch
{
    private static void Prefix(InWorldLayoutItemGroup __instance)
    {
        if (__instance == null || __instance._itemId != StickSpecific.BaseId) return;
        if (!StickGold.PlatedInMachine) return;
        StickGold.PlatedTakeoutAt = Time.unscaledTime;
        RLog.Msg("[Stick] takeout from plater flagged");
    }
}

// Конверсия: аргументы AddItem НЕ трогаем (подмена id/экземпляра ломала передачу
// предмета и сбрасывала покрытие у другого оружия). Даём игре добавить палку,
// затем меняем одну 392 на одну 9392. Защита от реентерабельности обязательна.
[HarmonyPatch]
internal static class StickConvertOnAddPatch
{

    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(PlayerInventory)))
        {
            if (m.Name != "AddItem") continue;
            var ps = m.GetParameters();
            if (ps.Length == 0 || ps[0].ParameterType != typeof(int)) continue;
            yield return m;
        }
    }

    private static void Prefix(object[] __args)
    {
        if (StickGold.Swapping) return;
        if (__args == null || __args.Length == 0) return;
        if (!(__args[0] is int id) || id != StickSpecific.BaseId) return;

        var inv = TheForest.Utils.LocalPlayer.Inventory;
        if (inv == null) return;

        // Только «достали покрытую палку из станка». Путь по экземпляру убран:
        // покрытый 392 может просто перекладываться (стеллаж ↔ инвентарь),
        // и тогда свап ложно взводился на следующую чужую палку.
        if (!StickGold.PlatedInMachine) return;
        if (!StickGold.SlotEmpty() && Time.unscaledTime - StickGold.PlatedTakeoutAt > 2f) return;

        StickGold.SwapBaseline = inv.AmountOf(StickSpecific.BaseId);
        StickGold.SwapPendingAt = Time.unscaledTime;
        StickGold.SwapPending = true;
        RLog.Msg($"[Stick] takeout detected baseline={StickGold.SwapBaseline}");
    }

}