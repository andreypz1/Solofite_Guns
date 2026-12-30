using System.Collections.Generic;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using UnityEngine;

namespace SolafiteGuns;

/// <summary>
/// One weapon that this mod makes platable in the Weapon Plater. To add a weapon, add a definition
/// to <see cref="PlatedWeapons.All"/>; the generic logic below does the rest.
/// </summary>
internal sealed class WeaponDef
{
    public string Label;                 // used in log lines and for the name of the layout slot
    public string NameKey;               // part of ItemData.Name (case-insensitive); an exact match wins
    public string LayoutDonorKey;        // часть имени слота станка, который копируем под это оружие
    public string RackDonorKey;          // донор слота стеллажа; если пусто — берётся LayoutDonorKey
    public float DamageBonus;            // 0.30 = +30 % once plated
    public string[] SkipRenderers = new string[0]; // renderers whose name contains one of these are never painted

    // true: keep the model's own gold reveal mask, so only the parts the model marks as metal turn gold
    // (e.g. just the blade of a knife); false: all-white mask, the whole body turns gold.
    public bool UseOwnGoldMask;

    // true: when the model has no gold mask of its own, build one from the metallic channel of its
    // _MaskMap (metal parts such as a blade become gold, rubber / plastic parts stay as they are)
    public bool GenerateMaskFromMetallic;
    // Paint only per-instance materials (name contains "OnItemInstance"); skips asset materials
    // (global leak) and foreign materials like the dig dirt's Sons/Uber (no _GoldRevealMask).
    public bool InstanceMaterialsOnly;

    // true: готовится и красится общим путём, но в станок не пускаем и слот там не создаём
    public bool NoPlaterSlot;

    // Pose of the model inside the plater slot, applied on top of the slot's own pose.
    public string SlotModelName;                 // name of the loaded model object, e.g. "CombatKnife(Clone)"
    public Vector3 SlotEuler = Vector3.zero;     // extra rotation, degrees
    public Vector3 SlotOffset = Vector3.zero;    // extra position, in the slot item's local space
                                                 // The plater slot (donor) lies flat; the rack hangs upright. Separate poses per context.
    public Vector3 RackEuler = Vector3.zero;
    public Vector3 RackOffset = Vector3.zero;

    public Texture2D GeneratedMask;              // cache of the generated mask
    public bool MaskFailed;

    // Chance (0..1) that skinning a body with this weapon yields one extra item once it is plated.
    public float SkinningBonusChance;

    // Name of the separate model the game shows in the hand during a gathering animation (skinning);
    // it is painted gold too while the weapon in hand is plated.
    public string AnimationModelName;

    // What we know about the weapon in the player's hand (updated by ApplyGold / TickHeld).
    public Transform HeldModel;
    public bool HeldPlated;
    public float HeldLastActive = -1000f;

    // filled in at runtime
    public int Id = -1;
    public ItemData Data;
    public bool Prepared;
}

internal static class PlatedWeapons
{
    // ----------------------------------------------------------------------------------------
    // The weapons. Add new ones here.
    // ----------------------------------------------------------------------------------------
    public static readonly WeaponDef Baton = new WeaponDef
    {
        Label = "Baton",
        NameKey = "taser",
        LayoutDonorKey = "CraftedClub",
        DamageBonus = 0.30f,
        SkipRenderers = new[] { "Glass", "Battery" },
        InstanceMaterialsOnly = true,
        SlotModelName = "TaserStick(Clone)",
        RackEuler = Vector3.zero,
        RackOffset = Vector3.zero,
    };

