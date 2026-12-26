using System.Reflection;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Gameplay;
using UnityEngine;

namespace SolafiteGuns;

/// <summary>
/// The skin prompt is a LinkUiElement under SkinningPickupHelper/_PickupGui_, and the pickup has a
/// native ForceDisabled flag. With no knife we set ForceDisabled and hide the prompt object; with a
/// knife we restore both. Found locally around the player, so no full-scene scans.
/// </summary>
internal static class SkinningKnifeGate
{
    private static float _next;
    private static bool _hasKnife;
    private static float _knifeAt;

    public static void Poll()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        var cam = Camera.main;
        if (cam == null) return;

        if (Time.unscaledTime >= _knifeAt)
        {
            _knifeAt = Time.unscaledTime + 0.5f;
            _hasKnife = PlatedWeapons.InventoryHas(PlatedWeapons.Knife);
        }
        bool block = !_hasKnife;

        var hits = Physics.OverlapSphere(cam.transform.position, 20f, ~0, QueryTriggerInteraction.Collide);
        if (hits == null) return;
        for (int i = 0; i < hits.Length; i++)
        {
            var c = hits[i];
            if (c == null) continue;
            var actor = c.GetComponentInParent<VailActor>();
            if (actor == null || !actor._isDead) continue;
            foreach (var p in actor.GetComponentsInChildren<PickUp>(true))
            {
                if (p == null || !p.name.Contains("SkinningPickupHelper")) continue;
                Apply(p, block);
            }
        }
    }

    private static void Apply(PickUp p, bool block)
    {
        SetForceDisabled(p, block);
        var gui = p.transform.Find("_PickupGui_");
        if (gui != null && gui.gameObject.activeSelf == block)
            gui.gameObject.SetActive(!block);
        LogOnChange.Log($"skinGate {p.name}", $"forceDisabled={block}, promptHidden={block}");
    }

    private static void SetForceDisabled(PickUp p, bool value)
    {
        var t = p.GetType();
        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var prop = t.GetProperty("ForceDisabled", F);
        if (prop != null && prop.CanWrite) { prop.SetValue(p, value); return; }
        foreach (var m in t.GetMethods(F))
            if (m.Name.Contains("SetForceDisabled") && m.GetParameters().Length == 1)
            { m.Invoke(p, new object[] { value }); return; }
    }
}