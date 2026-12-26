using System.Reflection;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using UnityEngine;

namespace SolafiteGuns;

/// <summary>
/// The weapon rack keeps one InWorldLayoutItemGroup template per item it accepts. The knife has none,
/// so we add one. It must exist BEFORE the rack restores its saved contents, otherwise a stored knife
/// has nowhere to go and is lost on load - hence the Awake / on-demand hooks, not just polling.
/// </summary>
internal static class WeaponRacks
{
    private static float _next;
    private static bool _installed;

    public static void Poll()
    {
        Install();
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 3f;
    }
    // One scan per world load, for racks that already exist before hooks fire. No timer scans.
    public static void LoadScan()
    {
        Install();
        foreach (var hook in Resources.FindObjectsOfTypeAll<ItemStorageHookPoint>()) EnsureSlots(hook);
    }

    // Idempotent: returns silently when the slot is already there, so any caller is safe.
    public static void EnsureSlots(ItemStorageHookPoint hook)
    {
        if (hook == null || !hook.gameObject.scene.IsValid()) return;
        if (!OnWeaponRack(hook)) return;
        foreach (var w in PlatedWeapons.All)
        {
            if (!w.Prepared) continue;
            AddSlot(w, hook);
        }
    }

    private static bool OnWeaponRack(ItemStorageHookPoint hook)
    {
        for (var t = hook.transform; t != null; t = t.parent)
            if (t.name.Contains("WeaponRack")) return true;
        return false;
    }

    // ---------------------------------------------------------------- early hooks
    private static void Install()
    {
        if (_installed) return;
        _installed = true;
        var h = new HarmonyLib.Harmony("SolafiteGuns.WeaponRacks");
        int n = 0;

        foreach (var t in new[] { typeof(ItemStorageHookPoint), typeof(StructureStorage) })
            foreach (var name in new[] { "Awake", "Start", "Attached" })
            {
                MethodInfo m = null;
                try { m = AccessTools.Method(t, name); } catch { }
                if (m == null) continue;
                try
                {
                    h.Patch(m, postfix: new HarmonyMethod(typeof(WeaponRacks), nameof(AfterInit)));
                    n++;
                    RLog.Msg($"[Rack] early slot hook on {t.Name}.{name}");
                }
                catch (System.Exception e)
                {
                    RLog.Warning($"[Rack] cannot patch {t.Name}.{name}: {e.Message}");
                }
            }

        MethodInfo create = null;
        try { create = AccessTools.Method(typeof(ItemStorageHookPoint), "CreateLayoutGroupForItem"); } catch { }
        if (create != null)
        {
            try
            {
                h.Patch(create, prefix: new HarmonyMethod(typeof(WeaponRacks), nameof(BeforeCreate)));
                n++;
                RLog.Msg("[Rack] on-demand slot hook on CreateLayoutGroupForItem");
            }
            catch (System.Exception e) { RLog.Warning("[Rack] cannot patch CreateLayoutGroupForItem: " + e.Message); }
        }

        RLog.Msg($"[Rack] persistence hooks installed: {n}");
    }

    private static void AfterInit(MonoBehaviour __instance)
    {
        if (__instance == null) return;
        var hook = __instance.TryCast<ItemStorageHookPoint>();
        if (hook != null) { EnsureSlots(hook); return; }
        foreach (var h in __instance.GetComponentsInChildren<ItemStorageHookPoint>(true))
            EnsureSlots(h);
    }

    private static void BeforeCreate(ItemStorageHookPoint __instance) => EnsureSlots(__instance);

    // ---------------------------------------------------------------- slot creation
    private static void AddSlot(WeaponDef w, ItemStorageHookPoint hook)
    {
        var groups = hook._itemLayoutGroups;
        if (groups == null) return;

        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (g != null && g._itemId == w.Id) return;
        }

        var donorKey = string.IsNullOrEmpty(w.RackDonorKey) ? w.LayoutDonorKey : w.RackDonorKey;
        InWorldLayoutItemGroup donor = null;
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (g == null || PlatedWeapons.IsOurGroup(g)) continue;
            if (g.name.Contains(donorKey)) { donor = g; break; }
            if (donor == null) donor = g;
        }
        if (donor == null) return;

        var copy = UnityEngine.Object.Instantiate(donor, donor.transform.parent);
        copy.name = w.Label + "RackLayoutGroup";
        copy._itemId = w.Id;
        copy._itemData = w.Data;
        SlotPose.SetContext(copy, true); // rack slot

        var held = w.Data._heldPrefab;
        var source = held != null ? held.GetComponentInChildren<ItemRenderable>(true) : null;
        if (source == null && w.Data._pickupPrefab != null)
            source = w.Data._pickupPrefab.GetComponentInChildren<ItemRenderable>(true);

        int copied = 0, failed = 0, retargeted = 0;
        foreach (var ir in copy.GetComponentsInChildren<ItemRenderable>(true))
        {
            ir._itemId = w.Id;
            retargeted++;
            if (source != null) CopyProps(source, ir, ref copied, ref failed);
        }
        groups.Add(copy);

        RLog.Msg($"[Rack] {w.Label}: slot '{copy.name}' created from '{donor.name}' on '{hook.name}', " +
                 $"ItemRenderable retargeted={retargeted}, props copied={copied}, failed={failed}, " +
                 $"HasLayoutGroupTemplateForItem({w.Id}) = {hook.HasLayoutGroupTemplateForItem(w.Id)}");
    }

    private static void CopyProps(object from, object to, ref int copied, ref int failed)
    {
        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic |
                               BindingFlags.Instance | BindingFlags.DeclaredOnly;
        for (var t = from.GetType(); t != null; t = t.BaseType)
        {
            var ns = t.Namespace ?? "";
            if (ns.StartsWith("UnityEngine") || ns.StartsWith("Il2CppSystem") ||
                ns.StartsWith("Il2CppInterop") || ns.StartsWith("System")) break;
            foreach (var pi in t.GetProperties(F))
            {
                if (!pi.CanRead || !pi.CanWrite || pi.GetIndexParameters().Length > 0) continue;
                if (pi.Name.StartsWith("NativeFieldInfoPtr")) continue;
                try { pi.SetValue(to, pi.GetValue(from)); copied++; }
                catch { failed++; }
            }
        }
    }
}