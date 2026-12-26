using UnityEngine;

[CreateAssetMenu(fileName = "NecroluminantSpray", menuName = "Player Energy Weapons/NecroluminantSpray", order = 0)]
public class NecroluminantSpray : PlayerEnergyWeapon
{
    public ProjectileStats projectileStats;
    public float baseDamage;
    public float energyCost;
    public float attackDelay = 0.1f;
    public float scatterArc;

    public override void OnSelect()
    {
        if(_player.light.sprite != _player.light400)
        {
            _player.light.sprite = _player.light200;
        }
        base.OnSelect();
    }

    public override void OnDeselect()
    {
        base.OnDeselect();
        _player.ResetLight();
    }

    public override void OnAttackDown()
    {
        if (_player.state != DamageableState.Alive) return;

        if (_player.energy >= energyCost)
        {
            if (_items.healthBooster) { _stats.CalculateAttackDelay(); }
            _stats.CalculateShotSpeed();
            _stats.CalculateShotSize();
            _stats.CalculateDamage();

            _player.energy -= energyCost;

            var stats = new ProjectileStats(projectileStats);

            stats.team = _attack.projectileStats.team;
            stats.damage = baseDamage;
            stats.speed += _stats.shotSpeedModifier;
            stats.damage *= _stats.damageMultiplier;
            stats.size = Mathf.Clamp(_attack.projectileStats.size, 0, 2);
            stats.homing = _attack.projectileStats.homing;
            stats.homingRadius = _attack.projectileStats.homingRadius;
            stats.creepStats = new CreepStats(projectileStats.creepStats);
            stats.creepStats.damage = stats.creepStats.damage * _stats.damageMultiplier;

            var modifiedAttackDelay = attackDelay * (_attack.attackDelay / Constants.startingAttackDelay);
            _attack.DummyAttack(modifiedAttackDelay);

            var aimingInfo = _aiming.GetAimingInfo();
            var directionMod = (Quaternion.AngleAxis(Random.Range(scatterArc * -0.5f, scatterArc * 0.5f), Vector3.forward) * aimingInfo.direction).normalized;

            //if (_player.onAttack != null) { _player.onAttack(stats, aimingInfo, _attack.arcShots, _attack.fireArc); }

            if (_attack.arcShots > 0)
            {
                for (var i = 0; i < _attack.arcShots; i++)
                {
                    var angleMod = (((float)i / (_attack.arcShots - 1f)) * 2f) - 1f;
                    var shotDirection = (Quaternion.AngleAxis(angleMod * _attack.fireArc / 2, Vector3.forward) * directionMod).normalized;
                    ProjectileManager.instance.Shoot(stats, aimingInfo.origin, shotDirection);
                }
            }
            else
            {
                ProjectileManager.instance.Shoot(stats, aimingInfo.origin, directionMod);
            }
        }
    }
}

