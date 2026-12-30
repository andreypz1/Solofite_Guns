using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using RedLoader;
using UnityEngine;
using UnityEngine.Rendering;

namespace SolafiteGuns;

/// <summary>
/// Debug-only helper. F8 = dump renderers/materials of whatever is in the player's hands.
/// F9 = dump every loaded material whose name looks like solafite/gold/plating.
/// Output goes to the log AND to text files in the game's working directory.
/// </summary>
internal static class SolafiteDebug
{
    private const KeyCode DumpHeldKey = KeyCode.F8;
    private const KeyCode DumpMaterialsKey = KeyCode.F9;
    private const KeyCode GoldTestKey = KeyCode.F10;
    private const KeyCode TypesKey = KeyCode.F11;
    private const KeyCode HeldComponentsKey = KeyCode.F7;
    private const KeyCode TypeDetailsKey = KeyCode.F6;
    private const KeyCode PlaterKey = KeyCode.F5;
    private const KeyCode RenderablesKey = KeyCode.F4;
    private const KeyCode ItemsKey = KeyCode.F3;
    private const KeyCode MethodsKey = KeyCode.F2;
    private const KeyCode ShovelTestKey = KeyCode.PageDown;

    // Call this from your mod's OnUpdate().
    public static void Update()
    {
        Safe(BatteryDecor.Poll);
        Safe(PlatedWeapons.TickHeld);
        Safe(WorldSpawns.Poll);
        Safe(SpawnTools.Poll);
        Safe(SlotPose.Poll);
        Safe(RackDump.Poll);
        Safe(WeaponRacks.Poll);
        Safe(SkinningKnifeGate.Poll);
        Safe(StickSpecific.Poll);
        Safe(LogOnChange.Tick);
    }

    // ---------------------------------------------------------------- F10
    // Live test: turns the item in the player's hand fully gold by setting the
    // weapon shader's gold parameters on its (per-instance) material.
    private static void ApplyGoldTest()
    {
        var cam = Camera.main;
        if (cam == null) return;
        var root = cam.transform.root;

        int changed = 0;
        foreach (var r in root.GetComponentsInChildren<Renderer>(false))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!PathOf(r.transform, root).Contains("rightHandHeld")) continue;
            if (r.name.Contains("Glass") || r.name.Contains("Battery")) continue;

