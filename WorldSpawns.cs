using System.Globalization;
using System.IO;
using RedLoader;
using Sons.Gameplay;
using UnityEngine;

namespace SolafiteGuns;

internal sealed class SpawnPoint
{
    public WeaponDef Weapon;
    public Vector3 Position;
    public Vector3 Euler;                  // rotation of the lying weapon, degrees
    public float TriggerDistance = 80f;
    public float AlreadyThereRadius = 3f;
    public string Reported;   // last logged answer, so the log does not repeat every 2 s
    public GameObject Spawned;             // what we created, for live pose tuning
}

/// <summary>
/// Weapons placed in the world. The weapon is spawned when the player comes near the point, but only
/// if the player's inventory has none of it and no pickup of it already lies there.
///
/// Pose tuning of the spawned weapon (Right Shift, so it does not clash with the plater's Right Ctrl):
///   Right Shift + Insert          switch ROTATE / MOVE
///   Right Shift + Up / Down       rotate X +/- 5 deg   |  move Y +/- 1 cm
///   Right Shift + Left / Right    rotate Y -/+         |  move X -/+
///   Right Shift + Home / End      rotate Z -/+         |  move Z -/+
///   Right Shift + Delete          write the current values to the log
/// File UserData/SolafiteGuns_WorldSpawn.txt is re-read every second and overrides the values.
/// </summary>
internal static class WorldSpawns
{
    // The knife lies in the hand of the dead soldier (a static scene object).
    private static readonly SpawnPoint[] Points =
    {
        new SpawnPoint
        {
            Weapon = PlatedWeapons.Knife,
            // in the hand of the dead soldier (a static scene object), tuned in game
            Position = new Vector3(-1609.8435f, 14.418969f, 486.00314f),
            Euler = new Vector3(-30f, 110f, -25f),
        },
    };

    private const float RotateStep = 5f;
    private const float MoveStep = 0.01f;
    private static float _nextCheck;
    private static float _nextFileCheck;
    private static SpawnPoint _tuned;
    private static bool _moveMode;
    private static System.DateTime _fileTime;

    private static string FilePath =>
        Path.Combine(Directory.GetCurrentDirectory(), "UserData", "SolafiteGuns_WorldSpawn.txt");

    public static void Poll()
    {
        HandleKeys();
        ApplyPoses();
        CheckFile();

        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + 2f;
        var cam = Camera.main;
        if (cam == null) return;

        foreach (var point in Points)
        {
            if (!point.Weapon.Prepared) continue;
            float distance = Vector3.Distance(cam.transform.position, point.Position);
            if (distance > point.TriggerDistance) { point.Reported = null; continue; }

            // each check is a full scan, so compute once and only ask the second one if needed
            bool inInventory = PlatedWeapons.InventoryHas(point.Weapon);
            bool alreadyThere = !inInventory && PickupExistsNear(point);

            var report = $"in inventory = {inInventory}, pickup already there = {alreadyThere}";
            if (report != point.Reported)
            {
                point.Reported = report;
                RLog.Msg($"[Spawn] {point.Weapon.Label} point reached ({distance:0} m away): {report}");
            }
            if (inInventory || alreadyThere) continue;
            Spawn(point);
        }
    }

