using System;
using System.IO;
using System.Reflection;
using System.Text;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using UnityEngine;
using System.Runtime.InteropServices;

namespace SolafiteGuns;

/// <summary>
/// F1: live storages + rack-ish types + ItemData comparison.
/// PageUp: the weapon rack itself.
/// F12: nearest dead body, real component names, and every game type with "skin" in its name.
/// </summary>
internal static class RackDump
{
    public static void Poll()
    {
    }

    private static void Safe(Action a)
    {
        try { a(); } catch (Exception e) { RLog.Error("[RackDump] " + e); }
    }

    // ---------------------------------------------------------------- F12
    private static void DumpCorpseAndSkin()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Time: {DateTime.Now}");
        sb.AppendLine("===== UI PROMPTS CURRENTLY SHOWN (IsActive = True)");

        int shown = 0;
        foreach (var mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
        {
            if (mb == null || !mb.gameObject.scene.IsValid() || !mb.gameObject.activeInHierarchy) continue;
            var name = TypeName(mb);
            if (!name.Contains("LinkUiElement")) continue;
            var wt = FindWrapper(name);
            if (wt == null) continue;

            object typed = null;
            try { typed = System.Activator.CreateInstance(wt, mb.Pointer); } catch { continue; }
            bool visible = false;
            try
            {
                var p = wt.GetProperty("IsActive");
                if (p != null) visible = (bool)p.GetValue(typed);
            }
            catch { }
            if (!visible) continue;

            shown++;
            sb.AppendLine($"SHOWN '{PathOf(mb.transform)}'");
            DumpProps(sb, typed, "    ");

            // walk up to the object that owns this prompt, printing its game components
            for (var t = mb.transform.parent; t != null; t = t.parent)
            {
                foreach (var c in t.GetComponents<Component>())
                {
                    if (c == null || c is Transform) continue;
                    var cn = TypeName(c);
                    if (!(cn.StartsWith("Sons") || cn.StartsWith("TheForest") || cn.StartsWith("Endnight"))) continue;
                    sb.AppendLine($"    owner '{t.name}' : {cn}");
                    var cwt = FindWrapper(cn);
                    if (cwt == null) continue;
                    object ct = null;
                    try { ct = System.Activator.CreateInstance(cwt, c.Pointer); } catch { }
                    if (ct != null) DumpProps(sb, ct, "        ");
                }
                if (t.parent == null || t.name.Contains("(Clone)")) break;
            }
            sb.AppendLine();
        }
        sb.AppendLine($"({shown} prompts shown)");

        var full = Path.Combine(Directory.GetCurrentDirectory(), "SolafiteDump_Corpse.txt");
        File.WriteAllText(full, sb.ToString());
        RLog.Msg($"[RackDump] Wrote {full} ({shown} prompts)");
    }

    private static void Walk(StringBuilder sb, Transform t, int depth, System.Collections.Generic.HashSet<string> seen)
    {
        if (depth > 8) return;
        foreach (var c in t.GetComponents<Component>())
        {
            if (c == null || c is Transform) continue;
            var name = TypeName(c);
            if (!(name.StartsWith("Sons") || name.StartsWith("Endnight") || name.StartsWith("TheForest"))) continue;

            sb.AppendLine($"{new string(' ', depth * 2)}{t.name} : {name}");
            var wt = FindWrapper(name);
            if (wt == null) { sb.AppendLine("    (no managed wrapper found)"); continue; }

            object typed = null;
            try { typed = System.Activator.CreateInstance(wt, c.Pointer); } catch { }
            if (typed != null) DumpProps(sb, typed, "    ");

            if (seen.Add(name))
            {
                sb.AppendLine("    ---- MEMBERS ----");
                AppendMembers(sb, wt);
                for (var bt = wt.BaseType; bt != null; bt = bt.BaseType)
                {
                    var bns = bt.Namespace ?? "";
                    if (bns.StartsWith("UnityEngine") || bns.StartsWith("Il2Cpp") || bns.StartsWith("System")) break;
                    sb.AppendLine($"    ---- inherited from {bt.FullName} ----");
                    AppendMembers(sb, bt);
                }
            }
            sb.AppendLine();
        }
        for (int i = 0; i < t.childCount; i++) Walk(sb, t.GetChild(i), depth + 1, seen);
    }

