using System.IO;
using RedLoader;
using UnityEngine;

namespace SolafiteGuns;

/// <summary>
/// Helper for placing items in the world: stand where you like, aim the crosshair at the exact spot on a
/// surface and press PageDown. The player's position, the aimed point on the surface and its normal are
/// written to the log and appended to SolafiteDump_SpawnPoints.txt (in the game folder).
/// </summary>
internal static class SpawnTools
{
    public static void Poll()
    {
    }

    private static void CaptureSpawnPoint()
    {
        var cam = Camera.main;
        if (cam == null) { RLog.Warning("[Spawn] no camera"); return; }

        var origin = cam.transform.position;
        var direction = cam.transform.forward;

        string line;
        if (Physics.Raycast(origin, direction, out var hit, 30f))
        {
            line = $"{System.DateTime.Now:HH:mm:ss} point=({hit.point.x:0.###}, {hit.point.y:0.###}, {hit.point.z:0.###}) " +
                   $"normal=({hit.normal.x:0.###}, {hit.normal.y:0.###}, {hit.normal.z:0.###}) " +
                   $"viewYaw={cam.transform.eulerAngles.y:0.#} surface='{hit.collider.name}' " +
                   $"player=({origin.x:0.###}, {origin.y:0.###}, {origin.z:0.###})";
        }
        else
        {
            line = $"{System.DateTime.Now:HH:mm:ss} nothing hit within 30 m; player=({origin.x:0.###}, {origin.y:0.###}, {origin.z:0.###}) viewYaw={cam.transform.eulerAngles.y:0.#}";
        }

        RLog.Msg("[Spawn] " + line);

        try
        {
            File.AppendAllText(Path.Combine(Directory.GetCurrentDirectory(), "SolafiteDump_SpawnPoints.txt"), line + "\n");
        }
        catch (System.Exception e)
        {
            RLog.Warning("[Spawn] cannot write the spawn point file: " + e.Message);
        }
    }
}
