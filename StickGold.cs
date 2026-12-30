using System.Collections.Generic;
using HarmonyLib;
using Sons.Gameplay;
using Sons.Inventory;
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

    // Кэш модели в слоте станка: не обходим иерархию каждый кадр.
    private static GameObject _slotModel;
    private static float _slotModelScanAt;

    // Взводится на время цикла покрытия, пока в слоте ещё 392. После конверсии снимается.
    internal static bool PlatedInMachine;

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

    // Зовётся из PlateItem-префикса и из конверсии: слот станка, а не любой слот с палкой.
    internal static void TrackSlot(InWorldLayoutItemGroup g)
    {
        if (g == null) return;
        _slotGroup = g;
        _slotModel = null;
        _slotModelScanAt = 0f;
    }


    internal static void Poll()
    {
        for (int i = Roots.Count - 1; i >= 0; i--)
        {
            var g = Roots[i];
            if (g == null)
            {
                Cached.Remove(Roots[i].Pointer); RescanAt.Remove(Roots[i].Pointer);
                Roots.RemoveAt(i);
                continue;
            }
            EnsureGold(g);
        }

        if (_slotGroup == null || !PlatedInMachine) { _slotModel = null; return; }
        if (_slotModel == null && Time.unscaledTime >= _slotModelScanAt)
        {
            _slotModelScanAt = Time.unscaledTime + 0.5f;
            foreach (var t in _slotGroup.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name == "Stick(Clone)") { _slotModel = t.gameObject; break; }
        }
        if (_slotModel != null) EnsureGold(_slotModel);
    }

    // После конверсии в слоте 9392 — он покрыт по факту существования, флаг не нужен.
    internal static void Disarm()
    {
        PlatedInMachine = false;
    }

    private static void EnsureGold(GameObject root)
    {
        var ptr = root.Pointer;
        // Рескан строго по таймеру: пустой результат тоже кэшируется.
        if (!Cached.TryGetValue(ptr, out var rs) || !RescanAt.TryGetValue(ptr, out var at) ||
            Time.unscaledTime >= at)
        {
            RescanAt[ptr] = Time.unscaledTime + 1f;
            rs = GoldRenderers(root);
            Cached[ptr] = rs;
        }
        if (rs == null || rs.Length == 0) return;

        if (_block == null) _block = new MaterialPropertyBlock();
        foreach (var r in rs)
        {
            if (r == null) continue;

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

    // sharedMaterials аллоцирует массив — трогаем его только на рескане, не каждый кадр.
    private static Renderer[] GoldRenderers(GameObject root)
    {
        var all = root.GetComponentsInChildren<Renderer>(true);
        var list = new List<Renderer>(all.Length);
        foreach (var r in all)
        {
            if (r == null) continue;
            foreach (var m in r.sharedMaterials)
                if (m != null && m.HasProperty("_GoldAmount")) { list.Add(r); break; }
        }
        return list.ToArray();
    }

    internal static void ResetWorld()
    {
        Roots.Clear(); Cached.Clear(); RescanAt.Clear();
        _slotGroup = null; _slotModel = null; _slotModelScanAt = 0f;
        PlatedInMachine = false;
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