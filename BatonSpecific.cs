using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Weapon;
using UnityEngine;

namespace SolafiteGuns;

// ---------------------------------------------------------------------------------------------
// Everything that only applies to the stun baton: its controller crashes on the plating module,
// its battery use is reduced once plated, and its battery indicator is missing in the plater slot.
// ---------------------------------------------------------------------------------------------
internal static class BatonBattery
{
    // Battery use per shock once plated, relative to the normal use: 1/3 = one bar instead of three.
    private const float PlatedDrainFactor = 1f / 3f;

    private static float _baseDrain;
    private static float _lastLoggedDrain = -1f;

    // Runs every frame on the held baton's controller: plated batons use less battery per shock
    // and keep their damage bonus.
    public static void ApplyDrain(TaserStickWeaponController controller)
    {
        if (controller == null) return;

        if (_baseDrain <= 0f)
        {
            _baseDrain = controller._powerDrainPerShock; // the prefab's value, before we touch it
            if (_baseDrain <= 0f) return;
            RLog.Msg($"[Baton] base power drain per shock = {_baseDrain}");
        }

        var module = PlatedWeapons.GetModule(controller._itemInstance);
        bool plated = module != null && module.IsPlated;

        if (plated) PlatedWeapons.EnsureDamage(PlatedWeapons.Baton, module);

        float wanted = plated ? _baseDrain * PlatedDrainFactor : _baseDrain;
        if (controller._powerDrainPerShock != wanted) controller._powerDrainPerShock = wanted;

        if (wanted != _lastLoggedDrain)
        {
            _lastLoggedDrain = wanted;
            RLog.Msg($"[Baton] power drain per shock now {wanted} (plated={plated})");
        }
    }
}

// The baton's weapon controller listens to module refreshes and throws a NullReferenceException when
// it receives the plating module (it only expects its own module types), which aborted the whole
// "put it into the plater" action. We skip the controller's handler for the plating module.
[HarmonyPatch(typeof(TaserStickWeaponController), "ModuleRefreshed")]
internal static class TaserControllerModuleRefreshedPatch
{
    private static bool Prefix(ItemInstance __0, ItemInstanceModule __1)
    {
        var plating = __1 != null ? __1.TryCast<ItemPlatingItemInstanceModule>() : null;
        if (plating == null) return true;

        PlatedWeapons.Register(PlatedWeapons.Baton, __0, plating);
        return false; // the controller throws on the plating module, so it never sees it
    }
}

// Battery use per shock: applied every frame to the held baton's controller.
[HarmonyPatch(typeof(TaserStickWeaponController), "Update")]
internal static class TaserControllerUpdatePatch
{
    private static void Postfix(TaserStickWeaponController __instance) => BatonBattery.ApplyDrain(__instance);
}

// ---------------------------------------------------------------------------------------------
// Battery indicator: in the player's hand the indicator is a separate child of the held prefab,
// not part of the streamed model, so the slot's baton shows no indicator. We add a static copy
// of it (all bars lit) onto the baton model whenever it shows up in a slot.
// ---------------------------------------------------------------------------------------------
internal static class BatteryDecor
{
    private const string DecorName = "BatteryIndicatorDecor";
    private const string ModelName = "TaserStick(Clone)";

    private static float _nextPoll;

    private static readonly System.Collections.Generic.List<InWorldLayoutItemGroup> Groups =
        new System.Collections.Generic.List<InWorldLayoutItemGroup>();

    public static void Track(InWorldLayoutItemGroup group)
    {
        if (group == null) return;
        var ptr = group.Pointer; // врапперы не дедуплируются Contains'ом: ключ по native-указателю
        for (int i = 0; i < Groups.Count; i++)
        {
            var g = Groups[i];
            if (g == null) { Groups.RemoveAt(i); i--; continue; }
            if (g.Pointer == ptr) return;
        }
        Groups.Add(group);
    }

    // Called every frame (cheap): real work twice a second, and only while a baton slot exists.
    public static void Poll()
    {
        if (Groups.Count == 0 || Time.unscaledTime < _nextPoll) return;
        _nextPoll = Time.unscaledTime + 0.5f;

        var data = PlatedWeapons.Baton.Data;
        var held = data != null ? data._heldPrefab : null;
        var source = held != null ? held.Find("BatteryIndicator") : null;
        if (source == null) return;

        for (int i = Groups.Count - 1; i >= 0; i--)
        {
            var group = Groups[i];
            if (group == null) { Groups.RemoveAt(i); continue; }
            Decorate(group, source);
        }
    }

    private static void Decorate(InWorldLayoutItemGroup group, Transform source)
    {
        foreach (var model in group.GetComponentsInChildren<Transform>(true))
        {
            if (model == null || model.name != ModelName) continue;
            if (model.Find(DecorName) != null) return; // already done for this model

            // Clone under an inactive holder so the indicator's scripts never wake up, strip them,
            // and only then move the clone onto the model.
            var holder = new GameObject("BatteryDecorHolder");
            holder.SetActive(false);

            var clone = UnityEngine.Object.Instantiate(source.gameObject, holder.transform);
            clone.name = DecorName;

            foreach (var behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))
                UnityEngine.Object.DestroyImmediate(behaviour);

            clone.transform.SetParent(model, false);
            clone.transform.localPosition = source.localPosition;
            clone.transform.localRotation = source.localRotation;
            clone.transform.localScale = source.localScale;
            SetLayer(clone.transform, model.gameObject.layer);

            // Bars: a private material copy per bar, tinted green.
            foreach (var renderer in clone.GetComponentsInChildren<MeshRenderer>(true))
            {
                var material = renderer.sharedMaterial;
                if (material == null || !material.name.Contains("BatteryIndicatorSegment")) continue;

                var tinted = new Material(material);
                var green = new Color(0.25f, 1f, 0.25f, 1f);
                if (tinted.HasProperty("_UnlitColor")) tinted.SetColor("_UnlitColor", green);
                if (tinted.HasProperty("_EmissiveColor")) tinted.SetColor("_EmissiveColor", green);
                renderer.sharedMaterial = tinted;
            }

            UnityEngine.Object.Destroy(holder);
            RLog.Msg("[Baton] battery indicator added to the slot model");
            return;
        }
    }

    private static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
    }
    public static void ResetWorld() { Groups.Clear(); }
}

// Register every runtime copy of the baton's layout group so BatteryDecor can find its model.
[HarmonyPatch(typeof(ItemStorageHookPoint), "CreateLayoutGroupForItem")]
internal static class CreateLayoutGroupPatch
{
    private static void Postfix(int __0, InWorldLayoutItemGroup __result)
    {
        if (__result != null && PlatedWeapons.Baton.Id >= 0 && __0 == PlatedWeapons.Baton.Id)
            BatteryDecor.Track(__result);
    }
}
