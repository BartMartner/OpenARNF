using System.Collections;
using UnityEngine;

public class LilZurvan : LilShrine
{
    public AudioClip burstSound;
    public GameObject pulsePrefab;

    public override IEnumerator Start()
    {
        _holyNumber = 5;
        effects.Add(TempRegen());
        effects.Add(SearchBurst());
        yield return base.Start();
    }

    private IEnumerable TempRegen()
    {
        yield return null;
        var tempRegen = player.gameObject.AddComponent<TemporaryRegeneration>();
        var tempBoostCount = player.GetComponentsInChildren<TemporaryRegeneration>().Length;
        var bonus = 1f / (tempBoostCount > 3 ? tempBoostCount - 2 : 1);
        tempRegen.Equip(30 * _stats.blessingTimeMod, bonus);
        FXManager.instance.SpawnFX(FXType.AnimeSplode, player.position);
    }

    private IEnumerable SearchBurst()
    {
        if (burstSound) { _audioSource.PlayOneShot(burstSound); }
        Instantiate(pulsePrefab, transform.position, Quaternion.identity, player.transform.parent);

        var map = Automap.For(player);
        yield return new WaitForSeconds(0.33f);
        if (map) map.RevealMap(_mapTracker.gridPosition, 1, true);
        yield return new WaitForSeconds(0.33f);
        if (map) map.RevealMap(_mapTracker.gridPosition, 2, true);
        yield return new WaitForSeconds(0.33f);
        if (map) map.RevealMap(_mapTracker.gridPosition, 3, true);

        SaveGameManager.instance.Save();
    }
}
