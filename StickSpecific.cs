using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using Sons.Player;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace SolafiteGuns;

// Палка: клон 392 -> 9392. Золото/урон/слоты/позы станка делает общий путь.
// Здесь: регистрация клона, вход станка, мат (позиция + золото), конверсия, команды.
internal static class StickSpecific
{
    public const int Id = 9392;
    public const int BaseId = 392;

    private static Vector3 _matPos = new Vector3(-0.07f, 0.06f, 0.90f);
    private static Vector3 _matEuler = new Vector3(10f, 0f, 0f);
    private static InventoryLayoutItemGroup _mat;
    private static bool _matPainted;
    private static bool _moveMode;
    private static bool _propDone;
    private static bool _worldDone;

    private static float _nextGold;
    private static float _nextFileCheck;
    private static DateTime _fileTime;

    private const float RotateStep = 5f;
    private const float MoveStep = 0.01f;
    // Позиция станка, где покрыли палку. Читает AlreadyPlatedPatch:
    // флаг PlatedInMachine глобальный, а станков в мире может быть несколько.
    internal static Vector3 PlatedPlaterPos;

    private static string FilePath =>
        Path.Combine(Directory.GetCurrentDirectory(), "UserData", "SolafiteGuns_StickMat.txt");

    // ---------------------------------------------------------------- регистрация
    public static void RegisterClone()
    {
        try
        {
            // OnSdkInitialized отрабатывает на титуле, когда базы предметов ещё нет.
            // Молча выходим: повторится из OnBeforeLoadSave / OnGameStart.
            if (PlatedWeapons.Baton.Data == null) return;
            if (ItemTools.IsItemRegistered(Id)) return;
            var src = ItemDatabaseManager.ItemById(BaseId);
            if (src == null) return;

            var item = UnityEngine.Object.Instantiate(src);
            item._id = Id;
            item._name = "UpgradedStick";
            item._uiData._itemId = Id;
            item._uiData._title = "Upgraded stick";
            item._uiData._translationKey = null;
            item._uiData._description = "A stick hardened with solafite.";
            item._type = item._type & ~Sons.Items.Core.Types.CraftingMaterial;
            ItemTools.RegisterItem(item);
            LimitToOne(item);

            LocalizationTools.ItemsTable.AddEntry($"I_{Id}", "Upgraded stick");
            LocalizationTools.ItemsTable.AddEntry($"I_{Id}_PLURAL", "Upgraded sticks");
            LocalizationTools.ItemsTable.AddEntry($"I_{Id}_DESC", "A stick hardened with solafite.");

            RLog.Msg($"[Stick] clone registered id={Id}; vanilla 392 title still '{src._uiData._title}'");
        }
        catch (Exception e) { RLog.Warning("[Stick] RegisterClone: " + e.Message); }
    }

    private static void LimitToOne(ItemData item)
    {
        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        foreach (var name in new[] { "_maxAmount", "_maxInventoryAmount", "MaxAmount", "_maxStack", "_maxAmountInInventory" })
        {
            var pi = item.GetType().GetProperty(name, F);
            if (pi == null || !pi.CanWrite || pi.PropertyType != typeof(int)) continue;
            pi.SetValue(item, 1);
            RLog.Msg($"[Stick] stack limit set via '{name}' = 1");
            return;
        }
        RLog.Warning("[Stick] no writable int stack-limit property on ItemData");
    }

    public static void EnsureInput()
    {
        try
        {
            PlatedWeapons.Prepare();
            var donor = PlatedWeapons.Baton.Data;
            var stick = ItemDatabaseManager.ItemById(BaseId);
            if (donor == null || stick == null) return;
            PlatedWeapons.PrepareInput(PlatedWeapons.StickInput, stick, donor);
        }
        catch (Exception e) { RLog.Error("[Stick] EnsureInput: " + e); }
    }

    public static void OnWorldReady()
    {
        try
        {
            EnsureInput();
            if (!_worldDone)
            {
                _worldDone = true;
                foreach (var s in Resources.FindObjectsOfTypeAll<ItemPlatingStructure>())
                {
                    PlatedWeapons.AddInputToStructure(PlatedWeapons.StickInput, s);
                    EnsureUpgradedTemplate(s);
                }
            }
            BuildMat();
            EnsureProp();
        }
        catch (Exception e) { RLog.Error("[Stick] OnWorldReady: " + e); }
    }

