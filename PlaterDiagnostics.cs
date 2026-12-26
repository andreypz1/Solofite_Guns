using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Inventory;

namespace SolafiteGuns;

// ---------------------------------------------------------------------------------------------
// Diagnostics: they log every step of the plater's insert and plating flow. Item-specific lines
// are written only for the weapons of this mod (see PlatedWeapons.All). Kept on purpose: they show
// where a new weapon gets stuck.
// ---------------------------------------------------------------------------------------------

internal static class LogOnChange
{
    private static readonly System.Collections.Generic.Dictionary<string, string> Last =
        new System.Collections.Generic.Dictionary<string, string>();
    private static readonly System.Collections.Generic.Dictionary<string, float> LastAt =
        new System.Collections.Generic.Dictionary<string, float>();

    public static void Log(string key, string value)
    {
        if (Last.TryGetValue(key, out var previous) && previous == value) return;
        float now = UnityEngine.Time.unscaledTime;
        if (LastAt.TryGetValue(key, out var at) && now - at < 0.5f) return;
        LastAt[key] = now;
        Last[key] = value;
        RLog.Msg($"[Plater] {key} = {value}");
    }
}

internal static class Diag
{
    public static bool IsCustom(ItemInstance item) => item != null && PlatedWeapons.IsCustom(item._itemID);

    public static string Label(ItemInstance item)
    {
        var def = item != null ? PlatedWeapons.Get(item._itemID) : null;
        return def != null ? def.Label : "item";
    }
}

// While ItemStorageController.TryAddItem runs for one of our weapons, the helpers below log their results.
internal static class AddTrace
{
    public static bool Active;
    public static void Log(string msg)
    {
        if (Active) RLog.Msg("[Trace] " + msg);
    }
}

// ---- insert flow -----------------------------------------------------------------------------
[HarmonyPatch(typeof(ItemPlatingStructure), "LocalPlayerTryAddUpgradeableItem")]
internal static class TryAddItemPatch
{
    private static void Prefix() => RLog.Msg("[Plater] LocalPlayerTryAddUpgradeableItem called");
    private static void Postfix(bool __result) => RLog.Msg($"[Plater] LocalPlayerTryAddUpgradeableItem -> {__result}");
}

[HarmonyPatch(typeof(ItemPlatingStructure), "ActivatePlatingProcess")]
internal static class ActivatePlatingPatch
{
    private static void Prefix(bool __0) => RLog.Msg($"[Plater] ActivatePlatingProcess({__0})");
}

[HarmonyPatch(typeof(ItemPlatingStructure), "PlateItem")]
internal static class PlateItemPatch
{
    private static void Prefix() => RLog.Msg("[Plater] PlateItem");
}

[HarmonyPatch(typeof(ItemPlatingStructure), "OnPerformedAction")]
internal static class PerformedActionPatch
{
    private static void Prefix() => RLog.Msg("[Plater] OnPerformedAction");
}

[HarmonyPatch(typeof(ItemPlatingStructure), "CompletePlatingProcess")]
internal static class CompletePlatingPatch
{
    private static void Prefix(bool __0) => RLog.Msg($"[Plater] CompletePlatingProcess({__0})");
}

// Diagnostics only: shows which items the plater really flips to "plated" (may be inlined and silent).
[HarmonyPatch(typeof(ItemPlatingItemInstanceModule), "SetIsPlated")]
internal static class PlatingModuleSetIsPlatedPatch
{
    private static void Postfix(ItemPlatingItemInstanceModule __instance, bool __0)
    {
        RLog.Msg($"[Plater] SetIsPlated({__0}) on item {__instance.ItemId}");
    }
}

