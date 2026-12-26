using UnityEngine;

[CreateAssetMenu(fileName = "NewProjectileEnergyWeapon", menuName = "Player Energy Weapons/Projectile Energy Weapon", order = 0)]
public class ProjectileEnergyWeapon : PlayerEnergyWeapon
{
    public ProjectileStats projectileStats;
    public AudioClip shootSound;
    public float baseDamage;
    public bool useDamageMultiplier = true;
    public bool useShotSpeedMultiplier = true;
    public bool useRateOfFire = true;
    public bool useHoming = true;
    public bool useSize = true;
    public bool useScaling = true;
    public float energyCost;
    public float attackDelay = 0.3f;

    public override void OnAttackDown()
    {
        if (_player.state != DamageableState.Alive) return;

        var realEnergyCost = energyCost;
        if(_aiming.rotaryShot) { realEnergyCost /= 2; }

        if (_player.energy >= realEnergyCost)
        {
            if (_items.healthBooster) { _stats.CalculateAttackDelay(); }
            _stats.CalculateShotSpeed();
            _stats.CalculateShotSize();
            _stats.CalculateDamage();

            _player.energy -= realEnergyCost;
            if (shootSound) { _animatorAudio.PlayOneShot(shootSound); }
            
            var stats = new ProjectileStats(projectileStats);

            stats.team = _attack.projectileStats.team;
            stats.damage = baseDamage;
            
            if(useShotSpeedMultiplier)
            {
                stats.speed += _stats.shotSpeedModifier;
            }

            if (useDamageMultiplier)
            {
                stats.damage *= _stats.damageMultiplier;   
            }            

            if(useSize)
            {
                stats.size = Mathf.Clamp(_attack.projectileStats.size, 0, 2);
            }

            if(useScaling)
            {
                stats.sizePerSecond += _attack.projectileStats.sizePerSecond;
            }

            if(useHoming)
            {
                stats.homing = _attack.projectileStats.homing;
                stats.homingRadius = _attack.projectileStats.homingRadius;
            }

            if (useRateOfFire)
            {
                var modifiedAttackDelay = attackDelay * (_attack.attackDelay / Constants.startingAttackDelay);
                _attack.StartCoroutine(_attack.Attack(stats, modifiedAttackDelay));
            }
            else
            {
                _attack.StartCoroutine(_attack.Attack(stats, attackDelay));
            }
        }
    }
}