    public static readonly WeaponDef Knife = new WeaponDef
    {
        Label = "Knife",
        NameKey = "knife",
        LayoutDonorKey = "Machete",
        DamageBonus = 0.30f, // +30 % damage once plated
        UseOwnGoldMask = true, // only the blade should turn gold, the handle stays as it is
        GenerateMaskFromMetallic = true, // the knife has no gold mask: build one from its metallic map
        InstanceMaterialsOnly = true,
        SkinningBonusChance = 0.5f,      // plated knife: 50 % chance of one extra item when skinning
        AnimationModelName = "CombatKnifeSkinning(Clone)", // the knife shown during the skinning animation
        SlotModelName = "CombatKnife(Clone)",
        SlotEuler = new Vector3(90f, 0f, 0f),       // tuned in the game: the knife hangs upright in the slot
        SlotOffset = new Vector3(0f, 0f, 0.03f),
        RackEuler = new Vector3(90f, 0f, 0f),
        RackOffset = new Vector3(0f, 0f, 0.03f),
    };
    public static readonly WeaponDef Shovel = new WeaponDef
    {
        Label = "Shovel",
        NameKey = "shovel",
        LayoutDonorKey = "Pickaxe",
        DamageBonus = 0.30f,
        UseOwnGoldMask = false,          // whole body, like the baton
        GenerateMaskFromMetallic = false,
        InstanceMaterialsOnly = true,    // never touch asset / dirt materials
        SkipRenderers = new[] { "DirtPile", "Cylinder" },
        SlotModelName = "Shovel(Clone)",
        SlotEuler = new Vector3(-90f, -5f, 0f),
        SlotOffset = new Vector3(0f, -0.29f, 0.04f),
        RackEuler = new Vector3(0f, 0f, 5f),
        RackOffset = new Vector3(0f, 0f, -0.01f),
    };
    public static readonly WeaponDef Repair = new WeaponDef
    {
        Label = "Repair",
        NameKey = "repair",
        LayoutDonorKey = "CraftedClub",
        DamageBonus = 0f, // только ремонтный баф, урон не трогаем
        UseOwnGoldMask = false,
        GenerateMaskFromMetallic = false,
        InstanceMaterialsOnly = true,
        SkipRenderers = new[] { "BranchAB", "CraftedAxeRopes" },
        SlotModelName = "RepairTool(Clone)",
        SlotEuler = new Vector3(-5f, 0f, 0f),
        SlotOffset = new Vector3(0f, 0.17f, -0.01f),
    };
    // Улучшенная палка: отдельный предмет (клон 392), покрыт по факту существования.
    public static readonly WeaponDef UpgradedStick = new WeaponDef
    {
        Label = "UpgradedStick",
        NameKey = "upgradedstick",
        LayoutDonorKey = "CraftedClub",
        RackDonorKey = "RepairTool",
        DamageBonus = 0.30f,
        UseOwnGoldMask = false,
        GenerateMaskFromMetallic = false,
        InstanceMaterialsOnly = true,
        NoPlaterSlot = true,
        SlotModelName = "Stick(Clone)",
        SlotEuler = new Vector3(-95f, 5f, 0f),
        SlotOffset = new Vector3(0f, 0.13f, -0.01f),
        RackEuler = new Vector3(90f, -25f, 0f),
        RackOffset = new Vector3(-0.02f, -0.04f, 0.01f),
    };

    // Обычная палка: вход станка + слот оружейного стеллажа (в All).
    public static readonly WeaponDef StickInput = new WeaponDef
    {
        Label = "Stick",
        NameKey = "stick",
        LayoutDonorKey = "CraftedClub",
        RackDonorKey = "RepairTool",
        DamageBonus = 0f,
        UseOwnGoldMask = false,
        GenerateMaskFromMetallic = false,
        InstanceMaterialsOnly = true,
        SlotModelName = "Stick(Clone)",
        SlotEuler = new Vector3(-95f, 5f, 0f),      // выкручено в игре
        SlotOffset = new Vector3(0f, 0.13f, -0.01f),
        RackEuler = new Vector3(90f, -25f, 0f),
        RackOffset = new Vector3(-0.02f, -0.04f, 0.01f),
    };

    public static readonly WeaponDef[] All = { Baton, Knife, Shovel, Repair, UpgradedStick, StickInput };

    private static readonly Dictionary<int, WeaponDef> ById = new Dictionary<int, WeaponDef>();
    private static float _nextPrepare;
    private static readonly List<ItemPlatingStructure> _platers = new List<ItemPlatingStructure>();

    // Список наполняет Awake-хук, чтобы Prepare не сканировал сцену второй раз.
    internal static void TrackPlater(ItemPlatingStructure s)
    {
        if (s == null || s.gameObject == null || !s.gameObject.scene.IsValid()) return;
        if (s.TryCast<GoldArmorPlatingStructure>() != null) return;
        for (int i = _platers.Count - 1; i >= 0; i--)
        {
            if (_platers[i] == null) { _platers.RemoveAt(i); continue; }
            if (_platers[i].Pointer == s.Pointer) return;
        }
        _platers.Add(s);
    }

    public static WeaponDef Get(int itemId) => ById.TryGetValue(itemId, out var def) ? def : null;
    public static bool IsCustom(int itemId) => ById.ContainsKey(itemId);
    // Наши собственные клоны слотов, а не ванильные группы, чей id мы просто зарегистрировали.
    internal static bool IsOurGroup(InWorldLayoutItemGroup g)
    {
        if (g == null) return false;
        var n = g.name;
        foreach (var w in All)
        {
            if (w == null) continue;
            if (n == w.Label + "LayoutGroup" || n == w.Label + "LayoutGroup(Clone)" ||
                n == w.Label + "RackLayoutGroup" || n == w.Label + "RackLayoutGroup(Clone)")
                return true;
        }
        return false;
    }

