using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace SolafiteGuns;

public class KnifeSaveData
{
    public bool HasKnife = true;
}

public class KnifeKeeper : ICustomSaveable<KnifeSaveData>
{
    private const int KnifeId = 380; // сверь с ID в своём коде спавна

    public string Name => "SolafiteGuns.Knife";
    public bool IncludeInPlayerSave => true;

    private float _timeLeft;

    public KnifeSaveData Save() => new()
    {
        HasKnife = LocalPlayer.Inventory.AmountOf(KnifeId) > 0
    };

    public void Load(KnifeSaveData data)
    {
        _timeLeft = data.HasKnife ? 0f : 15f;
    }

    public void Update()
    {
        if (_timeLeft <= 0f) return;
        if (!LocalPlayer.IsInWorld || LocalPlayer.Inventory == null) return;

        _timeLeft -= Time.unscaledDeltaTime;

        if (LocalPlayer.Inventory.AmountOf(KnifeId) > 0)
        {
            LocalPlayer.Inventory.RemoveItem(KnifeId, 1);
            _timeLeft = 0f;
        }
    }
    public void ResetWorld() { _timeLeft = 0f; }
}