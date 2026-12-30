using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Inventory;

namespace SolafiteGuns;

// ---------------------------------------------------------------------------------------------
// LogOnChange — состояние с дедупом, им пользуется ядро. Diag/AddTrace — поддержка дампов.
// Ниже — трассировка вложения и покрытия. По умолчанию ВЫКЛЮЧЕНА (релиз молчит),
// включается командой sftrace on. Каждый патч проверяет флаг ДО интерполяции строки,
// чтобы в выключенном состоянии не было ни логов, ни аллокаций.
// ---------------------------------------------------------------------------------------------

internal static class LogOnChange
{
    private const float MinInterval = 0.5f;

    private static readonly System.Collections.Generic.Dictionary<string, string> Last = new();
    private static readonly System.Collections.Generic.Dictionary<string, float> LastAt = new();
    // Значение, которое ещё не попало в лог из-за троттла. Не теряется: догоняется в Tick.
    private static readonly System.Collections.Generic.Dictionary<string, string> Pending = new();
    private static readonly System.Collections.Generic.List<string> Keys = new();

    public static void Log(string key, string value)
    {
        if (Last.TryGetValue(key, out var previous) && previous == value)
        {
            // Вернулись к уже залогированному состоянию — промежуточное значение не нужно.
            Pending.Remove(key);
            return;
        }
        Pending[key] = value;
        Flush(key);
    }

    // Драйвер: SolafiteDebug.Update. Без него последнее изменение могло не попасть в лог никогда.
    public static void Tick()
    {
        if (Pending.Count == 0) return;
        Keys.Clear();
        foreach (var kv in Pending) Keys.Add(kv.Key);
        for (int i = 0; i < Keys.Count; i++) Flush(Keys[i]);
    }

    private static void Flush(string key)
    {
        if (!Pending.TryGetValue(key, out var value)) return;
        float now = UnityEngine.Time.unscaledTime;
        if (LastAt.TryGetValue(key, out var at) && now - at < MinInterval) return;
        LastAt[key] = now;
        Last[key] = value;
        Pending.Remove(key);
        RLog.Msg($"[Plater] {key} = {value}");
    }

    public static void ResetWorld()
    {
        Last.Clear(); LastAt.Clear(); Pending.Clear(); Keys.Clear();
    }
}

internal static class Diag
{
    // Трассировка вложения/покрытия. Живёт весь процесс, на Title не сбрасывается.
    public static bool TraceEnabled;

    public static void CmdTrace(string args)
    {
        var a = (args ?? "").Trim().ToLowerInvariant();
        if (a == "on") TraceEnabled = true;
        else if (a == "off") TraceEnabled = false;
        else TraceEnabled = !TraceEnabled;
        RLog.Msg($"[Plater] insert/plating trace = {(TraceEnabled ? "ON" : "OFF")}");
    }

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
    public static bool On => Active && Diag.TraceEnabled;

    public static void Log(string msg)
    {
        if (On) RLog.Msg("[Trace] " + msg);
    }
}

// ---- insert flow -----------------------------------------------------------------------------
[HarmonyPatch(typeof(ItemPlatingStructure), "LocalPlayerTryAddUpgradeableItem")]
internal static class TryAddItemPatch
{
    private static void Prefix()
    {
        if (Diag.TraceEnabled) RLog.Msg("[Plater] LocalPlayerTryAddUpgradeableItem called");
    }

    private static void Postfix(bool __result)
    {
        if (Diag.TraceEnabled) RLog.Msg($"[Plater] LocalPlayerTryAddUpgradeableItem -> {__result}");
    }
}

[HarmonyPatch(typeof(ItemPlatingStructure), "ActivatePlatingProcess")]
internal static class ActivatePlatingPatch
{
    private static void Prefix(bool __0)
    {
        if (Diag.TraceEnabled) RLog.Msg($"[Plater] ActivatePlatingProcess({__0})");
    }
}

[HarmonyPatch(typeof(ItemPlatingStructure), "PlateItem")]
internal static class PlateItemPatch
{
    private static void Prefix()
    {
        if (Diag.TraceEnabled) RLog.Msg("[Plater] PlateItem");
    }
}

[HarmonyPatch(typeof(ItemPlatingStructure), "OnPerformedAction")]
internal static class PerformedActionPatch
{
    private static void Prefix()
    {
        if (Diag.TraceEnabled) RLog.Msg("[Plater] OnPerformedAction");
    }
}

[HarmonyPatch(typeof(ItemPlatingStructure), "CompletePlatingProcess")]
internal static class CompletePlatingPatch
{
    private static void Prefix(bool __0)
    {
        if (Diag.TraceEnabled) RLog.Msg($"[Plater] CompletePlatingProcess({__0})");
    }
}