    private static bool PickupExistsNear(SpawnPoint point)
    {
        // our own spawn counts even if stripping physics took its collider away
        if (point.Spawned != null) return true;

        // local physics query instead of enumerating every PickUp in the game
        var hits = Physics.OverlapSphere(point.Position, point.AlreadyThereRadius, ~0,
                                         QueryTriggerInteraction.Collide);
        if (hits == null) return false;
        for (int i = 0; i < hits.Length; i++)
        {
            var c = hits[i];
            if (c == null) continue;
            var p = c.GetComponentInParent<PickUp>();
            if (p == null || p._itemId != point.Weapon.Id) continue;
            if (Vector3.Distance(p.transform.position, point.Position) <= point.AlreadyThereRadius) return true;
        }
        return false;
    }
    // ---------------------------------------------------------------- spawn
    // Every reference argument must be non-null: Il2CppInterop marshals them with
    // Il2CppObjectBaseToPtrNotNull, which throws NullReferenceException on null.
    private static void Spawn(SpawnPoint point)
    {
        var data = point.Weapon.Data;
        if (data == null)
        {
            RLog.Warning($"[Spawn] {point.Weapon.Label}: ItemData is null, cannot spawn");
            return;
        }

        Sons.Inventory.ItemInstance instance = null;
        Bolt.IProtocolToken token = null;
        try
        {
            instance = new Sons.Inventory.ItemInstance(point.Weapon.Id);
            if (instance._data == null) instance.Initialize(point.Weapon.Id);
            var boltData = instance.GetBoltDataToken();
            if (boltData != null) token = boltData.TryCast<Bolt.IProtocolToken>();
            RLog.Msg($"[Spawn] {point.Weapon.Label}: bolt token {(boltData != null ? boltData.GetType().Name : "null")} -> IProtocolToken cast={(token != null)}");
        }
        catch (System.Exception e)
        {
            RLog.Error($"[Spawn] {point.Weapon.Label}: cannot prepare the item instance: {e}");
            if (instance == null)
            {
                RLog.Warning($"[Spawn] {point.Weapon.Label}: item instance is null");
                return;
            }
        }
        if (instance == null || token == null)
        {
            RLog.Warning($"[Spawn] {point.Weapon.Label}: instance={(instance != null)}, token={(token != null)}");
            return;
        }
        RLog.Msg($"[Spawn] {point.Weapon.Label}: instance id={instance._itemID}, " +
                 $"data={(instance._data != null ? instance._data.Name : "null")}, token={token.GetType().Name}");

        GameObject go = null;
        try
        {
            go = TheForest.Items.Utils.ItemUtils.SpawnItemPickup(
                data,
                point.Position,
                Quaternion.Euler(point.Euler),
                Vector3.zero,   // mpVelocity
                true,           // avoidImpacts
                false,          // isDynamic: it lies still in the hand
                false,          // shouldDespawn
                false,          // usePooling
                instance,       // never null
                token,          // never null
                1,              // itemCount
                new Il2CppSystem.Nullable<Vector3>(Vector3.zero),
                new Il2CppSystem.Nullable<Vector3>(Vector3.zero),
                false,          // autoAttach
                true);          // stripPhysics
        }
        catch (System.Exception e)
        {
            RLog.Error($"[Spawn] {point.Weapon.Label}: SpawnItemPickup threw: {e}");
            return;
        }

        if (go == null)
        {
            RLog.Warning($"[Spawn] {point.Weapon.Label}: SpawnItemPickup returned null");
            return;
        }

        point.Spawned = go;
        _tuned = point;
        go.transform.position = point.Position;
        go.transform.rotation = Quaternion.Euler(point.Euler);

        var pickup = go.GetComponentInChildren<PickUp>(true);
        RLog.Msg($"[Spawn] {point.Weapon.Label} spawned: '{go.name}' at {go.transform.position}, " +
                 $"PickUp={(pickup != null ? pickup.name : "none")}, _itemId={(pickup != null ? pickup._itemId : -1)}");
        EnsureFile();
    }

    // ---------------------------------------------------------------- pose
    // Applied every frame: it is one object, and this way the weapon never shows up in a wrong pose
    // while its model is still loading.
    private static void ApplyPoses()
    {
        foreach (var point in Points)
        {
            if (point.Spawned == null) continue;
            point.Spawned.transform.position = point.Position;
            point.Spawned.transform.rotation = Quaternion.Euler(point.Euler);
        }
    }

    private static void HandleKeys()
    {
        if (!Input.GetKey(KeyCode.RightShift)) return;

        if (Input.GetKeyDown(KeyCode.Insert))
        {
            _moveMode = !_moveMode;
            RLog.Msg($"[Spawn] world pose mode: {(_moveMode ? "MOVE" : "ROTATE")}");
            return;
        }
        if (Input.GetKeyDown(KeyCode.Delete)) { Report(_tuned); return; }

        int x = Axis(KeyCode.RightArrow, KeyCode.LeftArrow);
        int y = Axis(KeyCode.UpArrow, KeyCode.DownArrow);
        int z = Axis(KeyCode.PageDown, KeyCode.PageUp);
        if (x == 0 && y == 0 && z == 0) return;

        if (_tuned == null || _tuned.Spawned == null)
        {
            RLog.Warning("[Spawn] nothing spawned yet: come to the spawn point first");
            return;
        }

        if (_moveMode) _tuned.Position += new Vector3(x * MoveStep, y * MoveStep, z * MoveStep);
        else _tuned.Euler += new Vector3(y * RotateStep, x * RotateStep, z * RotateStep);
        Report(_tuned);
        WriteFile();
    }

