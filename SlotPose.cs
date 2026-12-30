using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using HarmonyLib;
using RedLoader;
using Sons.Gameplay;
using Sons.Inventory;
using UnityEngine;

namespace SolafiteGuns;

/// <summary>
/// Per-slot pose. Two contexts: plater (SlotEuler/SlotOffset) and rack (RackEuler/RackOffset).
/// Context is resolved LIVE at apply time from the group's parent chain (component check for the
/// plater, name for the rack), NOT at Track time: a freshly created group is not parented yet and
/// the plater's hook shares the "WeaponRack" name, so early/name-only detection mis-assigned poses.
/// While the context is undetermined we do not touch the model (vanilla pose stays).
/// Keys: Insert ROTATE/MOVE; Right Ctrl + arrows / PageUp/PageDown; Delete report.
/// File UserData/SolafiteGuns_SlotPose.txt, re-read every second; accepts "x y z" and "x,y,z".
/// </summary>
internal static class SlotPose
{
    private const float RotateStep = 5f;
    private const float MoveStep = 0.01f;
    private const int CtxNone = 0, CtxPlater = 1, CtxRack = 2;

    private sealed class Tracked
    {
        public WeaponDef Def;
        public InWorldLayoutItemGroup Group;
        public float CreatedAt;
        public bool ModelSeen;
        public List<Transform> Models;   // кэш моделей слота вместо обхода каждый кадр
        public float NextScan;
    }

    private struct Pose
    {
        public Vector3 Position;
        public Quaternion Rotation;
    }

    private static readonly List<Tracked> Slots = new();
    private static readonly Dictionary<IntPtr, Pose> Originals = new();
    private static WeaponDef _lastTracked;
    private static int _lastContext = CtxPlater;
    private static bool _moveMode;
    private static float _nextFileCheck;
    private static DateTime _fileTime;

    private static WeaponDef TunedWeapon => _lastTracked ?? PlatedWeapons.Knife;
    private static string FilePath =>
        Path.Combine(Directory.GetCurrentDirectory(), "UserData", "SolafiteGuns_SlotPose.txt");

    // 0 = not parented yet / unknown, 1 = plater, 2 = rack. Walked by hand (inactive-safe).
        private static readonly Dictionary<IntPtr, int> ContextTags = new();

    // Called by whoever CREATES the slot: plater=false, rack=true. No hierarchy guessing.
    public static void SetContext(InWorldLayoutItemGroup g, bool rack)
    {
        if (g == null) return;
        ContextTags[g.Pointer] = rack ? CtxRack : CtxPlater;
    }

    private static int ContextOf(InWorldLayoutItemGroup g)
    {
        if (g == null) return CtxNone;
        if (ContextTags.TryGetValue(g.Pointer, out var tagged)) return tagged;
        // Untagged tracked groups: vanilla rack slots live under a WeaponRack*; anything else is plater.
        for (var t = g.transform; t != null; t = t.parent)
            if (t.name.Contains("WeaponRack")) return CtxRack;
        return CtxPlater;
    }

    private static Vector3 EulerOf(WeaponDef d, int ctx) => ctx == CtxRack ? d.RackEuler : d.SlotEuler;
    private static Vector3 OffsetOf(WeaponDef d, int ctx) => ctx == CtxRack ? d.RackOffset : d.SlotOffset;

    public static void Track(WeaponDef def, InWorldLayoutItemGroup group)
    {
        if (def == null || group == null) return;
        var ptr = group.Pointer; // враппер == врапперу не равен: сравниваем native-указатели
        foreach (var t in Slots) if (t.Group != null && t.Group.Pointer == ptr) return;
        Slots.Add(new Tracked { Def = def, Group = group, CreatedAt = Time.unscaledTime });
        _lastTracked = def;
        RLog.Msg($"[{def.Label}] slot tracked for pose tuning (slots: {Slots.Count})");
    }

    public static void Poll()
    {
        for (int i = Slots.Count - 1; i >= 0; i--)
            if (Slots[i].Group == null) Slots.RemoveAt(i);

        HandleKeys();
        ApplyAll();

        if (Time.unscaledTime >= _nextFileCheck)
        {
            _nextFileCheck = Time.unscaledTime + 1f;
            CheckFile();
        }
    }

