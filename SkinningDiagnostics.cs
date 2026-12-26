using System.Reflection;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Gameplay;
using UnityEngine;

namespace SolafiteGuns;

// ---------------------------------------------------------------------------------------------
// Skinning ("butchering") of dead animals and mutants. VailActor.SetSkinned(true, ...) is called when
// a body is skinned; the actor's _skinningPickup is a helper object with a PickUp component that
// holds what the player collects. A plated knife gets a chance of one extra item. The extra item is
// added AFTER SetSkinned has run, because the helper is only set up (and its amount decided) when it
// is activated inside SetSkinned. Everything is logged so the effect can be checked.
// ---------------------------------------------------------------------------------------------
internal static class SkinningDiag
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    public static string Describe(object value)
    {
        if (value == null) return "null";
        if (value is UnityEngine.Object o) return $"{value.GetType().Name} '{o.name}'";
        return value.GetType().Name;
    }
    public const int DeerHideId = 472;
    public const int CreepyArmourId = 593;
    public static bool IsBonusTarget(int itemId) => itemId == DeerHideId || itemId == CreepyArmourId;

    // Prints the simple properties of an object, e.g. the min/max of a RandomRange.
    public static string Props(object obj)
    {
        if (obj == null) return "null";

        var text = "";
        for (var t = obj.GetType(); t != null; t = t.BaseType)
        {
            var ns = t.Namespace ?? string.Empty;
            if (ns.StartsWith("Il2CppSystem") || ns.StartsWith("Il2CppInterop") || ns.StartsWith("System")) break;

            foreach (var pi in t.GetProperties(Flags))
            {
                if (pi.GetIndexParameters().Length > 0 || pi.Name.StartsWith("NativeFieldInfoPtr")) continue;
                if (!(pi.PropertyType.IsPrimitive || pi.PropertyType == typeof(string))) continue;
                try { text += $"{pi.Name}={pi.GetValue(obj)} "; } catch { }
            }
        }

        return text.Length > 0 ? text : obj.GetType().Name;
    }

    // Raises every writable min/max number of a RandomRange by one. Returns true if something changed.
    public static bool BumpRange(PickUp pickup)
    {
        try
        {
            object boxed = pickup._amount;
            if (boxed == null) return false;

            bool any = false;
            for (var t = boxed.GetType(); t != null; t = t.BaseType)
            {
                var ns = t.Namespace ?? string.Empty;
                if (ns.StartsWith("Il2CppSystem") || ns.StartsWith("Il2CppInterop") || ns.StartsWith("System")) break;

                foreach (var pi in t.GetProperties(Flags))
                {
                    var name = pi.Name.ToLowerInvariant();
                    if (!pi.CanRead || !pi.CanWrite || !(name.Contains("min") || name.Contains("max"))) continue;

                    if (pi.PropertyType == typeof(int)) { pi.SetValue(boxed, (int)pi.GetValue(boxed) + 1); any = true; }
                    else if (pi.PropertyType == typeof(float)) { pi.SetValue(boxed, (float)pi.GetValue(boxed) + 1f); any = true; }
                }
            }

            if (any) pickup._amount = (Sons.Utils.RandomRange)boxed; // needed if RandomRange is a struct
            return any;
        }
        catch (System.Exception e)
        {
            RLog.Warning("[Skinning] cannot raise the amount range: " + e.Message);
            return false;
        }
    }
}

[HarmonyPatch(typeof(VailActor), "SetSkinned")]
internal static class SetSkinnedPatch
{
    private static bool _roll;

    private static void Prefix(VailActor __instance, bool __0, bool __1)
    {
        var knife = PlatedWeapons.Knife;
        bool plated = PlatedWeapons.IsToolPlated(knife);

        RLog.Msg($"[Skinning] VailActor.SetSkinned({__0}, {__1}) on '{__instance.name}', " +
                 $"_skinningPickup = {SkinningDiag.Describe(__instance._skinningPickup)}, plated knife = {plated}");

        _roll = __0 && plated && knife.SkinningBonusChance > 0f && UnityEngine.Random.value < knife.SkinningBonusChance;
    }

    private static void Postfix(VailActor __instance, bool __0)
    {
        var helper = __instance._skinningPickup;
        if (!__0 || helper == null) return;

        foreach (var pickup in helper.GetComponentsInChildren<PickUp>(true))
        {
            RLog.Msg($"[Skinning]   helper PickUp '{pickup.name}': _itemId={pickup._itemId}, _amountToAdd={pickup._amountToAdd}, " +
                     $"_amount=[{SkinningDiag.Props(pickup._amount)}], _remainingItemCountNotCollected={pickup._remainingItemCountNotCollected}");

            if (!_roll || !SkinningDiag.IsBonusTarget(pickup._itemId)) continue;

            if (pickup._amountToAdd > 0)
            {
                pickup._amountToAdd += 1;
                RLog.Msg($"[Skinning]   bonus! _amountToAdd -> {pickup._amountToAdd}");
            }
            else if (SkinningDiag.BumpRange(pickup))
            {
                RLog.Msg($"[Skinning]   bonus! amount range raised: [{SkinningDiag.Props(pickup._amount)}]");
            }
            else
            {
                RLog.Warning("[Skinning]   bonus rolled, but there is nothing to raise");
            }
        }

        _roll = false;
    }
}

// What the player actually collects: logged when a skinning helper is taken.
[HarmonyPatch(typeof(PickUp), "Take")]
internal static class HelperTakePatch
{
    private static void Prefix(PickUp __instance)
    {
        if (!__instance.name.Contains("SkinningPickupHelper")) return;

        RLog.Msg($"[Skinning] helper taken: '{__instance.name}', _itemId={__instance._itemId}, _amountToAdd={__instance._amountToAdd}, " +
                 $"_amount=[{SkinningDiag.Props(__instance._amount)}]");
    }
}

[HarmonyPatch(typeof(VailActorNetworked), "OnSkinned")]
internal static class OnSkinnedPatch
{
    private static void Prefix() => RLog.Msg("[Skinning] VailActorNetworked.OnSkinned");
}

[HarmonyPatch(typeof(VailActorNetworked), "SendSkinnedEventToServer")]
internal static class SendSkinnedPatch
{
    private static void Prefix() => RLog.Msg("[Skinning] VailActorNetworked.SendSkinnedEventToServer");
}