using System.Collections;
using UnityEngine;

public class LilPhaestus : LilShrine
{
    public override IEnumerator Start()
    {
        _holyNumber = 6;
        effects.Add(StatMod());
        effects.Add(TempCelestialCharge());
        yield return base.Start();
    }

    private IEnumerable StatMod()
    {
        yield return new WaitForSeconds(1f);
        var tempBoostCount = player.GetComponentsInChildren<TemporaryEnergyRegen>().Length;
        var bonus = 1f / (tempBoostCount > 3 ? tempBoostCount - 2 : 1);
        var tempEnergyRegen = player.gameObject.AddComponent<TemporaryEnergyRegen>();
        tempEnergyRegen.Equip(60 * _stats.blessingTimeMod, bonus);
        FXManager.instance.SpawnFX(FXType.AnimeSplode, player.position);
    }

    private IEnumerable TempCelestialCharge()
    {
        yield return null;
        var tempCelestialCharge = player.gameObject.AddComponent<TemporaryCelestialCharge>();
        tempCelestialCharge.Equip(30 * _stats.blessingTimeMod);
    }
}
