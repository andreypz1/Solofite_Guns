using RedLoader;
using SonsSdk;
using SonsSdk.Attributes;

namespace SolafiteGuns;

public class SolafiteGuns : SonsMod, IOnBeforeLoadSaveReceiver
{
    public SolafiteGuns()
    {

        // Uncomment any of these if you need a method to run on a specific update loop.
        OnUpdateCallback = () =>
        {
            SolafiteDebug.Update();
            _knife.Update();
        };
        //OnLateUpdateCallback = MyLateUpdateMethod;
        //OnFixedUpdateCallback = MyFixedUpdateMethod;
        //OnGUICallback = MyGUIMethod;

        // Uncomment this to automatically apply harmony patches in your assembly.
        HarmonyPatchAll = true;
    }

    protected override void OnInitializeMod()
    {
        // Do your early mod initialization which doesn't involve game or sdk references here
        Config.Init();
    }

    protected override void OnSdkInitialized()
    {
        // Do your mod initialization which involves game or sdk references here
        // This is for stuff like UI creation, event registration etc.
        SolafiteGunsUi.Create();
        PlatedWeapons.Prepare();
        SonsSaveTools.Register(_knife);
        StickSpecific.RegisterClone();

        // Add in-game settings ui for your mod.
        // SettingsRegistry.CreateSettings(this, null, typeof(Config));
    }

    protected override void OnGameStart()
    {
        GameCommands.RegisterFromType(typeof(SolafiteCommands));
        PlatedWeapons.Prepare();
        StickSpecific.RegisterClone();
        StickSpecific.OnWorldReady();
    }
    private readonly KnifeKeeper _knife = new();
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
        RLog.Msg("[SolafiteGuns] world state reset on Title");
    }
    public void OnBeforeLoadSave() => StickSpecific.RegisterClone();
}