// ---- storage / slot checks (our weapons only) --------------------------------------------------
[HarmonyPatch(typeof(ItemStorageHookPoint), "ValidateItemPlacement")]
internal static class ValidatePlacementPatch
{
    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (Diag.IsCustom(__0)) RLog.Msg($"[Plater] ValidateItemPlacement({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(ItemStorageController), "TryGetAvailableHook")]
internal static class TryGetHookPatch
{
    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (Diag.IsCustom(__0)) RLog.Msg($"[Plater] TryGetAvailableHook({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(ItemStorageController), "TryAddItem")]
internal static class StorageTryAddPatch
{
    private static void Prefix(ItemInstance __0)
    {
        AddTrace.Active = Diag.IsCustom(__0);
        AddTrace.Log("TryAddItem begin");
    }

    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (Diag.IsCustom(__0)) RLog.Msg($"[Plater] ItemStorageController.TryAddItem({Diag.Label(__0)}) = {__result}");
        AddTrace.Active = false;
    }
}

[HarmonyPatch(typeof(ItemStorageController), "IsValid")]
internal static class TraceIsValidPatch
{
    private static void Postfix(bool __result) => AddTrace.Log($"controller.IsValid = {__result}");
}

[HarmonyPatch(typeof(ItemStorageController), "HasStructureAndIsBusy")]
internal static class TraceBusyPatch
{
    private static void Postfix(bool __result) => AddTrace.Log($"controller.HasStructureAndIsBusy = {__result}");
}

[HarmonyPatch(typeof(ItemStorageController), "HasAnyEmptyHooks")]
internal static class TraceEmptyHooksPatch
{
    private static void Postfix(bool __result) => AddTrace.Log($"controller.HasAnyEmptyHooks = {__result}");
}

[HarmonyPatch(typeof(ItemStorageController), "HasAnyBusyHooks")]
internal static class TraceBusyHooksPatch
{
    private static void Postfix(bool __result) => AddTrace.Log($"controller.HasAnyBusyHooks = {__result}");
}

[HarmonyPatch(typeof(ItemStorageHookPoint), "IsAvailable")]
internal static class TraceHookAvailablePatch
{
    private static void Postfix(bool __result) => AddTrace.Log($"hook.IsAvailable = {__result}");
}

[HarmonyPatch(typeof(ItemStorageHookPoint), "Set")]
internal static class TraceHookSetPatch
{
    private static void Prefix() => AddTrace.Log("hook.Set(layoutGroup)");
}

[HarmonyPatch(typeof(ItemStorageHookPoint), "Clear")]
internal static class TraceHookClearPatch
{
    private static void Prefix() => AddTrace.Log("hook.Clear()");
}

[HarmonyPatch(typeof(InWorldLayoutItemGroup), "ValidateItemPlacement")]
internal static class GroupValidatePatch
{
    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (Diag.IsCustom(__0)) RLog.Msg($"[Plater] layoutGroup.ValidateItemPlacement({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(StructureStorage), "ValidateItemPlacement")]
internal static class StorageValidatePatch
{
    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (Diag.IsCustom(__0)) RLog.Msg($"[Plater] storage.ValidateItemPlacement({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(InWorldLayoutItemGroup), "TryAddItem", new[] { typeof(ItemInstance), typeof(int), typeof(int) })]
internal static class GroupTryAddPatch
{
    private static void Prefix(ItemInstance __0, int __1, int __2)
    {
        if (Diag.IsCustom(__0)) RLog.Msg($"[Plater] layoutGroup.TryAddItem({Diag.Label(__0)}, {__1}, {__2}) called");
    }

    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (Diag.IsCustom(__0)) RLog.Msg($"[Plater] layoutGroup.TryAddItem({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(StructureStorage), "ClientRequestAddItems")]
internal static class StorageAddItemsPatch
{
    private static void Prefix(int __0, int __1, ItemInstance __2) =>
        RLog.Msg($"[Plater] storage.ClientRequestAddItems(id {__0}, count {__1}, item {(__2 != null ? __2._itemID : -1)})");
}

[HarmonyPatch(typeof(StructureStorage), "ClientRequestRemoveItems")]
internal static class StorageRemoveItemsPatch
{
    private static void Prefix(int __0, int __1, ItemInstance __2) =>
        RLog.Msg($"[Plater] storage.ClientRequestRemoveItems(id {__0}, count {__1}, item {(__2 != null ? __2._itemID : -1)})");
}