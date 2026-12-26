using System.Collections;
using UnityEngine;

public class LilOrphy : LilShrine
{
    public override IEnumerator Start()
    {
        _holyNumber = 9;
        effects.Add(TempShieldOrbs());
        effects.Add(SpawnBots());
        yield return base.Start();
    }

    protected IEnumerable SpawnBots()
    {         
        for (var i = 0; i < 9; i++)
        {
            yield return new WaitForSeconds(1f / 12f);
            _followerGroup.SpawnNanobot(transform.position);
        }
        yield return new WaitForSeconds(1f / 12f);
    }

    protected IEnumerable TempShieldOrbs()
    {
        yield return null;
        var tempOrbs = player.gameObject.AddComponent<TemporaryShieldOrbs>();
        tempOrbs.Equip(30 * _stats.blessingTimeMod);
    }
}
