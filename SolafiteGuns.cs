using RedLoader;
using SonsSdk;
using SonsSdk.Attributes;

namespace SolafiteGuns;

public class SolafiteGuns : SonsMod, IOnBeforeLoadSaveReceiver, IOnAfterSpawnReceiver
{
    private readonly KnifeKeeper _knife = new();

    public SolafiteGuns()
    {
        OnUpdateCallback = () =>
        {
            SolafiteDebug.Update();
            _knife.Update();
        };

        HarmonyPatchAll = true;
    }

    protected override void OnSdkInitialized()
    {
        PlatedWeapons.Prepare();
        SonsSaveTools.Register(_knife);

        // На титуле базы предметов ещё нет: Prepare не найдёт ItemData, и
        // ItemTools.IsItemRegistered внутри RegisterClone бросает NRE.
        // Пропускаем тихо — регистрация повторится из OnBeforeLoadSave / OnGameStart.
        if (PlatedWeapons.Baton.Data != null) StickSpecific.RegisterClone();
    }

    protected override void OnGameStart()
    {
        GameCommands.RegisterFromType(typeof(SolafiteCommands));
        PlatedWeapons.Prepare();
        PlatedWeapons.OnPlayerSpawn();
        StickSpecific.RegisterClone();
        StickSpecific.OnWorldReady();
    }

    protected override void OnSonsSceneInitialized(ESonsScene scene)
    {
        if (scene != ESonsScene.Title) return;
        SlotPose.ResetWorld();
        PlatedWeapons.ResetWorld();
        WorldSpawns.ResetWorld();
        BatteryDecor.ResetWorld();
        _knife.ResetWorld();
        StickSpecific.ResetWorld();
        StickGold.ResetWorld();
        GoldGuard.ResetWorld();
        LogOnChange.ResetWorld();
        SkinningKnifeGate.ResetWorld();
    }

    public void OnBeforeLoadSave() => StickSpecific.RegisterClone();
    public void OnAfterSpawn() => PlatedWeapons.OnPlayerSpawn();
}