    // ---------------------------------------------------------------- мат
    private static void BuildMat()
    {
        if (_mat != null) { ApplyMatPose(); return; }

        var clone = ItemDatabaseManager.ItemById(Id);
        var donor = ItemTools.GetInventoryLayoutItemGroup(BaseId);
        if (clone == null || donor == null) { RLog.Warning("[Stick] mat: clone or donor group missing"); return; }

        bool wasActive = donor.gameObject.activeSelf;
        donor.gameObject.SetActive(false);
        var copy = UnityEngine.Object.Instantiate(donor, donor.transform.parent);
        copy.name = "UpgradedStickLayoutGroup";
        copy._itemId = Id;
        copy._itemData = clone;
        copy._startDisabled = false;
        foreach (var ir in copy.GetComponentsInChildren<ItemRenderable>(true)) ir._itemId = Id;
        copy.gameObject.SetActive(true);
        donor.gameObject.SetActive(wasActive);

        _mat = copy;
        _matPainted = false;
        ApplyMatPose();
        RLog.Msg($"[Stick] mat group created under '{donor.transform.parent.name}' at {_matPos}");
    }

    private static void ApplyMatPose()
    {
        if (_mat == null) return;
        _mat.transform.localPosition = _matPos;
        _mat.transform.localEulerAngles = _matEuler;
    }

    // Модель мата красится ассетным материалом: делаем per-instance копии и красим только их.
    private static void PaintMat()
    {
        if (_mat == null || _matPainted) return;
        bool any = false;
        foreach (var r in _mat.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            var mats = r.materials; // getter создаёт экземпляры материалов
            bool hit = false;
            foreach (var m in mats)
            {
                if (m == null || !m.HasProperty("_GoldAmount")) continue;
                m.SetColor("_GoldAlbedo", new Color(0.821f, 0.701f, 0.430f, 0f));
                m.SetFloat("_GoldSmoothness", 0.81f);
                m.SetFloat("_GoldMetallness", 0.958f);
                m.SetTexture("_GoldRevealMask", Texture2D.whiteTexture);
                m.SetFloat("_GoldAmount", 1f);
                hit = true;
            }
            if (hit) { r.materials = mats; any = true; }
        }
        if (any) { _matPainted = true; RLog.Msg("[Stick] mat model painted gold"); }
    }

    private static void EnsureProp()
    {
        if (_propDone) return;
        var inv = LocalPlayer.Inventory;
        var props = inv != null ? inv.InventoryProps : null;
        var list = props != null ? props._propDefinitions : null;
        if (list == null) return;

        for (int i = 0; i < list.Count; i++)
        {
            var d = list[i];
            if (d != null && d._itemId == Id) { _propDone = true; return; }
        }

        InventoryProps.PropDefinition srcDef = null;
        for (int i = 0; i < list.Count; i++)
        {
            var d = list[i];
            if (d != null && d._itemId == BaseId) { srcDef = d; break; }
        }
        if (srcDef == null)
        {
            _propDone = true;
            RLog.Msg("[Stick] no PropDefinition for 392: equipping uses the game's default path");
            return;
        }

        var copy = new InventoryProps.PropDefinition();
        int ok = 0, bad = 0;
        PlatedWeapons.CopyProperties(srcDef, copy, ref ok, ref bad);
        copy._itemId = Id;
        list.Add(copy);
        _propDone = true;
        RLog.Msg($"[Stick] PropDefinition cloned from 392: copied={ok} failed={bad}");
    }

    public static bool IsPlated(ItemInstance item)
    {
        if (item == null || item._modules == null) return false;
        foreach (var m in item._modules)
        {
            var plating = m != null ? m.TryCast<ItemPlatingItemInstanceModule>() : null;
            if (plating != null && plating.IsPlated) return true;
        }
        return false;
    }