    private static void ApplyAll()
    {
        float now = Time.unscaledTime;
        foreach (var slot in Slots)
        {
            var def = slot.Def;
            if (def == null || slot.Group == null) continue;
            int ctx = ContextOf(slot.Group);
            if (ctx == CtxNone) continue;
            if (def == _lastTracked) _lastContext = ctx;

            // Мёртвую модель выкидываем и пересканируем в этом же кадре:
            // игра пересоздаёт её при подгрузке и при смене материала.
            bool stale = false;
            if (slot.Models != null)
                for (int i = slot.Models.Count - 1; i >= 0; i--)
                    if (slot.Models[i] == null) { slot.Models.RemoveAt(i); stale = true; }

            bool hunting = slot.Models == null || slot.Models.Count == 0;
            // Первые 5 секунд жизни слота ищем каждый кадр — поза встаёт на первом кадре модели.
            // Дальше редкий опрос, чтобы пустой слот не сканировался вечно.
            bool fastHunt = hunting && now - slot.CreatedAt <= 0.5f;

            if (fastHunt || stale || now >= slot.NextScan)
            {
                slot.NextScan = now + (slot.ModelSeen ? 1f : 0.2f);
                CollectModels(slot, def);
            }
            if (slot.Models == null || slot.Models.Count == 0) continue;

            if (!slot.ModelSeen)
            {
                slot.ModelSeen = true;
                var first = slot.Models[0];
                RLog.Msg($"[{def.Label}] slot model first seen {now - slot.CreatedAt:0.00} s after the slot was created, " +
                         $"context={(ctx == CtxRack ? "rack" : "plater")}, slot's own pose: pos={first.localPosition} euler={first.localEulerAngles}");
            }

            var euler = EulerOf(def, ctx);
            var offset = OffsetOf(def, ctx);
            if (euler == Vector3.zero && offset == Vector3.zero) continue;

            var rotation = Quaternion.Euler(euler);   // один раз на слот, не на модель
            for (int i = slot.Models.Count - 1; i >= 0; i--)
            {
                var model = slot.Models[i];
                if (model == null) { slot.Models.RemoveAt(i); continue; }
                if (!Originals.TryGetValue(model.Pointer, out var original))
                {
                    original = new Pose { Position = model.localPosition, Rotation = model.localRotation };
                    Originals[model.Pointer] = original;
                }

                var wantPos = original.Position + offset;
                var wantRot = rotation * original.Rotation;

                // Пишем только при отличии: сеттер грязнит матрицы всего поддерева.
                var curPos = model.localPosition;
                if (curPos.x != wantPos.x || curPos.y != wantPos.y || curPos.z != wantPos.z)
                    model.localPosition = wantPos;

                var curRot = model.localRotation;
                if (curRot.x != wantRot.x || curRot.y != wantRot.y || curRot.z != wantRot.z || curRot.w != wantRot.w)
                    model.localRotation = wantRot;
            }
        }
    }

    private static void CollectModels(Tracked slot, WeaponDef def)
    {
        if (slot.Models == null) slot.Models = new List<Transform>();
        slot.Models.Clear();
        if (string.IsNullOrEmpty(def.SlotModelName)) return;
        foreach (var t in slot.Group.GetComponentsInChildren<Transform>(true))
            if (t != null && t.name == def.SlotModelName) slot.Models.Add(t);
    }

    private static bool HandleKeys()
    {
        var def = TunedWeapon;
        if (Input.GetKeyDown(KeyCode.Insert))
        {
            _moveMode = !_moveMode;
            RLog.Msg($"[{def.Label}] slot pose tuning mode: {(_moveMode ? "MOVE" : "ROTATE")} (slots tracked: {Slots.Count})");
            return false;
        }
        if (Input.GetKeyDown(KeyCode.Delete)) { Report(def); return false; }
        if (!Input.GetKey(KeyCode.RightControl)) return false;

        int x = Axis(KeyCode.RightArrow, KeyCode.LeftArrow);
        int y = Axis(KeyCode.UpArrow, KeyCode.DownArrow);
        int z = Axis(KeyCode.PageDown, KeyCode.PageUp);
        if (x == 0 && y == 0 && z == 0) return false;
        if (Slots.Count == 0)
        {
            RLog.Warning($"[{def.Label}] no slot is tracked: put the weapon into a slot first");
            return false;
        }
        if (_moveMode)
        {
            if (_lastContext == CtxRack) def.RackOffset += new Vector3(x * MoveStep, y * MoveStep, z * MoveStep);
            else def.SlotOffset += new Vector3(x * MoveStep, y * MoveStep, z * MoveStep);
        }
        else
        {
            if (_lastContext == CtxRack) def.RackEuler += new Vector3(y * RotateStep, x * RotateStep, z * RotateStep);
            else def.SlotEuler += new Vector3(y * RotateStep, x * RotateStep, z * RotateStep);
        }
        Report(def);
        WriteFile();
        return true;
    }

