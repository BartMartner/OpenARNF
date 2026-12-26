using System.Collections;

public class LilTyr : LilShrine
{
    public override IEnumerator Start()
    {
        _holyNumber = 3;
        effects.Add(TempDamage());
        effects.Add(TempShotSize());
        yield return base.Start();
    }

    protected IEnumerable TempDamage()
    {
        yield return null;
        _powers.AddTempStatMod(PlayerStatType.Damage, Constants.defaultTempBuffRank);        
        FXManager.instance.SpawnFX(FXType.AnimeSplode, player.position);
    }

    protected IEnumerable TempShotSize()
    {
        yield return null;
        _powers.AddTempStatMod(PlayerStatType.ShotSize, Constants.defaultTempBuffRank);
        FXManager.instance.SpawnFX(FXType.AnimeSplode, player.position);
    }
}