    // ----------------------------------------------------------------------------------------
    // Setup: find every weapon's ItemData, make it platable, give it its own modifier data.
    // Safe to call many times; weapons that are not found yet are retried on the next call.
    // ----------------------------------------------------------------------------------------
    public static void Prepare()
    {
        bool pending = false;
        foreach (var w in All) if (!w.Prepared) pending = true;
        if (!pending) return;
        // Скан ItemData ~145 мс и зовётся из двух Awake-патчей. Не чаще раза в секунду.
        if (Time.unscaledTime < _nextPrepare) return;
        _nextPrepare = Time.unscaledTime + 1f;

        ItemData donor = null;
        var best = new Dictionary<WeaponDef, ItemData>();

        foreach (var d in Resources.FindObjectsOfTypeAll<ItemData>())
        {
            if (d == null) continue;
            var name = d.Name ?? string.Empty;
            var lower = name.ToLowerInvariant();

            if (donor == null && d._canBePlated && d._platingUpgradeModifierData != null) donor = d;

            foreach (var w in All)
            {
                if (w.Prepared) continue;
                var key = w.NameKey.ToLowerInvariant();
                if (!lower.Contains(key)) continue;

                RLog.Msg($"[{w.Label}] candidate ItemData: '{name}' id={d.Id} canBePlated={d._canBePlated}");
                if (!best.TryGetValue(w, out var current) || IsBetter(lower, key, (current.Name ?? string.Empty).ToLowerInvariant()))
                    best[w] = d;
            }
        }

        foreach (var w in All)
        {
            if (w.Prepared) continue;

            if (!best.TryGetValue(w, out var data))
            {
                RLog.Warning($"[{w.Label}] no ItemData matching '{w.NameKey}' (yet)");
                continue;
            }

            if (donor == null)
            {
                RLog.Warning($"[{w.Label}] no platable ItemData to borrow modifier data from (yet)");
                continue;
            }

            data._canBePlated = true;
            // The knife lacks Types.Droppable, unlike every other weapon: that is why it can be
            // neither dropped nor placed on a weapon rack. Add it.
            if (!data.HasType(Sons.Items.Core.Types.Droppable))
            {
                data._type = data._type | Sons.Items.Core.Types.Droppable;
                RLog.Msg($"[{w.Label}] added Types.Droppable (it was missing)");
            }
            data._platingUpgradeModifierData = CreateModifierData(w, donor._platingUpgradeModifierData);
            w.Data = data;
            w.Id = data.Id;
            w.Prepared = true;
            ById[w.Id] = w;

            RLog.Msg($"[{w.Label}] prepared: '{data.Name}' id={w.Id}");
        }

        // Станки, которые успели проснуться до того, как дефы подготовились.
        for (int i = _platers.Count - 1; i >= 0; i--)
        {
            var s = _platers[i];
            if (s == null) { _platers.RemoveAt(i); continue; }
            AddToStructure(s);
        }
    }

    // An exact name match beats a partial one; among partial matches the shorter name wins.
    private static bool IsBetter(string candidate, string key, string current)
    {
        if (candidate == key) return true;
        if (current == key) return false;
        return candidate.Length < current.Length;
    }

    // Our own plating modifier data with the weapon's damage bonus. The donor's data object is shared
    // with other weapons, so it must never be edited; if a private copy cannot be made, the donor's
    // data is used unchanged.
    private static PlatingUpgradeModifierData CreateModifierData(WeaponDef w, PlatingUpgradeModifierData donor)
    {
        try
        {
            var own = ScriptableObject.CreateInstance<PlatingUpgradeModifierData>();
            own.hideFlags = HideFlags.HideAndDontSave;

            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

            foreach (var name in new[] { "DamageMultiplier", "_damageMultiplier" })
            {
                var pi = typeof(PlatingUpgradeModifierData).GetProperty(name, flags);
                if (pi == null || !pi.CanWrite) continue;

                pi.SetValue(own, 1f + w.DamageBonus);
                RLog.Msg($"[{w.Label}] plating modifier data created: damage x{own.DamageMultiplier} (donor x{donor.DamageMultiplier})");
                return own;
            }

            RLog.Warning($"[{w.Label}] DamageMultiplier is not writable; using the donor's modifier data");
        }
        catch (System.Exception e)
        {
            RLog.Warning($"[{w.Label}] cannot create modifier data: " + e.Message);
        }

        return donor;
    }