    private static int Axis(KeyCode plus, KeyCode minus)
    {
        if (Input.GetKeyDown(plus)) return 1;
        if (Input.GetKeyDown(minus)) return -1;
        return 0;
    }

    private static void Report(SpawnPoint point)
    {
        if (point == null) { RLog.Warning("[Spawn] no spawn point to report"); return; }
        RLog.Msg($"[Spawn] {point.Weapon.Label} world pose: " +
                 $"Position = ({F(point.Position.x)}f, {F(point.Position.y)}f, {F(point.Position.z)}f), " +
                 $"Euler = ({F(point.Euler.x)}f, {F(point.Euler.y)}f, {F(point.Euler.z)}f)");
    }

    private static string F(float v) => v.ToString(CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- file
    // Lines:  Knife.pos = -1610.324 15.759 486.874     Knife.euler = 0 90 0
    private static void CheckFile()
    {
        if (Time.unscaledTime < _nextFileCheck) return;
        _nextFileCheck = Time.unscaledTime + 1f;
        try
        {
            if (!File.Exists(FilePath)) { EnsureFile(); return; }
            var written = File.GetLastWriteTimeUtc(FilePath);
            if (written == _fileTime) return;
            _fileTime = written;
            bool any = false;
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var parts = line.Split('=');
                if (parts.Length != 2) continue;
                var key = parts[0].Trim();
                var dot = key.LastIndexOf('.');
                if (dot < 0) continue;
                var point = Find(key.Substring(0, dot));
                if (point == null || !TryParse(parts[1], out var v)) continue;
                var field = key.Substring(dot + 1).ToLowerInvariant();
                if (field == "pos") { point.Position = v; any = true; }
                else if (field == "euler") { point.Euler = v; any = true; }
            }
            if (any) RLog.Msg("[Spawn] world pose loaded from " + Path.GetFileName(FilePath));
        }
        catch (System.Exception e)
        {
            RLog.Warning("[Spawn] cannot read the world pose file: " + e.Message);
        }
    }

    private static void EnsureFile()
    {
        if (File.Exists(FilePath)) return;
        WriteFile();
    }

    private static void WriteFile()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var lines = new System.Collections.Generic.List<string>
            {
                "# World pose of spawned weapons. Edit and save while the game runs (checked every second).",
                "# pos = world position in metres (x y z), euler = rotation in degrees (x y z).",
            };
            foreach (var p in Points)
            {
                lines.Add($"{p.Weapon.Label}.pos = {Fmt(p.Position)}");
                lines.Add($"{p.Weapon.Label}.euler = {Fmt(p.Euler)}");
            }
            File.WriteAllLines(FilePath, lines);
            _fileTime = File.GetLastWriteTimeUtc(FilePath);
        }
        catch (System.Exception e)
        {
            RLog.Warning("[Spawn] cannot write the world pose file: " + e.Message);
        }
    }

    private static string Fmt(Vector3 v) =>
        string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}", v.x, v.y, v.z);

    private static bool TryParse(string text, out Vector3 v)
    {
        v = Vector3.zero;
        var p = text.Split(new[] { ' ', ';', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3) return false;
        if (!float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
            !float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ||
            !float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z)) return false;
        v = new Vector3(x, y, z);
        return true;
    }

    private static SpawnPoint Find(string label)
    {
        foreach (var p in Points) if (p.Weapon.Label == label) return p;
        return null;
    }
    public static void ResetWorld()
    {
        foreach (var p in Points) { if (p == null) continue; p.Spawned = null; p.Reported = null; }
        _tuned = null;
    }
}