            foreach (var m in r.sharedMaterials)
            {
                if (m == null || !m.HasProperty("_GoldAmount")) continue;
                // Только per-instance: запись в ассетный материал утекает на все копии предмета
                // и переживает перезагрузку мира.
                if (!m.name.Contains("OnItemInstance")) continue;

                m.SetColor("_GoldAlbedo", new Color(0.821f, 0.701f, 0.430f, 0f));
                m.SetFloat("_GoldSmoothness", 0.81f);
                m.SetFloat("_GoldMetallness", 0.958f);
                m.SetTexture("_GoldRevealMask", Texture2D.whiteTexture);
                m.SetFloat("_GoldAmount", 1f);
                changed++;
                RLog.Msg($"[SolafiteDebug] Gold applied to {r.name} / {m.name}");
            }
        }

        if (changed == 0) RLog.Warning("[SolafiteDebug] Nothing to paint: no held per-instance (*OnItemInstance) material with _GoldAmount");
    }

    private static void Safe(Action action)
    {
        try { action(); }
        catch (Exception e) { RLog.Error("[SolafiteDebug] " + e); }
    }

    // ---------------------------------------------------------------- F8
    private static void DumpHeld()
    {
        var cam = Camera.main;
        if (cam == null)
        {
            RLog.Warning("[SolafiteDebug] Camera.main is null");
            return;
        }

        var root = cam.transform.root;
        var sb = new StringBuilder();
        sb.AppendLine($"Root: {root.name}");
        sb.AppendLine($"Time: {DateTime.Now}");
        sb.AppendLine();

        foreach (var r in root.GetComponentsInChildren<Renderer>(false))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;

            Mesh mesh = null;
            var smr = r.TryCast<SkinnedMeshRenderer>();
            if (smr != null) mesh = smr.sharedMesh;
            else
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null) mesh = mf.sharedMesh;
            }

            sb.AppendLine($"[{r.GetIl2CppType().Name}] {PathOf(r.transform, root)}");
            sb.AppendLine($"    mesh: {(mesh != null ? mesh.name : "<none>")}");

            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) { sb.AppendLine($"    slot {i}: <null>"); continue; }
                var shaderName = m.shader != null ? m.shader.name : "<no shader>";
                sb.AppendLine($"    slot {i}: {m.name} | shader: {shaderName} | id: {m.GetInstanceID()}");

                // For the held item only: print the gold/plating related properties.
                if (PathOf(r.transform, root).Contains("rightHandHeld"))
                    AppendProperties(sb, m, IsInteresting);
            }

            if (PathOf(r.transform, root).Contains("rightHandHeld"))
                AppendPropertyBlock(sb, r);
        }

        Save("SolafiteDump_Held.txt", sb.ToString());
    }

    // ---------------------------------------------------------------- F9
    private static void DumpSolafiteMaterials()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Time: {DateTime.Now}");
        sb.AppendLine();

        int found = 0;
        foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
        {
            if (m == null) continue;
            var n = m.name.ToLowerInvariant();
            if (!(n.Contains("solaf") || n.Contains("solof") || n.Contains("gold") || n.Contains("plat")))
                continue;

            found++;
            var shaderName = m.shader != null ? m.shader.name : "<no shader>";
            sb.AppendLine($"== {m.name} | shader: {shaderName} | id: {m.GetInstanceID()}");
            AppendProperties(sb, m);
            sb.AppendLine();
        }

        sb.Insert(0, $"Matches: {found}\n");
        Save("SolafiteDump_Materials.txt", sb.ToString());
    }

    private static bool IsInteresting(string name) =>
        name.StartsWith("_Gold") || name == "_BaseColorMap" || name == "_MaskMap" ||
        name == "_Metallic" || name == "_Smoothness";

    private static void AppendProperties(StringBuilder sb, Material m, Func<string, bool> filter = null)
    {
        var sh = m.shader;
        if (sh == null) return;

        int count = sh.GetPropertyCount();
        for (int i = 0; i < count; i++)
        {
            var name = sh.GetPropertyName(i);
            if (filter != null && !filter(name)) continue;
            switch (sh.GetPropertyType(i))
            {
                case ShaderPropertyType.Color:
                    sb.AppendLine($"    {name} (color) = {m.GetColor(name)}");
                    break;
                case ShaderPropertyType.Vector:
                    sb.AppendLine($"    {name} (vector) = {m.GetVector(name)}");
                    break;
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range:
                    sb.AppendLine($"    {name} (float) = {m.GetFloat(name)}");
                    break;
                case ShaderPropertyType.Texture:
                    var tex = m.GetTexture(name);
                    sb.AppendLine($"    {name} (texture) = {(tex != null ? tex.name : "<none>")}");
                    break;
            }
        }
    }

    // Per-renderer overrides (MaterialPropertyBlock) are NOT visible via material.GetFloat().
    // The game may store the "plated" state there, so print it for held items.
    private static void AppendPropertyBlock(StringBuilder sb, Renderer r)
    {
        var mpb = new MaterialPropertyBlock();
        r.GetPropertyBlock(mpb);
        if (mpb.isEmpty)
        {
            sb.AppendLine("    propertyBlock: <empty>");
            return;
        }

        sb.AppendLine("    propertyBlock: NOT empty");
        foreach (var n in new[] { "_GoldAmount", "_GoldSmoothness", "_GoldMetallness" })
            if (mpb.HasFloat(n)) sb.AppendLine($"        {n} (float) = {mpb.GetFloat(n)}");
        if (mpb.HasColor("_GoldAlbedo")) sb.AppendLine($"        _GoldAlbedo (color) = {mpb.GetColor("_GoldAlbedo")}");
        if (mpb.HasTexture("_GoldRevealMask"))
        {
            var t = mpb.GetTexture("_GoldRevealMask");
            sb.AppendLine($"        _GoldRevealMask (texture) = {(t != null ? t.name : "<none>")}");
        }
    }

    // ---------------------------------------------------------------- F11
    // Lists every type/member whose name contains one of the keywords (plating, gold, battery, taser ...).
    private static void DumpTypes()
    {
        var keys = new[] { "plat", "solafite", "solofite", "gold", "battery", "taser", "damagemultiplier", "butcher", "carcass", "harvest", "creepyarmor", "armourpiece", "skinning", "gutting", "shovel", "dig", "repair" };
        var skipAsm = new[] { "System", "mscorlib", "Microsoft", "Mono", "netstandard", "UnityEngine", "Unity.", "Il2CppSystem", "Harmony", "0Harmony" };
        var sb = new StringBuilder();
        int hits = 0;

        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var asmName = asm.GetName().Name;
            bool skip = false;
            foreach (var p in skipAsm) if (asmName.StartsWith(p)) { skip = true; break; }
            if (skip) continue;

            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            catch { continue; }

            foreach (var t in types)
            {
                if (t == null) continue;

                string typeName;
                try { typeName = t.FullName ?? t.Name; } catch { continue; }

                var members = new List<string>();
                try
                {
                    foreach (var mi in t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic |
                                                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                        if (NameMatches(mi.Name, keys)) members.Add($"{mi.MemberType} {mi.Name}");
                }
                catch { }

                if (!NameMatches(typeName, keys) && members.Count == 0) continue;

                hits++;
                string baseName = "";
                try { baseName = t.BaseType != null ? " : " + t.BaseType.Name : ""; } catch { }
                sb.AppendLine($"{asmName} :: {typeName}{baseName}");
                foreach (var m in members) sb.AppendLine($"    {m}");
            }
        }

        sb.Insert(0, $"Hits: {hits}\n");
        Save("SolafiteDump_Types.txt", sb.ToString());
    }

    private static bool NameMatches(string name, string[] keys)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("platform")) return false;
        foreach (var k in keys) if (n.Contains(k)) return true;
        return false;
    }

    // ---------------------------------------------------------------- F7
    // Lists every component on the item currently held (children of ".../NEWITEMS/<Item>Held").
    private static void DumpHeldComponents()
    {
        var cam = Camera.main;
        if (cam == null) return;
        var root = cam.transform.root;

        var sb = new StringBuilder();
        sb.AppendLine($"Time: {DateTime.Now}");
        sb.AppendLine();

        foreach (var t in root.GetComponentsInChildren<Transform>(false))
        {
            if (t == null || t.parent == null || t.parent.name != "NEWITEMS") continue;
            if (!t.gameObject.activeInHierarchy) continue;

            sb.AppendLine($"HELD ROOT: {PathOf(t, root)}");
            foreach (var c in t.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                sb.AppendLine($"    {PathOf(c.transform, t)} :: {c.GetIl2CppType().Name}");
            }
            sb.AppendLine();
        }

        Save("SolafiteDump_HeldComponents.txt", sb.ToString());
    }

    // ---------------------------------------------------------------- F6
    // Prints full member signatures of the item/plating/weapon related game types and their game base classes.
    private static void DumpTypeDetails()
    {
        var wanted = new HashSet<string>
        {
            "ItemInstance", "ItemInstanceModule", "ItemData",
            "ItemPlatingItemInstanceModule", "ItemPlatingSaveData",
            "ItemPlatingStructure", "GoldArmorPlatingStructure",
            "ItemPlatingRendererUpdater", "PlatingUpgradeModifierData",
            "ItemStorageHookPoint", "ItemStorageController",
            "InWorldLayoutItemGroup", "StructureStorage", "ItemHookPoint",
            "LayoutItemGroup`1", "InWorldLayoutItem", "LayoutItem", "ItemInstanceManager",
            "TaserStickWeaponController", "BatteryIndicator",
            "weaponInfo", "DamageController", "DamageNode", "MeleeWeaponData",
            "VolumeContainerItemInstanceModule",
            "MeleeWeaponController", "GenericMeleeWeaponController", "KnifeWeaponController",
            "VailActor", "VailActorNetworked", "PickUp", "LootSpawner",
            "ItemUtils", "SpawnPickupConfig", "ShovelAnimController", "DiggingTile", "DiggingTileGroup", "DiggingTileGrid", "BuriedCoffinController", "ActivateOnDigCount",
            "TerrainDigDetectionArea", "BuriedEnterHatchTrigger", "TerrainDigNode", "TerrainDigManager", "DiggingTile", "BuriedCoffinController", "ActivateOnDigCount",
            "RepairTool", "RepairToolWeaponController", "Structure", "StructureDestructionManager", "WallStructure", "FloorStructure", "BeamStructure", "RockStructureUtils", "PlayerSfx",
            "InventoryLayoutItemGroup", "InventoryProps", "PropDefinition", "HeldItemIdentifier", "ItemRenderable", "AssetReferenceRenderable", "CustomItemRenderable",
            "CoopPlayerRemoteSetup", "StickWeaponController"
        };
        var skipAsm = new[] { "System", "mscorlib", "Microsoft", "Mono", "netstandard", "UnityEngine", "Unity.", "Il2CppSystem", "Harmony", "0Harmony" };
        var sb = new StringBuilder();

        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var asmName = asm.GetName().Name;
            bool skip = false;
            foreach (var p in skipAsm) if (asmName.StartsWith(p)) { skip = true; break; }
            if (skip) continue;

            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            catch { continue; }

            foreach (var t in types)
            {
                if (t == null) continue;
                string name;
                try { name = t.Name; } catch { continue; }
                if (!wanted.Contains(name)) continue;

                string baseName = "";
                try { baseName = t.BaseType != null ? " : " + t.BaseType.FullName : ""; } catch { }
                sb.AppendLine($"{asmName} :: {t.FullName}{baseName}");

                AppendMembers(sb, t);

                // also the game's own base classes (where shared weapon / battery logic usually lives)
                try
                {
                    for (var bt = t.BaseType; bt != null; bt = bt.BaseType)
                    {
                        var ns = bt.Namespace ?? string.Empty;
                        if (ns.StartsWith("UnityEngine") || ns.StartsWith("Il2CppSystem") || ns.StartsWith("Il2CppInterop") || ns.StartsWith("System"))
                            break;
                        sb.AppendLine($"  -- inherited from {bt.FullName}");
                        AppendMembers(sb, bt);
                    }
                }
                catch (Exception e) { sb.AppendLine("    <base chain failed: " + e.Message + ">"); }

                sb.AppendLine();
            }
        }

        Save("SolafiteDump_TypeDetails.txt", sb.ToString());
    }

    // ---------------------------------------------------------------- F5
    // Dumps the state of every placed Weapon Plater: hook, layout group, and the group's object tree.
    private static void DumpPlater()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Time: {DateTime.Now}");
        sb.AppendLine();

        foreach (var plater in Resources.FindObjectsOfTypeAll<Sons.Gameplay.ItemPlatingStructure>())
        {
            if (plater == null || !plater.gameObject.activeInHierarchy) continue; // skip prefab assets
            if (plater.TryCast<Sons.Gameplay.GoldArmorPlatingStructure>() != null) continue;

            sb.AppendLine($"PLATER: {plater.name} at {plater.transform.position}");
            sb.AppendLine($"  HasPlacedItem={plater.HasPlacedItem()} PlacedItemIsPlated={plater.PlacedItemIsPlated()}");

            var valid = plater._validUpgradeableItems;
            if (valid != null)
            {
                var ids = new StringBuilder();
                for (int i = 0; i < valid.Count; i++) ids.Append(valid[i]).Append(' ');
                sb.AppendLine($"  validUpgradeableItems: {ids}");
            }

            var hook = plater._itemStorageHookPoint;
            if (hook == null) { sb.AppendLine("  hook: null"); continue; }

            sb.AppendLine($"  hook.IsAvailable={hook.IsAvailable()}");

            var templates = hook._itemLayoutGroups;
            if (templates != null)
            {
                sb.AppendLine($"  hook._itemLayoutGroups ({templates.Count}):");
                for (int i = 0; i < templates.Count; i++)
                {
                    var g = templates[i];
                    sb.AppendLine($"    [{i}] {(g != null ? g.name : "null")} maxAmount={(g != null ? g._maxAmount : -1)}");
                }
            }

            var grp = hook._layoutItemGroup;
            if (grp == null) { sb.AppendLine("  hook._layoutItemGroup: null"); continue; }

            sb.AppendLine($"  hook._layoutItemGroup: {grp.name} maxAmount={grp._maxAmount} count={grp.GetCurrentCount()} availableSpace={grp.GetAvailableSpace()}");
            var used = grp._layoutItemIndexesUsed;
            if (used != null)
            {
                var u = new StringBuilder();
                for (int i = 0; i < used.Count; i++) u.Append(used[i]).Append(' ');
                sb.AppendLine($"  layoutItemIndexesUsed: {u}");
            }

            DumpTransform(sb, grp.transform, 2, 0);
            sb.AppendLine();
        }

        Save("SolafiteDump_Plater.txt", sb.ToString());
    }

    private static void DumpTransform(StringBuilder sb, Transform t, int indent, int depth)
    {
        if (depth > 8) return;
        var pad = new string(' ', indent * 2);

        var comps = new StringBuilder();
        foreach (var c in t.GetComponents<Component>())
            if (c != null) comps.Append(c.GetIl2CppType().Name).Append(", ");
        sb.AppendLine($"{pad}{t.name} [active={t.gameObject.activeSelf}] {comps}");

        var mf = t.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null) sb.AppendLine($"{pad}  mesh: {mf.sharedMesh.name}");
        var r = t.GetComponent<Renderer>();
        if (r != null)
            foreach (var m in r.sharedMaterials)
                if (m != null) sb.AppendLine($"{pad}  material: {m.name} | {(m.shader != null ? m.shader.name : "<no shader>")}");

        for (int i = 0; i < t.childCount; i++)
            DumpTransform(sb, t.GetChild(i), indent + 1, depth + 1);
    }

    // ---------------------------------------------------------------- F4
    // How do items get their model? Dumps the baton's prefab trees and the ItemRenderable components
    // (with their property values) of the baton prefab and of the plater's live layout group.
    private static void DumpRenderables()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Time: {DateTime.Now}");
        sb.AppendLine();

        foreach (var def in PlatedWeapons.All)
        {
            var data = def.Data;
            if (data == null) continue;
            sb.AppendLine($"##### {def.Label} (id {def.Id})");
            var labels = new[] { "_propPrefab", "_pickupPrefab", "_heldPrefab", "_pickupBundlePrefab" };
            var prefabs = new[] { data._propPrefab, data._pickupPrefab, data._heldPrefab, data._pickupBundlePrefab };
            for (int i = 0; i < prefabs.Length; i++)
            {
                sb.AppendLine($"== ItemData.{labels[i]}: {(prefabs[i] != null ? prefabs[i].name : "null")}");
                if (prefabs[i] == null) continue;

                DumpTransform(sb, prefabs[i], 1, 0);
                foreach (var ir in prefabs[i].GetComponentsInChildren<Sons.Items.Core.ItemRenderable>(true))
                {
                    sb.AppendLine($"  ItemRenderable on '{PathOf(ir.transform, prefabs[i])}':");
                    DumpProps(sb, ir, "      ");
                }
            }
        }

        sb.AppendLine();
        sb.AppendLine("== PLATER layout groups");
        foreach (var plater in Resources.FindObjectsOfTypeAll<Sons.Gameplay.ItemPlatingStructure>())
        {
            if (plater == null || !plater.gameObject.activeInHierarchy) continue;
            var grp = plater._itemStorageHookPoint != null ? plater._itemStorageHookPoint._layoutItemGroup : null;
            if (grp == null) { sb.AppendLine("  no current layout group"); continue; }

            sb.AppendLine($"  group '{grp.name}' _itemId={grp._itemId} _itemData={(grp._itemData != null ? grp._itemData.Name : "null")}");
            foreach (var ir in grp.GetComponentsInChildren<Sons.Items.Core.ItemRenderable>(true))
            {
                sb.AppendLine($"  ItemRenderable on '{PathOf(ir.transform, grp.transform)}':");
                DumpProps(sb, ir, "      ");
            }
        }

        Save("SolafiteDump_Renderables.txt", sb.ToString());
    }

    private static void DumpProps(StringBuilder sb, object obj, string pad)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        // Walk up through the game's own base classes (stop at Unity / Il2Cpp / System types).
        for (var t = obj.GetType(); t != null; t = t.BaseType)
        {
            var ns = t.Namespace ?? string.Empty;
            if (ns.StartsWith("UnityEngine") || ns.StartsWith("Il2CppSystem") || ns.StartsWith("Il2CppInterop") || ns.StartsWith("System"))
                break;

            sb.AppendLine($"{pad}-- {t.FullName}");
            foreach (var pi in t.GetProperties(flags))
            {
                if (pi.GetIndexParameters().Length > 0 || pi.Name.StartsWith("NativeFieldInfoPtr")) continue;

                string value;
                try
                {
                    var v = pi.GetValue(obj);
                    if (v == null) value = "null";
                    else if (v is UnityEngine.Object uo) value = $"{v.GetType().Name} '{uo.name}'";
                    else if (v is string || v.GetType().IsPrimitive || v.GetType().IsEnum) value = v.ToString();
                    else value = v.GetType().Name;
                }
                catch (Exception e) { value = "<" + e.GetType().Name + ">"; }

                sb.AppendLine($"{pad}{pi.PropertyType.Name} {pi.Name} = {value}");
            }
        }
    }

    private static void AppendMembers(StringBuilder sb, Type t)
    {
        try
        {
            foreach (var mi in t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic |
                                            BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                var n = mi.Name;
                if (n.StartsWith("NativeFieldInfoPtr") || n.StartsWith("NativeMethodInfoPtr") ||
                    n.StartsWith("NativeClassPtr") || n.StartsWith("get_") || n.StartsWith("set_"))
                    continue;
                if (mi is MethodInfo method)
                {
                    var sig = new StringBuilder();
                    try
                    {
                        foreach (var prm in method.GetParameters())
                        {
                            if (sig.Length > 0) sig.Append(", ");
                            sig.Append($"{prm.ParameterType.Name} {prm.Name}");
                        }
                    }
                    catch { sig.Append("?"); }
                    sb.AppendLine($"    {mi.MemberType}: {method.ReturnType.Name} {method.Name}({sig})");
                    try
                    {
                        foreach (var attr in method.GetCustomAttributesData())
                            sb.AppendLine($"        [attr] {attr}");
                    }
                    catch { }
                }
                else
                {
                    sb.AppendLine($"    {mi.MemberType}: {mi}");
                }
            }
        }
        catch (Exception e) { sb.AppendLine("    <members failed: " + e.Message + ">"); }
    }

    // ---------------------------------------------------------------- F3
    // Every ItemData of the game: id and name (to find ids of skins, armor pieces, etc.).
    private static void DumpItems()
    {
        var list = new List<string>();
        foreach (var d in Resources.FindObjectsOfTypeAll<Sons.Items.Core.ItemData>())
            if (d != null) list.Add($"{d.Id,6}  {d.Name}");

        list.Sort();
        var sb = new StringBuilder();
        sb.AppendLine($"{list.Count} items");
        foreach (var line in list) sb.AppendLine(line);

        Save("SolafiteDump_Items.txt", sb.ToString());
    }

    // ---------------------------------------------------------------- F2
    // Methods (with full signatures) whose names suggest spawning items / loot or butchering,
    // to find where the game decides what a butchered body drops.
    private static void DumpMethods()
    {
        var keys = new[]
        {
            "spawnpickup", "spawnitem", "createpickup", "spawnloot", "droploot", "lootdrop", "loot",
            "dismember", "butcher", "carcass", "carve", "corpse", "skinn", "gutt", "cutopen", "harvest",
            "spawnresult", "givereward", "additem", "dig", "shovel", "terrain", "hole", "excav", "repair"
        };
        var skipAsm = new[] { "System", "mscorlib", "Microsoft", "Mono", "netstandard", "UnityEngine", "Unity.", "Il2CppSystem", "Harmony", "0Harmony" };
        var sb = new StringBuilder();
        int hits = 0;

        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var asmName = asm.GetName().Name;
            bool skip = false;
            foreach (var p in skipAsm) if (asmName.StartsWith(p)) { skip = true; break; }
            if (skip) continue;

            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            catch { continue; }

            foreach (var t in types)
            {
                if (t == null) continue;

                var lines = new List<string>();
                try
                {
                    foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
                                                   BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    {
                        var name = m.Name;
                        if (name.StartsWith("get_") || name.StartsWith("set_") || name.StartsWith("NativeMethodInfoPtr")) continue;
                        if (NameMatches(name, keys)) lines.Add(m.ToString());
                    }
                }
                catch { }

                if (lines.Count == 0) continue;

                string typeName;
                try { typeName = t.FullName ?? t.Name; } catch { continue; }

                hits += lines.Count;
                sb.AppendLine($"{asmName} :: {typeName}");
                foreach (var l in lines) sb.AppendLine("    " + l);
            }
        }

        sb.Insert(0, $"Methods: {hits}\n");
        Save("SolafiteDump_Methods.txt", sb.ToString());
    }

    // ---------------------------------------------------------------- utils
    private static string PathOf(Transform t, Transform root)
    {
        var path = t.name;
        while (t.parent != null && t != root)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }

    private static void Save(string fileName, string text)
    {
        var full = Path.Combine(Directory.GetCurrentDirectory(), fileName);
        File.WriteAllText(full, text);
        RLog.Msg($"[SolafiteDebug] Wrote {full}");
    }
    private static void DumpShovelVisuals()
    {
        var cam = Camera.main;
        if (cam == null) return;
        var root = cam.transform.root;
        var sb = new StringBuilder();
        sb.AppendLine($"Time: {DateTime.Now}");
        Material mat = null;
        foreach (var r in root.GetComponentsInChildren<Renderer>(false))
        {
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            if (!PathOf(r.transform, root).Contains("ShovelHeld")) continue;
            var mf = r.GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : null;
            sb.AppendLine($"[{r.name}]");
            if (mesh != null)
            {
                sb.AppendLine($"    mesh={mesh.name} isReadable={mesh.isReadable}");
                try { sb.AppendLine($"    uv={mesh.uv.Length} tris={mesh.triangles.Length} subMeshes={mesh.subMeshCount}"); }
                catch (Exception e) { sb.AppendLine($"    uv/tris failed: {e.GetType().Name}"); }
            }
            foreach (var m in r.sharedMaterials)
                if (m != null && m.HasProperty("_GoldAmount") && m.name.Contains("OnItemInstance")) mat = m;
        }
        if (mat == null) { sb.AppendLine("no per-instance (*OnItemInstance) _GoldAmount material under ShovelHeld"); Save("SolafiteDump_ShovelVisuals.txt", sb.ToString()); return; }
        if (mat.GetFloat("_GoldAmount") > 0.5f)
        {
            mat.SetFloat("_GoldAmount", 0f);
            sb.AppendLine("gold cleared");
            Save("SolafiteDump_ShovelVisuals.txt", sb.ToString());
            return;
        }
        var src = mat.HasProperty("_MaskMap") ? mat.GetTexture("_MaskMap") : null;
        if (src == null) { sb.AppendLine("no _MaskMap"); Save("SolafiteDump_ShovelVisuals.txt", sb.ToString()); return; }
        var rt = RenderTexture.GetTemporary(512, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var prev = RenderTexture.active;
        Texture2D mask = null;
        try
        {
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            mask = new Texture2D(512, 512, TextureFormat.RGBA32, false, true);
            mask.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
            var px = mask.GetPixels32();
            int white = 0;
            for (int i = 0; i < px.Length; i++)
            {
                float t = Mathf.Clamp01((px[i].r / 255f - 0.35f) / 0.3f);
                byte v = (byte)(t * t * (3f - 2f * t) * 255f);
                px[i] = new Color32(v, v, v, v);
                if (v > 127) white++;
            }
            mask.SetPixels32(px);
            mask.Apply(false, false);
            mask.hideFlags = HideFlags.HideAndDontSave;
            sb.AppendLine($"mask from '{src.name}': {100f * white / px.Length:0.#}% metal");
        }
        finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); }
        if (mask != null)
        {
            mat.SetTexture("_GoldRevealMask", mask);
            mat.SetColor("_GoldAlbedo", new Color(0.821f, 0.701f, 0.430f, 0f));
            mat.SetFloat("_GoldSmoothness", 0.81f);
            mat.SetFloat("_GoldMetallness", 0.958f);
            mat.SetFloat("_GoldAmount", 1f);
            sb.AppendLine("metallic mask applied: take a screenshot of the shovel");
        }
        Save("SolafiteDump_ShovelVisuals.txt", sb.ToString());
    }
}