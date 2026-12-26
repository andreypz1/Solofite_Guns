using System.Text;
using RedLoader;
using SonsSdk;
using SonsSdk.Attributes;
using Sons.Items.Core;
using TheForest.Utils;
using UnityEngine;

namespace SolafiteGuns;

// TEMP-проба разведки палки. F1-консоль: stickmat / stickprefabs. Под релизную чистку.
public static class StickProbe
{
    [DebugCommand("stickmat")]
    public static void Mat(string args)
    {
        try
        {
            var inv = LocalPlayer.Inventory;
            if (inv == null) { RLog.Msg("[StickProbe] load a world first"); return; }
            var data = ItemDatabaseManager.ItemById(392);
            if (data == null) { RLog.Msg("[StickProbe] ItemById(392)=null"); return; }
            RLog.Msg($"[StickProbe] item392 name={data._name} type={data._type} title={data._uiData._title} rightClick={data._uiData._rightClick}");
            RLog.Msg($"[StickProbe] prefabs held={(data._heldPrefab == null ? "null" : data._heldPrefab.name)} pickup={(data._pickupPrefab == null ? "null" : data._pickupPrefab.name)} prop={(data._propPrefab == null ? "null" : data._propPrefab.name)}");

            Transform root = null;
            foreach (var probeId in new[] { 392, 477, 380, 485, 422 })
            {
                var g = ItemTools.GetInventoryLayoutItemGroup(probeId);
                if (g == null) { RLog.Msg($"[StickProbe] mat group({probeId})=null"); continue; }
                RLog.Msg($"[StickProbe] group({probeId}) type={g.GetType().FullName} itemId={g._itemId} startDisabled={g._startDisabled} pos={g.transform.localPosition}");
                root = g.transform.parent;
                break;
            }
            if (root == null)
            {
                var lp = LocalPlayer.Transform;
                if (lp != null)
                    foreach (var t in lp.GetComponentsInChildren<Transform>(true))
                        if (t.name.IndexOf("LayoutGroups", StringComparison.OrdinalIgnoreCase) >= 0) { root = t; break; }
            }
            if (root == null) { RLog.Msg("[StickProbe] no mat root found"); return; }
            var path = root.name;
            for (var p = root.parent; p != null && path.Length < 200; p = p.parent) path = p.name + "/" + path;
            RLog.Msg($"[StickProbe] mat root path={path} children={root.childCount}");
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                RLog.Msg($"[StickProbe] mat[{i}] {c.name} pos={c.localPosition} active={c.gameObject.activeSelf}");
            }
        }
        catch (System.Exception e) { RLog.Msg("[StickProbe] " + e); }
    }

    [DebugCommand("stickprefabs")]
    public static void Prefabs(string args)
    {
        try
        {
            var data = ItemDatabaseManager.ItemById(392);
            if (data == null) { RLog.Msg("[StickProbe] ItemById(392)=null"); return; }
            var sb = new StringBuilder();
            DumpPrefab(sb, "held", data._heldPrefab);
            DumpPrefab(sb, "pickup", data._pickupPrefab);
            DumpPrefab(sb, "prop", data._propPrefab);
            RLog.Msg("[StickProbe] prefabs dump:\n" + sb);
        }
        catch (System.Exception e) { RLog.Msg("[StickProbe] " + e); }
    }

    private static void DumpPrefab(StringBuilder sb, string label, Transform prefab)
    {
        sb.AppendLine($"== {label}: {(prefab == null ? "null" : prefab.name)}");
        if (prefab == null) return;
        Tree(sb, prefab, 0);
    }

    private static void Tree(StringBuilder sb, Transform t, int depth)
    {
        if (depth > 6) return;
        var pad = new string(' ', depth * 2);
        sb.AppendLine($"{pad}{t.name} [layer={t.gameObject.layer} active={t.gameObject.activeSelf}]");
        foreach (var c in t.GetComponents<Component>())
        {
            if (c == null || c is Transform) continue;
            sb.AppendLine($"{pad}  comp: {c.GetIl2CppType().Name}");
            var ir = c.TryCast<ItemRenderable>();
            if (ir != null) sb.AppendLine($"{pad}    ItemRenderable._itemId={ir._itemId}");
            var r = c.TryCast<Renderer>();
            if (r == null) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) { sb.AppendLine($"{pad}    mat: <null>"); continue; }
                var sh = m.shader != null ? m.shader.name : "<no shader>";
                sb.AppendLine($"{pad}    mat: {m.name} | shader={sh} | goldAmount={m.HasProperty("_GoldAmount")}");
                foreach (var pn in new[] { "_GoldRevealMask", "_MaskMap", "_BaseColorMap", "_MainTex" })
                    if (m.HasProperty(pn))
                    {
                        var tex = m.GetTexture(pn);
                        sb.AppendLine($"{pad}      {pn}={(tex != null ? tex.name : "<none>")}");
                    }
            }
        }
        for (int i = 0; i < t.childCount; i++) Tree(sb, t.GetChild(i), depth + 1);
    }
}