// Shows which items the plater really flips to "plated" (may be inlined and silent).
[HarmonyPatch(typeof(ItemPlatingItemInstanceModule), "SetIsPlated")]
internal static class PlatingModuleSetIsPlatedPatch
{
    private static void Postfix(ItemPlatingItemInstanceModule __instance, bool __0)
    {
        if (!Diag.TraceEnabled) return;
        RLog.Msg($"[Plater] SetIsPlated({__0}) on item {__instance.ItemId}");
    }
}

// ---- storage / slot checks (our weapons only) --------------------------------------------------
[HarmonyPatch(typeof(ItemStorageHookPoint), "ValidateItemPlacement")]
internal static class ValidatePlacementPatch
{
    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (!Diag.TraceEnabled || !Diag.IsCustom(__0)) return;
        RLog.Msg($"[Plater] ValidateItemPlacement({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(ItemStorageController), "TryGetAvailableHook")]
internal static class TryGetHookPatch
{
    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (!Diag.TraceEnabled || !Diag.IsCustom(__0)) return;
        RLog.Msg($"[Plater] TryGetAvailableHook({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(ItemStorageController), "TryAddItem")]
internal static class StorageTryAddPatch
{
    private static void Prefix(ItemInstance __0)
    {
        if (!Diag.TraceEnabled) return;
        AddTrace.Active = Diag.IsCustom(__0);
        AddTrace.Log("TryAddItem begin");
    }

    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (!Diag.TraceEnabled) return;
        if (Diag.IsCustom(__0)) RLog.Msg($"[Plater] ItemStorageController.TryAddItem({Diag.Label(__0)}) = {__result}");
        AddTrace.Active = false;
    }
}

[HarmonyPatch(typeof(ItemStorageController), "IsValid")]
internal static class TraceIsValidPatch
{
    private static void Postfix(bool __result)
    {
        if (AddTrace.On) AddTrace.Log($"controller.IsValid = {__result}");
    }
}

[HarmonyPatch(typeof(ItemStorageController), "HasStructureAndIsBusy")]
internal static class TraceBusyPatch
{
    private static void Postfix(bool __result)
    {
        if (AddTrace.On) AddTrace.Log($"controller.HasStructureAndIsBusy = {__result}");
    }
}

[HarmonyPatch(typeof(ItemStorageController), "HasAnyEmptyHooks")]
internal static class TraceEmptyHooksPatch
{
    private static void Postfix(bool __result)
    {
        if (AddTrace.On) AddTrace.Log($"controller.HasAnyEmptyHooks = {__result}");
    }
}

[HarmonyPatch(typeof(ItemStorageController), "HasAnyBusyHooks")]
internal static class TraceBusyHooksPatch
{
    private static void Postfix(bool __result)
    {
        if (AddTrace.On) AddTrace.Log($"controller.HasAnyBusyHooks = {__result}");
    }
}

[HarmonyPatch(typeof(ItemStorageHookPoint), "IsAvailable")]
internal static class TraceHookAvailablePatch
{
    private static void Postfix(bool __result)
    {
        if (AddTrace.On) AddTrace.Log($"hook.IsAvailable = {__result}");
    }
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
        if (!Diag.TraceEnabled || !Diag.IsCustom(__0)) return;
        RLog.Msg($"[Plater] layoutGroup.ValidateItemPlacement({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(StructureStorage), "ValidateItemPlacement")]
internal static class StorageValidatePatch
{
    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (!Diag.TraceEnabled || !Diag.IsCustom(__0)) return;
        RLog.Msg($"[Plater] storage.ValidateItemPlacement({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(InWorldLayoutItemGroup), "TryAddItem", new[] { typeof(ItemInstance), typeof(int), typeof(int) })]
internal static class GroupTryAddPatch
{
    private static void Prefix(ItemInstance __0, int __1, int __2)
    {
        if (!Diag.TraceEnabled || !Diag.IsCustom(__0)) return;
        RLog.Msg($"[Plater] layoutGroup.TryAddItem({Diag.Label(__0)}, {__1}, {__2}) called");
    }

    private static void Postfix(ItemInstance __0, bool __result)
    {
        if (!Diag.TraceEnabled || !Diag.IsCustom(__0)) return;
        RLog.Msg($"[Plater] layoutGroup.TryAddItem({Diag.Label(__0)}) = {__result}");
    }
}

[HarmonyPatch(typeof(StructureStorage), "ClientRequestAddItems")]
internal static class StorageAddItemsPatch
{
    private static void Prefix(int __0, int __1, ItemInstance __2)
    {
        if (!Diag.TraceEnabled) return;
        RLog.Msg($"[Plater] storage.ClientRequestAddItems(id {__0}, count {__1}, item {(__2 != null ? __2._itemID : -1)})");
    }
}

[HarmonyPatch(typeof(StructureStorage), "ClientRequestRemoveItems")]
internal static class StorageRemoveItemsPatch
{
    private static void Prefix(int __0, int __1, ItemInstance __2)
    {
        if (!Diag.TraceEnabled) return;
        RLog.Msg($"[Plater] storage.ClientRequestRemoveItems(id {__0}, count {__1}, item {(__2 != null ? __2._itemID : -1)})");
    }
}