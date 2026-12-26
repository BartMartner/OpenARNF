using System.Collections;
using System.Linq;
using UnityEngine;

public class DeathmatchPlayer : Player
{
    public bool respawning;
    private ProjectileStats _startingProjectileStats;

    protected override void Start()
    {
        base.Start();

        aegisTime = 0.05f;
        _startingProjectileStats = new ProjectileStats(_attack.projectileStats);
    }

    public void ClearItems()
    {
        _stats.healthUps = 0;
        _stats.energyUps = 0;
        _stats.damageUps = 0;
        _stats.attackUps = 0;
        _stats.speedUps = 0;
        _stats.shotSpeedUps = 0;

        _items.Clear();

        _attack.projectileStats = new ProjectileStats(_startingProjectileStats);

        _weaponWheel.DestroyAll();

        _specialMoves.DestroyAll();

        _followerGroup.DestroyAll();
  
        _items.MatchItems(true); //calls ResetAbilities();

        mainRenderer.material = material;
    }

    public override void Respawn(bool fatigue = true)
    {
        base.Respawn(fatigue);

        _collider2D.enabled = true;
        FXManager.instance.SpawnFX(FXType.Teleportation, transform.position, false, false, transform.rotation != Quaternion.identity);
        energy = maxEnergy;
        health = maxHealth;
        EndFatigue();
    }

    protected override IEnumerator DeathRoutine()
    {
        if (DeathmatchManager.instance) { DeathmatchManager.instance.deaths[team]++; }

        _specialMoves.DeathStop();

        if (_items.activatedItem)
        {
            Destroy(_items.activatedItem);
        }

        statusEffects.Clear();

        mainRenderer.enabled = true;
        mainRenderer.material.SetColor(Flasher.FlashColor, Constants.blasterGreen);

        var timer = 0f;
        var time = 1f;
        while (timer < time)
        {
            var progress = (time - timer) / time;
            timer += Time.unscaledDeltaTime;
            mainRenderer.material.SetFloat(Flasher.FlashAmount, progress);
            yield return null;
        }

        DamageLatchers(10000, DamageType.Generic);

        _collider2D.enabled = false;
        mainRenderer.enabled = false;
        DeathmatchManager.instance.SpawnDeathParticles(transform.position);

        if (_followerGroup.followers.Count > 0)
        {
            yield return _followerGroup.DestroyFollowers();
        }
        else
        {
            yield return new WaitForSeconds(1);
        }

        DeathmatchManager.instance.RespawnPlayer(this);
    }

    public override bool HurtKnocback(float damage, GameObject source = null, DamageType damageType = DamageType.Generic, bool ignoreAegis = false, bool knockBack = true)
    {
        if (health <= 0) return false;
        var result = base.HurtKnocback(damage, source, damageType, ignoreAegis, knockBack);
        if(result && health <= 0)
        {
            var hasTeam = source?.GetComponent<IHasTeam>();
            if(hasTeam == null || !DeathmatchManager.instance.AwardPoints(hasTeam.team, team))
            {
                //if the player dies from a hazard they lose a point
                DeathmatchManager.instance.AwardPoints(team, team);
            }
        }
        return result;
    }

    public override void HandleDamage(float damageAmount)
    {
        damageAmount = Mathf.Clamp(damageAmount * 0.5f, 0, maxHealth * 0.6f);
        base.HandleDamage(damageAmount);
    }
}