    // Real il2cpp type name via the raw API - no interop extension methods involved.
    private static string TypeName(Component c)
    {
        try
        {
            var klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(c.Pointer);
            if (klass == System.IntPtr.Zero) return c.GetType().Name;
            var ns = Marshal.PtrToStringAnsi(Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_namespace(klass)) ?? "";
            var nm = Marshal.PtrToStringAnsi(Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name(klass)) ?? "";
            return ns.Length > 0 ? ns + "." + nm : nm;
        }
        catch { return c.GetType().Name; }
    }
    // ---------------------------------------------------------------- F1 (unchanged)
    private static void Dump()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Time: {DateTime.Now}");
        sb.AppendLine();
        sb.AppendLine("===== LIVE ItemStorageController OBJECTS");
        foreach (var c in Resources.FindObjectsOfTypeAll<ItemStorageController>())
        {
            if (c == null || !c.gameObject.scene.IsValid()) continue;
            sb.AppendLine($"CONTROLLER '{PathOf(c.transform)}' active={c.gameObject.activeInHierarchy}");
            var hooks = c._hookPoints;
            if (hooks != null)
                for (int i = 0; i < hooks.Count; i++)
                {
                    var h = hooks[i];
                    if (h == null) continue;
                    var hg = h._itemLayoutGroups;
                    sb.AppendLine($"  hook '{h.name}' templates={(hg != null ? hg.Count.ToString() : "null")}");
                    if (hg != null)
                        for (int j = 0; j < hg.Count; j++)
                        {
                            var g = hg[j];
                            sb.AppendLine($"    [{j}] {(g != null ? g.name : "null")} itemId={(g != null ? g._itemId : -1)}");
                        }
                }
            sb.AppendLine();
        }
        sb.AppendLine("===== LIVE StructureStorage OBJECTS");
        foreach (var s in Resources.FindObjectsOfTypeAll<StructureStorage>())
        {
            if (s == null || !s.gameObject.scene.IsValid()) continue;
            sb.AppendLine($"STORAGE '{PathOf(s.transform)}' slotIndex={s.StorageSlotIndex} " +
                          $"validateCallback={(s.ValidateItemPlacementCallback != null)}");
            sb.AppendLine("  components: " + Components(s.gameObject));
        }
        var full = Path.Combine(Directory.GetCurrentDirectory(), "SolafiteDump_Racks.txt");
        File.WriteAllText(full, sb.ToString());
        RLog.Msg("[RackDump] Wrote " + full);
    }

    // ---------------------------------------------------------------- PageUp (unchanged)
    private static void DumpWeaponRack()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Time: {DateTime.Now}");
        Transform root = null;
        foreach (var s in Resources.FindObjectsOfTypeAll<StructureStorage>())
        {
            if (s == null || !s.gameObject.scene.IsValid()) continue;
            if (!PathOf(s.transform).Contains("WeaponRack")) continue;
            var r = s.transform;
            while (r != null && !r.name.Contains("WeaponRackStructure")) r = r.parent;
            root = r != null ? r : s.transform;
            break;
        }
        if (root == null) sb.AppendLine("no WeaponRackStructure nearby");
        else
        {
            sb.AppendLine($"RACK ROOT '{root.name}'");
            Tree(sb, root, 0);
        }
        var full = Path.Combine(Directory.GetCurrentDirectory(), "SolafiteDump_WeaponRack.txt");
        File.WriteAllText(full, sb.ToString());
        RLog.Msg("[RackDump] Wrote " + full);
    }

    // ---------------------------------------------------------------- shared helpers
    private static string Components(GameObject go)
    {
        var text = "";
        foreach (var c in go.GetComponents<Component>())
            if (c != null) text += TypeName(c) + ", ";
        return text;
    }

    private static string Str(Func<string> f)
    {
        try { return f() ?? "null"; } catch { return "?"; }
    }

    private static void AppendMembers(StringBuilder sb, Type t)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                                   BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        try
        {
            foreach (var mi in t.GetMembers(flags))
            {
                var n = mi.Name;
                if (n.StartsWith("NativeFieldInfoPtr") || n.StartsWith("NativeMethodInfoPtr") ||
                    n.StartsWith("NativeClassPtr") || n.StartsWith("get_") || n.StartsWith("set_")) continue;
                if (mi is MethodInfo m)
                {
                    var sig = "";
                    try
                    {
                        foreach (var p in m.GetParameters())
                        {
                            if (sig.Length > 0) sig += ", ";
                            sig += $"{p.ParameterType.Name} {p.Name}";
                        }
                    }
                    catch { sig = "?"; }
                    sb.AppendLine($"    {m.ReturnType.Name} {m.Name}({sig})");
                }
                else sb.AppendLine($"    {mi.MemberType}: {mi}");
            }
        }
        catch (Exception e) { sb.AppendLine("    <members failed: " + e.Message + ">"); }
    }

    private static string PathOf(Transform t)
    {
        var path = t.name;
        while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }

    private static void Tree(StringBuilder sb, Transform t, int depth)
    {
        if (depth > 6) return;
        sb.AppendLine($"{new string(' ', depth * 2)}{t.name} [active={t.gameObject.activeSelf}] {Components(t.gameObject)}");
        for (int i = 0; i < t.childCount; i++) Tree(sb, t.GetChild(i), depth + 1);
    }
    private static System.Collections.Generic.Dictionary<string, Type> _wrapperMap;

    // il2cpp type name -> managed wrapper Type (wrappers keep the game's namespace and name)
    private static Type FindWrapper(string fullName)
    {
        if (_wrapperMap == null)
        {
            _wrapperMap = new System.Collections.Generic.Dictionary<string, Type>();
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch { continue; }
                foreach (var t in types)
                {
                    if (t == null) continue;
                    try { if (t.FullName != null) _wrapperMap[t.FullName] = t; } catch { }
                }
            }
        }
        return _wrapperMap.TryGetValue(fullName, out var found) ? found : null;
    }

    private static void DumpProps(StringBuilder sb, object obj, string pad)
    {
        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic |
                               BindingFlags.Instance | BindingFlags.DeclaredOnly;
        for (var t = obj.GetType(); t != null; t = t.BaseType)
        {
            var ns = t.Namespace ?? "";
            if (ns.StartsWith("UnityEngine") || ns.StartsWith("Il2Cpp") || ns.StartsWith("System")) break;
            foreach (var pi in t.GetProperties(F))
            {
                if (pi.GetIndexParameters().Length > 0 || pi.Name.StartsWith("NativeFieldInfoPtr")) continue;
                if (!(pi.PropertyType == typeof(string) || pi.PropertyType.IsPrimitive || pi.PropertyType.IsEnum)) continue;
                string v;
                try { var o = pi.GetValue(obj); v = o != null ? o.ToString() : "null"; }
                catch (System.Exception e) { v = "<" + e.GetType().Name + ">"; }
                sb.AppendLine($"{pad}{pi.Name} = {v}");
            }
        }
    }
}