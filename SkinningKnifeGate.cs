using System.Reflection;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Gameplay;
using UnityEngine;

namespace SolafiteGuns;

/// <summary>
/// Гейт промпта разделки: без ножа прячем подсказку и ставим ForceDisabled, с ножом возвращаем.
/// Кэши: коллайдер -> актор (иерархия статична), и желаемое состояние на пикап.
/// </summary>
internal static class SkinningKnifeGate
{
    private static float _next;
    private static bool _hasKnife;
    private static float _knifeAt;
    private static float _nextPrune;

    private sealed class ActorRef { public Collider Col; public VailActor Actor; }
    private static readonly System.Collections.Generic.Dictionary<System.IntPtr, ActorRef> _actors = new();
    private static readonly System.Collections.Generic.HashSet<System.IntPtr> _seen = new();

    private sealed class GateState { public PickUp Pickup; public bool Blocked; public float At; }
    private static readonly System.Collections.Generic.Dictionary<System.IntPtr, GateState> _states = new();

    private sealed class ForceSetter { public PropertyInfo Prop; public MethodInfo Method; }
    private static readonly System.Collections.Generic.Dictionary<System.Type, ForceSetter> _setters = new();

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

        _seen.Clear();
        for (int i = 0; i < hits.Length; i++)
        {
            var c = hits[i];
            if (c == null) continue;

            // Иерархия трупа статична: подъём к актору кэшируем, включая отрицательный результат.
            var ptr = c.Pointer;
            if (!_actors.TryGetValue(ptr, out var ar) || ar.Col == null)
            {
                ar = new ActorRef { Col = c, Actor = c.GetComponentInParent<VailActor>() };
                _actors[ptr] = ar;
            }

            var actor = ar.Actor;
            if (actor == null || !actor._isDead) continue;   // свежесть смерти проверяем каждый раз
            if (!_seen.Add(actor.Pointer)) continue;

            foreach (var p in actor.GetComponentsInChildren<PickUp>(true))
            {
                if (p == null || !p.name.Contains("SkinningPickupHelper")) continue;
                Apply(p, block);
            }
        }

        if (Time.unscaledTime >= _nextPrune)
        {
            _nextPrune = Time.unscaledTime + 30f;
            Prune();
        }
    }

    private static void Apply(PickUp p, bool block)
    {
        var ptr = p.Pointer;
        // Не дёргаем рефлексию, если состояние то же. Раз в 5 с переподтверждаем —
        // игра может сбросить флаг сама.
        if (_states.TryGetValue(ptr, out var st) && st.Pickup != null &&
            st.Blocked == block && Time.unscaledTime - st.At < 5f) return;

        _states[ptr] = new GateState { Pickup = p, Blocked = block, At = Time.unscaledTime };

        SetForceDisabled(p, block);
        var gui = p.transform.Find("_PickupGui_");
        if (gui != null && gui.gameObject.activeSelf == block)
            gui.gameObject.SetActive(!block);
        LogOnChange.Log($"skinGate {ptr}", block ? "blocked" : "open");
    }

    private static void Prune()
    {
        var dead = new System.Collections.Generic.List<System.IntPtr>();
        foreach (var kv in _actors) if (kv.Value.Col == null) dead.Add(kv.Key);
        for (int i = 0; i < dead.Count; i++) _actors.Remove(dead[i]);
        dead.Clear();
        foreach (var kv in _states) if (kv.Value.Pickup == null) dead.Add(kv.Key);
        for (int i = 0; i < dead.Count; i++) _states.Remove(dead[i]);
    }

    private static void SetForceDisabled(PickUp p, bool value)
    {
        var t = p.GetType();
        if (!_setters.TryGetValue(t, out var s))
        {
            s = new ForceSetter();
            const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var prop = t.GetProperty("ForceDisabled", F);
            if (prop != null && prop.CanWrite) s.Prop = prop;
            else
            {
                foreach (var m in t.GetMethods(F))
                    if (m.Name.Contains("SetForceDisabled") && m.GetParameters().Length == 1) { s.Method = m; break; }
            }
            _setters[t] = s;
            if (s.Prop == null && s.Method == null)
                RLog.Warning($"[SkinGate] no ForceDisabled property/setter on {t.Name}");
        }

        if (s.Prop != null) s.Prop.SetValue(p, value);
        else if (s.Method != null) s.Method.Invoke(p, new object[] { value });
    }

    public static void ResetWorld()
    {
        _actors.Clear(); _seen.Clear(); _states.Clear();
        _hasKnife = false; _knifeAt = 0f; _next = 0f; _nextPrune = 0f;
    }
}