    private static int Axis(KeyCode plus, KeyCode minus)
    {
        if (Input.GetKeyDown(plus)) return 1;
        if (Input.GetKeyDown(minus)) return -1;
        return 0;
    }

    private static void Report(WeaponDef def)
    {
        RLog.Msg($"[{def.Label}] slot pose: SlotEuler = {def.SlotEuler}, SlotOffset = {def.SlotOffset} | " +
                 $"RackEuler = {def.RackEuler}, RackOffset = {def.RackOffset} (tuning: {(_lastContext == CtxRack ? "rack" : "plater")})");
    }

    private static void WriteFile()
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# euler/offset = plater, rackEuler/rackOffset = rack. 'x y z' or 'x,y,z'.");
            foreach (var def in PlatedWeapons.All)
            {
                if (def == null) continue;
                sb.AppendLine($"{def.Label}.euler = {Fmt(def.SlotEuler)}");
                sb.AppendLine($"{def.Label}.offset = {Fmt(def.SlotOffset)}");
                sb.AppendLine($"{def.Label}.rackEuler = {Fmt(def.RackEuler)}");
                sb.AppendLine($"{def.Label}.rackOffset = {Fmt(def.RackOffset)}");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, sb.ToString());
            _fileTime = File.GetLastWriteTimeUtc(FilePath);
        }
        catch (Exception e) { RLog.Warning("[SlotPose] cannot write pose file: " + e.Message); }
    }

    private static string Fmt(Vector3 v) =>
        v.x.ToString("0.###", CultureInfo.InvariantCulture) + " " +
        v.y.ToString("0.###", CultureInfo.InvariantCulture) + " " +
        v.z.ToString("0.###", CultureInfo.InvariantCulture);

    private static void CheckFile()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var t = File.GetLastWriteTimeUtc(FilePath);
            if (t == _fileTime) return;
            _fileTime = t;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var s = line.Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                var eq = s.IndexOf('=');
                if (eq <= 0) continue;
                var key = s.Substring(0, eq).Trim();
                var val = s.Substring(eq + 1).Trim();
                var dot = key.LastIndexOf('.');
                if (dot <= 0) continue;
                var def = FindByLabel(key.Substring(0, dot));
                if (def == null || !TryParse(val, out var v)) continue;
                switch (key.Substring(dot + 1))
                {
                    case "euler": def.SlotEuler = v; break;
                    case "offset": def.SlotOffset = v; break;
                    case "rackEuler": def.RackEuler = v; break;
                    case "rackOffset": def.RackOffset = v; break;
                }
            }
            RLog.Msg("[SlotPose] pose loaded from SolafiteGuns_SlotPose.txt");
        }
        catch (Exception e) { RLog.Warning("[SlotPose] cannot read pose file: " + e.Message); }
    }

    private static WeaponDef FindByLabel(string label)
    {
        foreach (var d in PlatedWeapons.All)
            if (d != null && string.Equals(d.Label, label, StringComparison.OrdinalIgnoreCase)) return d;
        return null;
    }

    private static bool TryParse(string s, out Vector3 v)
    {
        v = Vector3.zero;
        var p = s.Contains(',') ? s.Split(',') : s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3) return false;
        if (!float.TryParse(p[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) return false;
        if (!float.TryParse(p[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)) return false;
        if (!float.TryParse(p[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var z)) return false;
        v = new Vector3(x, y, z);
        return true;
    }
    public static void ResetWorld()
    {
        Slots.Clear(); Originals.Clear(); ContextTags.Clear();
        _lastTracked = null; _lastContext = CtxPlater; _moveMode = false;
    }
}

[HarmonyPatch(typeof(ItemStorageHookPoint), "CreateLayoutGroupForItem")]
internal static class SlotPoseCreateGroupPatch
{
    private static void Postfix(int __0, InWorldLayoutItemGroup __result)
    {
        if (__result == null) return;
        var def = PlatedWeapons.Get(__0);
        if (def != null) SlotPose.Track(def, __result);
    }
}