    // ----------------------------------------------------------------------------------------
    // Plating modules of the item instances we have seen (filled whenever a module refreshes).
    // ----------------------------------------------------------------------------------------
    private static readonly Dictionary<System.IntPtr, ItemPlatingItemInstanceModule> Modules =
        new Dictionary<System.IntPtr, ItemPlatingItemInstanceModule>();

    public static void Register(WeaponDef def, ItemInstance item, ItemPlatingItemInstanceModule module)
    {
        if (def == null || item == null || module == null) return;
        Modules[item.Pointer] = module;
        EnsureDamage(def, module);
    }

    public static ItemPlatingItemInstanceModule GetModule(ItemInstance item) =>
        item != null && Modules.TryGetValue(item.Pointer, out var m) ? m : null;

    // After a save is loaded a module reports damage x1 although it is plated (the cached value is
    // not recomputed there). Plated weapons get their damage bonus re-applied here.
    public static void EnsureDamage(WeaponDef def, ItemPlatingItemInstanceModule module)
    {
        if (def == null || module == null || !module.IsPlated) return;

        if (module._data == null && def.Data != null)
            module._data = def.Data._platingUpgradeModifierData;

        float wanted = 1f + def.DamageBonus;
        if (System.Math.Abs(module._damageMultiplier - wanted) > 0.001f)
        {
            RLog.Msg($"[{def.Label}] damage multiplier {module._damageMultiplier} -> {wanted}");
            module._damageMultiplier = wanted;
        }
    }

    public static void AddToStructure(ItemPlatingStructure s)
    {
        if (s == null) return;
        if (s.TryCast<GoldArmorPlatingStructure>() != null) return; // armor plater: leave alone
        if (s.gameObject == null || !s.gameObject.scene.IsValid()) return; // префаб-ассет: не трогаем

        foreach (var w in All)
        {
            if (!w.Prepared) continue;
            if (w.NoPlaterSlot) continue;
            AddLayoutGroup(w, s);
            InsertValidId(s, w);
        }
    }

    // Вставляем id на позицию его шаблона слота, если она известна. Исходная гипотеза
    // (нативный PlateItem индексует шаблоны позицией id) не подтвердилась: у ванили
    // порядок valid и templates различается. Порядок сохранён как проверенный рабочим.
    internal static void InsertValidId(ItemPlatingStructure s, WeaponDef w)
    {
        var list = s._validUpgradeableItems;
        if (list == null || list.Contains(w.Id)) return;

        int idx = -1;
        var hook = s._itemStorageHookPoint;
        var groups = hook != null ? hook._itemLayoutGroups : null;
        if (groups != null)
            for (int i = 0; i < groups.Count; i++)
                if (groups[i] != null && groups[i]._itemId == w.Id) { idx = i; break; }

        if (idx >= 0 && idx <= list.Count) list.Insert(idx, w.Id);
        else list.Add(w.Id);

        RLog.Msg($"[{w.Label}] added id {w.Id} to valid items of '{s.name}' at index {idx} " +
                 $"(valid={list.Count}, templates={(groups != null ? groups.Count : -1)})");
    }

    // Вход станка: та же подготовка, что в Prepare, но деф вне All.
    internal static void PrepareInput(WeaponDef w, ItemData data, ItemData donor)
    {
        if (w == null || w.Prepared || data == null || donor == null) return;

        data._canBePlated = true;
        if (!data.HasType(Sons.Items.Core.Types.Droppable))
            data._type = data._type | Sons.Items.Core.Types.Droppable;
        data._platingUpgradeModifierData = CreateModifierData(w, donor._platingUpgradeModifierData);

        w.Data = data;
        w.Id = data.Id;
        w.Prepared = true;
        ById[w.Id] = w;

        RLog.Msg($"[{w.Label}] prepared (plater input): '{data.Name}' id={w.Id}");
    }

    internal static void AddInputToStructure(WeaponDef w, ItemPlatingStructure s)
    {
        if (w == null || !w.Prepared || s == null) return;
        if (s.TryCast<GoldArmorPlatingStructure>() != null) return;
        if (s.gameObject == null || !s.gameObject.scene.IsValid()) return;
        AddLayoutGroup(w, s);
        InsertValidId(s, w);
    }

    // Gives the plater's hook a real layout slot for the weapon: a copy of an existing slot (the one
    // named by LayoutDonorKey) bound to the weapon's item id and item data, whose model loader is a
    // copy of the weapon's own, so the slot shows the weapon's own model.
    private static void AddLayoutGroup(WeaponDef w, ItemPlatingStructure s)
    {
        if (w.Data == null || s.gameObject == null || !s.gameObject.scene.IsValid()) return; // skip prefab assets

        var hook = s._itemStorageHookPoint;
        var groups = hook != null ? hook._itemLayoutGroups : null;
        if (groups == null) return;

        InWorldLayoutItemGroup donor = null;
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (g == null) continue;
            if (g.ItemId == w.Id) return; // already has one
            if (IsCustom(g.ItemId)) continue; // never copy another custom slot
            if (g.name.Contains(w.LayoutDonorKey)) donor = g;
            else if (donor == null) donor = g;
        }