    // Покрытие входа 392 в станке. Вызывается только из PlateItem-префикса.
    internal static bool PlateStickInPlater(ItemPlatingStructure s)
    {
        if (s == null) return false;
        var hook = s._itemStorageHookPoint;
        var cur = hook != null ? hook._layoutItemGroup : null;
        if (cur == null || cur._itemId != BaseId) return false;

        StickGold.TrackSlot(cur);

        var storage = cur._storage;
        var mgr = storage != null ? storage.ItemInstanceManager : null;
        if (mgr == null) return false;

        // Взводим только когда покрытие реально состоялось.
        StickGold.PlatedInMachine = true;
        PlatedPlaterPos = s.transform.position;

        var items = mgr.GetAllItemsOfType(BaseId);
        if (items != null)
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null) continue;
                ItemPlatingItemInstanceModule m;
                if (!it.TryGetModule(out m) || m == null) it.GetOrAddModule(out m);
                if (m == null) continue;
                m.SetIsPlated(true);
                PlatedWeapons.EnsureDamage(PlatedWeapons.StickInput, m);
            }

        hook.SetGoldState(true, false);
        var li = cur._layoutItems;
        if (li != null)
            for (int i = 0; i < li.Count; i++)
                if (li[i] != null) li[i].GoldPlate(true, false);

        return true;
    }
    // Шаблон слота для 9392: без него после сейва CreateLayoutGroupForItem(9392) не найдёт куда лечь.
    // В whitelist НЕ добавляем — покрытую палку нельзя класть в станок как вход.
    internal static void EnsureUpgradedTemplate(ItemPlatingStructure s)
    {
        if (s == null || s.gameObject == null || !s.gameObject.scene.IsValid()) return;
        if (s.TryCast<GoldArmorPlatingStructure>() != null) return;
        var hook = s._itemStorageHookPoint;
        var groups = hook != null ? hook._itemLayoutGroups : null;
        if (groups == null) return;

        InWorldLayoutItemGroup donor = null;
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (g == null) continue;
            if (g._itemId == Id) return;          // уже есть
            if (g._itemId == BaseId) donor = g;   // шаблон входа
        }
        if (donor == null) return;

        var data = ItemDatabaseManager.ItemById(Id);
        if (data == null) return;

        var copy = UnityEngine.Object.Instantiate(donor, donor.transform.parent);
        copy.name = "UpgradedStickPlaterLayoutGroup";
        copy._itemId = Id;
        copy._itemData = data;
        foreach (var ir in copy.GetComponentsInChildren<ItemRenderable>(true)) ir._itemId = Id;
        groups.Add(copy);
        SlotPose.SetContext(copy, false);
        RLog.Msg($"[Stick] plater template for {Id} created from '{donor.name}'");
    }

    // Конверсия прямо в слоте: дальше игрой занимается ванильный 9392.
    internal static bool ConvertPlaterSlot(ItemPlatingStructure s)
    {
        if (s == null) return false;
        var hook = s._itemStorageHookPoint;
        var cur = hook != null ? hook._layoutItemGroup : null;
        if (cur == null || cur._itemId != BaseId) return false;
        if (cur.GetCurrentCount() <= 0) return false;

        var storage = cur._storage;
        var mgr = storage != null ? storage.ItemInstanceManager : null;
        if (mgr == null) return false;
        var data = ItemDatabaseManager.ItemById(Id);
        if (data == null) return false;

        EnsureUpgradedTemplate(s);

        int removed = mgr.RemoveItems(BaseId, 1, false);
        if (removed <= 0) { RLog.Warning("[Stick] convert: RemoveItems вернул 0"); return false; }

        var inst = new ItemInstance(Id);
        if (inst._data == null) inst.Initialize(Id);
        if (!mgr.TryAddItem(inst, false))
        {
            mgr.TryAddItems(BaseId, removed, false);
            RLog.Warning("[Stick] convert: TryAddItem(9392) не прошёл — откат в 392");
            return false;
        }

        cur._itemId = Id;
        cur._itemData = data;
        cur.RefreshItems();

        // Флаг покрытия больше не нужен: в слоте 9392, он покрыт по факту существования.
        StickGold.Disarm();

        RLog.Msg($"[Stick] converted in plater 392 -> {Id} " +
                 $"(mgr392={mgr.GetItemCount(BaseId)} mgr9392={mgr.GetItemCount(Id)})");
        return true;
    }



    public static void Poll()
    {
        StickGold.Poll();
        if (Time.unscaledTime >= _nextFileCheck)
        {
            _nextFileCheck = Time.unscaledTime + 1f;
            CheckFile();
        }
        HandleKeys();

        if (Time.unscaledTime < _nextGold) return;
        _nextGold = Time.unscaledTime + 0.5f;

        PaintMat();
    }

    // ---------------------------------------------------------------- тюнер позы клавишами
    // RightAlt + Home              — ROTATE / MOVE
    // RightAlt + End               — отчёт в лог
    // RightAlt + Left/Right        — поворот Y / сдвиг X
    // RightAlt + Up/Down           — поворот X / сдвиг Y
    // RightAlt + PageUp/PageDown   — поворот Z / сдвиг Z
    // Insert/Delete не используем: их без модификатора перехватывает SlotPose.
    private static void HandleKeys()
    {
        if (!Input.GetKey(KeyCode.RightAlt)) return;

        if (Input.GetKeyDown(KeyCode.Home))
        {
            _moveMode = !_moveMode;
            RLog.Msg($"[Stick] mat tuning mode: {(_moveMode ? "MOVE" : "ROTATE")}");
            return;
        }
        if (Input.GetKeyDown(KeyCode.End)) { ReportPose(); return; }

        int x = Axis(KeyCode.RightArrow, KeyCode.LeftArrow);
        int y = Axis(KeyCode.UpArrow, KeyCode.DownArrow);
        int z = Axis(KeyCode.PageDown, KeyCode.PageUp);
        if (x == 0 && y == 0 && z == 0) return;

        if (_mat == null) { RLog.Warning("[Stick] mat group not built yet"); return; }

        if (_moveMode) _matPos += new Vector3(x * MoveStep, y * MoveStep, z * MoveStep);
        else _matEuler += new Vector3(y * RotateStep, x * RotateStep, z * RotateStep);

        ApplyMatPose();
        WriteFile();
        ReportPose();
    }

    private static int Axis(KeyCode plus, KeyCode minus)
    {
        if (Input.GetKeyDown(plus)) return 1;
        if (Input.GetKeyDown(minus)) return -1;
        return 0;
    }

    private static void ReportPose() =>
        RLog.Msg($"[Stick] mat pose: pos = {_matPos}, euler = {_matEuler} (mode: {(_moveMode ? "MOVE" : "ROTATE")})");

    public static void ResetWorld()
    {
        _mat = null; _matPainted = false; _propDone = false; _worldDone = false; _moveMode = false;
        PlatedPlaterPos = Vector3.zero;
    }

    // ---------------------------------------------------------------- файл позы
    private static string Fmt(Vector3 v) =>
        v.x.ToString("0.###", CultureInfo.InvariantCulture) + " " +
        v.y.ToString("0.###", CultureInfo.InvariantCulture) + " " +
        v.z.ToString("0.###", CultureInfo.InvariantCulture);

    private static void WriteFile()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllLines(FilePath, new[]
            {
                "# Pozitsiya palki na mate. 'x y z' ili 'x,y,z'. Chitaetsya raz v sekundu.",
                "mat.pos = " + Fmt(_matPos),
                "mat.euler = " + Fmt(_matEuler),
            });
            _fileTime = File.GetLastWriteTimeUtc(FilePath);
        }
        catch (Exception e) { RLog.Warning("[Stick] cannot write pose file: " + e.Message); }
    }

    private static void CheckFile()
    {
        try
        {
            if (!File.Exists(FilePath)) { WriteFile(); return; }
            var t = File.GetLastWriteTimeUtc(FilePath);
            if (t == _fileTime) return;
            _fileTime = t;
            bool any = false;
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                if (!Vec(line.Substring(eq + 1), out var v)) continue;
                if (key == "mat.pos") { _matPos = v; any = true; }
                else if (key == "mat.euler") { _matEuler = v; any = true; }
            }
            if (any) { ApplyMatPose(); RLog.Msg("[Stick] mat pose loaded from SolafiteGuns_StickMat.txt"); }
        }
        catch (Exception e) { RLog.Warning("[Stick] cannot read pose file: " + e.Message); }
    }

    private static bool Vec(string args, out Vector3 v)
    {
        v = Vector3.zero;
        if (string.IsNullOrEmpty(args)) return false;
        var p = args.Contains(',')
            ? args.Split(',')
            : args.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3) return false;
        if (!float.TryParse(p[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) return false;
        if (!float.TryParse(p[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)) return false;
        if (!float.TryParse(p[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var z)) return false;
        v = new Vector3(x, y, z);
        return true;
    }

    // ---------------------------------------------------------------- команды
    public static void CmdPos(string args)
    {
        if (Vec(args, out var v)) { _matPos = v; ApplyMatPose(); WriteFile(); }
        RLog.Msg($"[Stick] mat pos = {_matPos}");
    }

    public static void CmdRot(string args)
    {
        if (Vec(args, out var v)) { _matEuler = v; ApplyMatPose(); WriteFile(); }
        RLog.Msg($"[Stick] mat euler = {_matEuler}");
    }

    // sfstickpose                      -> отчёт
    // sfstickpose move x 1             -> сдвиг +1 см по X (шаг 0.01)
    // sfstickpose rot y -2             -> поворот -10° по Y (шаг 5)
    // sfstickpose set pos x y z        -> абсолютная позиция
    // sfstickpose set rot x y z        -> абсолютный поворот
    public static void CmdPose(string args)
    {
        var p = (args ?? "").Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length >= 3 && p[0].Equals("set", StringComparison.OrdinalIgnoreCase))
        {
            var rest = string.Join(" ", p, 2, p.Length - 2);
            if (p[1].Equals("pos", StringComparison.OrdinalIgnoreCase)) { CmdPos(rest); return; }
            if (p[1].Equals("rot", StringComparison.OrdinalIgnoreCase)) { CmdRot(rest); return; }
        }
        if (p.Length == 3)
        {
            int axis = p[1].Equals("x", StringComparison.OrdinalIgnoreCase) ? 0
                     : p[1].Equals("y", StringComparison.OrdinalIgnoreCase) ? 1
                     : p[1].Equals("z", StringComparison.OrdinalIgnoreCase) ? 2 : -1;
            if (axis >= 0 && int.TryParse(p[2], out var n))
            {
                var d = new Vector3(axis == 0 ? n : 0, axis == 1 ? n : 0, axis == 2 ? n : 0);
                if (p[0].Equals("move", StringComparison.OrdinalIgnoreCase)) _matPos += d * MoveStep;
                else if (p[0].Equals("rot", StringComparison.OrdinalIgnoreCase)) _matEuler += d * RotateStep;
                ApplyMatPose(); WriteFile();
            }
        }
        RLog.Msg($"[Stick] mat pose: pos = {_matPos}, euler = {_matEuler} (step: move {MoveStep}, rot {RotateStep})");
    }

    public static void CmdInfo(string args)
    {
        var clone = ItemDatabaseManager.ItemById(Id);
        var src = ItemDatabaseManager.ItemById(BaseId);
        RLog.Msg($"[Stick] registered={ItemTools.IsItemRegistered(Id)} prepared={PlatedWeapons.UpgradedStick.Prepared} " +
                 $"inputPrepared={PlatedWeapons.StickInput.Prepared} mat={(_mat != null ? _mat.name : "null")} matPainted={_matPainted} prop={_propDone}");
        if (clone != null) RLog.Msg($"[Stick] clone: name={clone.Name} title={clone._uiData._title} types={clone._type} " +
                                    $"held={(clone._heldPrefab != null ? clone._heldPrefab.name : "null")} canBePlated={clone._canBePlated}");
        if (src != null) RLog.Msg($"[Stick] vanilla 392: title={src._uiData._title} types={src._type} canBePlated={src._canBePlated}");
    }

    public static void CmdHand(string args)
    {
        var cam = Camera.main;
        if (cam == null) { RLog.Msg("[Stick] no camera"); return; }
        foreach (var t in cam.transform.root.GetComponentsInChildren<Transform>(true))
        {
            if (t == null || !t.name.Contains("StickHeld")) continue;
            RLog.Msg($"[Stick] held '{t.name}' active={t.gameObject.activeInHierarchy} scale={t.localScale} pos={t.localPosition} euler={t.localEulerAngles}");
            foreach (var c in t.GetComponentsInChildren<Transform>(true))
            {
                if (c == null) continue;
                var r = c.GetComponent<Renderer>();
                if (r == null) continue;
                var mf = c.GetComponent<MeshFilter>();
                var mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "<none>";
                RLog.Msg($"[Stick]   '{c.name}' local={c.localScale} lossy={c.lossyScale} mesh={mesh}");
            }
        }

        var inv = LocalPlayer.Inventory;
        var props = inv != null ? inv.InventoryProps : null;
        var list = props != null ? props._propDefinitions : null;
        if (list == null) { RLog.Msg("[Stick] no _propDefinitions"); return; }
        for (int i = 0; i < list.Count; i++)
        {
            var d = list[i];
            if (d == null || (d._itemId != BaseId && d._itemId != Id)) continue;
            var sb = new StringBuilder();
            for (var tt = d.GetType(); tt != null; tt = tt.BaseType)
            {
                var ns = tt.Namespace ?? "";
                if (ns.StartsWith("UnityEngine") || ns.StartsWith("Il2Cpp") || ns.StartsWith("System")) break;
                foreach (var pi in tt.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (pi.GetIndexParameters().Length > 0 || pi.Name.StartsWith("NativeFieldInfoPtr")) continue;
                    string v;
                    try { var o = pi.GetValue(d); v = o is UnityEngine.Object uo ? uo.name : (o != null ? o.ToString() : "null"); }
                    catch { v = "<err>"; }
                    sb.Append(pi.Name + "=" + v + " ");
                }
            }
            RLog.Msg($"[Stick] PropDefinition {d._itemId}: {sb}");
        }
    }
}

// Слот станка для ванильной палки.
[HarmonyPatch(typeof(ItemPlatingStructure), "Awake")]
internal static class StickPlaterAwakePatch
{
    private static void Postfix(ItemPlatingStructure __instance)
    {
        StickSpecific.EnsureInput();
        PlatedWeapons.AddInputToStructure(PlatedWeapons.StickInput, __instance);
        StickSpecific.EnsureUpgradedTemplate(__instance);
    }
}



// Покрытие палки в станке: нативный PlateItem для 392 падает (index out of range),
// поэтому покрываем вход сами и пропускаем нативный метод. Прочие оружия не трогаем.
[HarmonyPatch(typeof(ItemPlatingStructure), "PlateItem")]
internal static class StickPlateItemPatch
{
    private static bool Prefix(ItemPlatingStructure __instance)
    {
        try
        {
            var hook = __instance._itemStorageHookPoint;
            var cur = hook != null ? hook._layoutItemGroup : null;
            if (cur == null || cur._itemId != StickSpecific.BaseId) return true;

            if (StickSpecific.PlateStickInPlater(__instance))
                RLog.Msg("[Stick] plated 392 in plater (custom PlateItem)");
            return false;
        }
        catch (System.Exception e)
        {
            // Не откатываемся на нативный метод: для 392 он заведомо бросает.
            RLog.Warning("[Stick] PlateItem prefix failed: " + e.Message);
            return false;
        }
    }
}
// Автоконверсия по завершении цикла. forcedStop=true — цикл прерван, предмет возвращается без апгрейда.
[HarmonyPatch(typeof(ItemPlatingStructure), "CompletePlatingProcess")]
internal static class StickConvertOnCompletePatch
{
    private static void Postfix(ItemPlatingStructure __instance, bool __0)
    {
        if (__0) return;
        try { StickSpecific.ConvertPlaterSlot(__instance); }
        catch (System.Exception e) { RLog.Warning("[Stick] convert on complete: " + e.Message); }
    }
}