        if (donor == null)
        {
            RLog.Warning($"[{w.Label}] no layout group to copy");
            return;
        }

        var copy = UnityEngine.Object.Instantiate(donor, donor.transform.parent);
        copy.name = w.Label + "LayoutGroup";
        copy._itemId = w.Id;
        copy._itemData = w.Data;
        SlotPose.SetContext(copy, false); // plater slot

        // The slot's model is loaded by its ItemRenderable (the loader keeps its settings, including
        // the model reference, in its base class), so the weapon's own ItemRenderable is cloned onto it
        // property by property. The game then loads and unloads the weapon's model normally.
        var heldSource = w.Data._heldPrefab;
        var source = heldSource != null
            ? heldSource.GetComponentInChildren<Sons.Items.Core.ItemRenderable>(true)
            : (w.Data._pickupPrefab != null ? w.Data._pickupPrefab.GetComponentInChildren<Sons.Items.Core.ItemRenderable>(true) : null);

        int renderables = 0, copied = 0, failed = 0;
        foreach (var ir in copy.GetComponentsInChildren<Sons.Items.Core.ItemRenderable>(true))
        {
            ir._itemId = w.Id;
            renderables++;
            if (source != null) CopyProperties(source, ir, ref copied, ref failed);
        }

        groups.Add(copy);

        RLog.Msg($"[{w.Label}] layout group '{copy.name}' created from '{donor.name}' (donor active={donor.gameObject.activeSelf}), " +
                 $"ItemRenderable: source={(source != null)}, retargeted={renderables}, properties copied={copied}, failed={failed}, " +
                 $"hook.HasLayoutGroupTemplateForItem({w.Id}) = {hook.HasLayoutGroupTemplateForItem(w.Id)}");
    }

    // Copies every settable property declared by the game's own classes (not Unity's) from one
    // component to another of the same type, including inherited ones.
    internal static void CopyProperties(object from, object to, ref int copied, ref int failed)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.DeclaredOnly;

        for (var t = from.GetType(); t != null; t = t.BaseType)
        {
            var ns = t.Namespace ?? string.Empty;
            if (ns.StartsWith("UnityEngine") || ns.StartsWith("Il2CppSystem") || ns.StartsWith("Il2CppInterop") ||
                ns.StartsWith("System")) break;

            foreach (var pi in t.GetProperties(flags))
            {
                if (!pi.CanRead || !pi.CanWrite || pi.GetIndexParameters().Length > 0 ||
                    pi.Name.StartsWith("NativeFieldInfoPtr")) continue;

                try { pi.SetValue(to, pi.GetValue(from)); copied++; }
                catch { failed++; }
            }
        }
    }

    // ----------------------------------------------------------------------------------------
    // Visual: the weapon shader's gold parameters (same values the game uses for gold items), with an
    // all-white reveal mask so the whole body turns gold.
    // ----------------------------------------------------------------------------------------
    public static void ApplyGold(WeaponDef def, GameObject root, bool plated, bool trackHeld = true)
    {
        // remember the model in the player's hand: the skinning animation hides it for a few seconds
        if (trackHeld && IsUnder(root.transform, "rightHandHeld"))
        {
            def.HeldModel = root.transform;
            def.HeldPlated = plated;
            def.HeldLastActive = Time.unscaledTime;
        }

        int painted = 0;
        string masks = "";

        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || IsSkipped(def, r.name)) continue;

            foreach (var m in r.sharedMaterials)
            {
                if (m == null || !m.HasProperty("_GoldAmount")) continue;
                if (def.InstanceMaterialsOnly && !m.name.Contains("OnItemInstance")) continue;

                var mask = m.HasProperty("_GoldRevealMask") ? m.GetTexture("_GoldRevealMask") : null;
                masks += $"{r.name}/{m.name}: mask={(mask != null ? mask.name : "none")}; ";

                if (plated)
                {
                    // With the model's own mask there is nothing sensible to paint if it has none.
                    if (def.UseOwnGoldMask && mask == null)
                    {
                        if (def.GenerateMaskFromMetallic && def.GeneratedMask == null && !def.MaskFailed)
                            def.GeneratedMask = BuildMetallicMask(def, m);

                        if (def.GeneratedMask != null)
                        {
                            m.SetTexture("_GoldRevealMask", def.GeneratedMask);
                            mask = def.GeneratedMask;
                        }
                    }

                    if (def.UseOwnGoldMask && mask == null)
                    {
                        LogOnChange.Log($"{def.Label} gold mask", $"'{m.name}' has no _GoldRevealMask: nothing painted");
                        continue;
                    }

                    m.SetColor("_GoldAlbedo", new Color(0.821f, 0.701f, 0.430f, 0f));
                    m.SetFloat("_GoldSmoothness", 0.81f);
                    m.SetFloat("_GoldMetallness", 0.958f);
                    if (!def.UseOwnGoldMask) m.SetTexture("_GoldRevealMask", Texture2D.whiteTexture);
                }

                m.SetFloat("_GoldAmount", plated ? 1f : 0f);
                painted++;
            }
        }

        LogOnChange.Log($"{def.Label} gold", $"plated={plated}, materials painted={painted}, {masks}");
    }

    // Builds a black/white gold mask from the metallic channel (red) of the material's _MaskMap:
    // metal (blade) = white = gold, non-metal (rubber handle) = black = unchanged. The mask is drawn
    // through a RenderTexture, which also works for textures that are not readable.
    private static Texture2D BuildMetallicMask(WeaponDef def, Material material)
    {
        try
        {
            var source = material.HasProperty("_MaskMap") ? material.GetTexture("_MaskMap") : null;
            if (source == null)
            {
                RLog.Warning($"[{def.Label}] cannot build a gold mask: no _MaskMap");
                def.MaskFailed = true;
                return null;
            }

            const int size = 512;
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;

                var mask = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                mask.ReadPixels(new Rect(0, 0, size, size), 0, 0);

                var pixels = mask.GetPixels32();
                int white = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    float metal = pixels[i].r / 255f;
                    float t = Mathf.Clamp01((metal - 0.35f) / 0.3f);
                    byte v = (byte)(t * t * (3f - 2f * t) * 255f);
                    pixels[i] = new Color32(v, v, v, v);
                    if (v > 127) white++;
                }

                mask.SetPixels32(pixels);
                mask.Apply(false, false);
                mask.hideFlags = HideFlags.HideAndDontSave;
                mask.name = def.Label + "_GeneratedGoldMask";

                RLog.Msg($"[{def.Label}] gold mask built from '{source.name}': {100f * white / pixels.Length:0.#}% of the texture is metal");
                return mask;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
        catch (System.Exception e)
        {
            RLog.Warning($"[{def.Label}] cannot build a gold mask: " + e.Message);
            def.MaskFailed = true;
            return null;
        }
    }

    // Called every frame: remembers when the weapon in hand was last visible, and paints the
    // separate animation models (e.g. the knife shown while skinning) of plated weapons.
    public static void TickHeld()
    {
        foreach (var def in All)
            if (def.HeldModel != null && def.HeldModel.gameObject.activeInHierarchy)
                def.HeldLastActive = Time.unscaledTime;

        PollAnimationModels();
    }

    private static Transform _gatheringLocator;
    private sealed class AnimPaint { public Transform Model; public float At; }
    private static readonly Dictionary<System.IntPtr, AnimPaint> _animPainted = new Dictionary<System.IntPtr, AnimPaint>();
    private static float _nextAnimationPoll;
    private static float _nextLocatorSearch;

    private static void PollAnimationModels()
    {
        if (Time.unscaledTime < _nextAnimationPoll) return;
        _nextAnimationPoll = Time.unscaledTime + 0.2f;

        if (_gatheringLocator == null)
        {
            if (Time.unscaledTime < _nextLocatorSearch) return;
            _nextLocatorSearch = Time.unscaledTime + 5f; // do not search the player's hierarchy over and over

            var cam = Camera.main;
            if (cam == null) return;
            foreach (var t in cam.transform.root.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == "GatheringToolLocator") { _gatheringLocator = t; break; }
            }

            if (_gatheringLocator == null) return;
        }

        foreach (var def in All)
        {
            if (string.IsNullOrEmpty(def.AnimationModelName)) continue;

            var model = _gatheringLocator.Find(def.AnimationModelName);
            if (model == null) continue;

            // Раньше painted читался только с корневого Renderer, а красятся все дети,
            // поэтому ApplyGold шёл каждые 0.2 с всю разделку. Кэш + перепроверка раз в 2 с.
            var ptr = model.Pointer;
            if (_animPainted.TryGetValue(ptr, out var ap) && ap.Model != null &&
                Time.unscaledTime - ap.At < 2f) continue;

            if (!IsToolPlated(def)) continue;

            ApplyGold(def, model.gameObject, true, false);
            _animPainted[ptr] = new AnimPaint { Model = model, At = Time.unscaledTime };
            RLog.Msg($"[{def.Label}] animation model '{def.AnimationModelName}' painted");
        }
    }

    // Is the weapon the player is using as a tool plated? Prefers the weapon that was in hand a moment
    // ago; if none was (the player never took it out, e.g. before skinning), the weapon in the
    // inventory decides.
    public static bool IsToolPlated(WeaponDef def)
    {
        if (def == null) return false;

        bool heldRecently = def.HeldModel != null && Time.unscaledTime - def.HeldLastActive < 20f;
        if (heldRecently) return def.HeldPlated;

        return InventoryHasPlated(def);
    }

    private static readonly Dictionary<int, float> _invCheckedAt = new Dictionary<int, float>();
    private sealed class PathRef { public ItemInstanceManager Mgr; public string Path; }
    private static readonly Dictionary<System.IntPtr, PathRef> _paths = new Dictionary<System.IntPtr, PathRef>();

    private static string ManagerPath(ItemInstanceManager m)
    {
        var ptr = m.Pointer;
        if (_paths.TryGetValue(ptr, out var pr) && pr.Mgr != null) return pr.Path;
        string path = m.name;
        for (var t = m.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
        _paths[ptr] = new PathRef { Mgr = m, Path = path };
        return path;
    }
    private static readonly Dictionary<int, bool> _invPlated = new Dictionary<int, bool>();

    // True when the player's inventory holds a plated item of this weapon. Storage containers are
    // skipped (a plated knife lying in a chest must not count). Cached for two seconds.
    private static bool InventoryHasPlated(WeaponDef def)
    {
        if (def.Id < 0) return false;
        if (_invCheckedAt.TryGetValue(def.Id, out var at) && Time.unscaledTime - at < 2f)
            return _invPlated.TryGetValue(def.Id, out var v) && v;
        _invCheckedAt[def.Id] = Time.unscaledTime;
        _invPlated[def.Id] = false;

        try
        {
            foreach (var manager in PlayerManagers())
            {
                if (manager == null || !manager.gameObject.scene.IsValid()) continue;
                bool inStorage = false;
                for (var t = manager.transform; t != null; t = t.parent)
                {
                    var list = t.GetComponents<StructureStorage>();
                    if (list != null && list.Count > 0) { inStorage = true; break; }
                }
                if (inStorage) continue;

                var items = manager.GetAllItemsOfType(def.Id);
                if (items == null) continue;

                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    if (item == null || item._modules == null) continue;

                    foreach (var module in item._modules)
                    {
                        var plating = module != null ? module.TryCast<ItemPlatingItemInstanceModule>() : null;
                        if (plating != null && plating.IsPlated)
                        {
                            _invPlated[def.Id] = true;
                            LogOnChange.Log($"{def.Label} inventory", $"plated item found in manager '{manager.name}'");
                            return true;
                        }
                    }
                }
            }
        }
        catch (System.Exception e)
        {
            RLog.Warning($"[{def.Label}] inventory check failed: " + e.Message);
        }

        return false;
    }

    // Есть ли у игрока это оружие (покрытое или нет). Хранилища (стеллаж, станок, сундуки)
    // исключаются: цепочка родителей обходится вручную, потому что GetComponentInParent
    // игнорирует НЕАКТИВНЫЕ объекты, а игра гасит хук стеллажа после укладки предмета —
    // из-за этого лежащий на стеллаже нож считался «в инвентаре» и блокировал мировой спавн.
    public static bool InventoryHas(WeaponDef def)
    {
        if (def.Id < 0) return false;
        bool found = false;
        try
        {
            foreach (var manager in PlayerManagers())
            {
                if (manager == null || !manager.gameObject.scene.IsValid()) continue;
                var items = manager.GetAllItemsOfType(def.Id);
                if (items == null || items.Count == 0) continue;

                StructureStorage storage = null;
                for (var t = manager.transform; t != null; t = t.parent)
                {
                    var list = t.GetComponents<StructureStorage>();
                    if (list != null && list.Count > 0) { storage = list[0]; break; }
                }

                string path = ManagerPath(manager);
                LogOnChange.Log($"{def.Label} inventoryHas {path}",
                                    $"'{path}' count={items.Count} active={manager.gameObject.activeInHierarchy} " +
                    $"storage={(storage != null ? storage.name : "NONE")}");

                if (storage != null) continue;
                found = true;
            }
        }
        catch (System.Exception e)
        {
            RLog.Warning($"[{def.Label}] inventory check failed: " + e.Message);
        }
        return found;
    }

    // Is the weapon in the player's hand plated? The held model is hidden during some animations
    // (e.g. skinning), so a plated weapon that was visible in the last 20 seconds still counts.
    public static bool IsHeldPlated(WeaponDef def)
    {
        return def != null && def.HeldPlated && Time.unscaledTime - def.HeldLastActive < 20f;
    }

    private static bool IsUnder(Transform t, string ancestorName)
    {
        for (; t != null; t = t.parent)
            if (t.name == ancestorName) return true;
        return false;
    }

    private static bool IsSkipped(WeaponDef def, string rendererName)
    {
        foreach (var skip in def.SkipRenderers)
            if (rendererName.Contains(skip)) return true;
        return false;
    }
    private static ItemInstanceManager _playerManager;
    private static ItemInstanceManager[] _playerManagers;
    private static float _nextFind;
    private static bool _findWarned;
    private static bool _spawned;

    // Зовётся из OnGameStart и OnAfterSpawn: иерархия игрока пересобирается каждый спавн,
    // поэтому кэш сбрасываем и делаем ровно один скан в нужный момент.
    internal static void OnPlayerSpawn()
    {
        _spawned = true;
        _playerManager = null;
        _playerManagers = null;
        _nextFind = 0f;
        _findWarned = false;
        FindPlayerManager();
    }

    private static ItemInstanceManager[] PlayerManagers()
    {
        if (_playerManager != null) return _playerManagers;   // Unity null check: gone after unload
        if (!_spawned) return System.Array.Empty<ItemInstanceManager>();  // титул: не сканируем вообще
        if (Time.unscaledTime < _nextFind) return System.Array.Empty<ItemInstanceManager>();
        _nextFind = Time.unscaledTime + 1f;
        FindPlayerManager();
        return _playerManager != null ? _playerManagers : System.Array.Empty<ItemInstanceManager>();
    }

    // FindObjectsOfTypeAll ~145 мс. Раньше шёл каждые 5 с, пока контейнер не найден,
    // то есть на титуле давал периодический фриз. Теперь основной путь — событие спавна,
    // а этот ретрай только страховка на случай, если контейнер ещё не поднялся.
    private static void FindPlayerManager()
    {
        foreach (var m in Resources.FindObjectsOfTypeAll<ItemInstanceManager>())
        {
            if (m == null || !m.gameObject.scene.IsValid()) continue;
            if (m.name != "LocalPlayer") continue;
            _playerManager = m;
            _playerManagers = new[] { m };
            _findWarned = false;
            RLog.Msg("[Plater] player item container found: 'LocalPlayer'");
            return;
        }
        if (!_findWarned)
        {
            _findWarned = true;
            RLog.Warning("[Plater] player item container 'LocalPlayer' not found yet");
        }
    }
    public static void ResetWorld()
    {
        Modules.Clear();
        foreach (var d in All) { if (d == null) continue; d.HeldModel = null; d.HeldPlated = false; d.HeldLastActive = -1000f; }
        _playerManager = null; _playerManagers = null; _nextFind = 0f; _findWarned = false; _spawned = false;
        _gatheringLocator = null; _nextAnimationPoll = 0f; _nextLocatorSearch = 0f;
        _invCheckedAt.Clear(); _invPlated.Clear();
        _platers.Clear(); _nextPrepare = 0f;
        _animPainted.Clear(); _paths.Clear();
    }
}

// Weapon Plater: prepare the weapons and give each plater its whitelist and slots as soon as it wakes up.
[HarmonyPatch(typeof(ItemPlatingStructure), "Awake")]
internal static class PlatingStructureAwakePatch
{
    private static void Postfix(ItemPlatingStructure __instance)
    {
        PlatedWeapons.TrackPlater(__instance);   // до Prepare: чтобы попал в реплей списка
        PlatedWeapons.Prepare();
        PlatedWeapons.AddToStructure(__instance);
    }
}

// Whenever the plating module refreshes an item object: remember it and paint the weapon.
[HarmonyPatch(typeof(ItemPlatingItemInstanceModule), "Refresh")]
internal static class PlatingModuleRefreshPatch
{
    private static void Postfix(ItemPlatingItemInstanceModule __instance, ItemInstance __0, GameObject __1)
    {
        if (__0 == null || __1 == null) return;

        var def = PlatedWeapons.Get(__0._itemID);
        if (def == null) return;


        PlatedWeapons.Register(def, __0, __instance);
        LogOnChange.Log($"{def.Label} module", $"IsPlated={__instance.IsPlated} DamageMultiplier={__instance.DamageMultiplier}");
        PlatedWeapons.ApplyGold(def, __1, __instance.IsPlated);
    }
}