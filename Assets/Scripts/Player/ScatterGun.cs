using UnityEngine;

[CreateAssetMenu(fileName = "ScatterGun", menuName = "Player Energy Weapons/ScatterGun", order = 0)]
public class ScatterGun : PlayerEnergyWeapon
{
    public AudioClip shootSound;
    public float baseDamage;
    public float minSpeed;
    public float maxSpeed;
    public float minGravity;
    public float maxGravity;
    public float energyCost;
    public float attackDelay;
    public float fireArc;
    public float arcShots;

    public override void OnAttackDown()
    {
        if (_player.energy >= energyCost)
        {
            _player.energy -= energyCost;
            if (shootSound)
            {
                _animatorAudio.PlayOneShot(shootSound);
            }

            var modifiedAttackDelay = attackDelay * (_attack.attackDelay / Constants.startingAttackDelay);
            _attack.DummyAttack(modifiedAttackDelay);

            var aimingInfo = _aiming.GetAimingInfo();
            var actualArcShots = _attack.arcShots > 0 ? arcShots * _attack.arcShots : arcShots;
            var actualFireArc = _attack.arcShots > 0 ? fireArc * _attack.arcShots * 0.75f : fireArc;

            for (var i = 0; i < actualArcShots; i++)
            {
                var stats = new ProjectileStats();
                stats.team = _player.team;
                stats.type = ProjectileType.Bullet;
                stats.speed = Random.Range(minSpeed, maxSpeed) + _stats.shotSpeedModifier;
                stats.damage = baseDamage * _stats.damageMultiplier;
                stats.gravity = Random.Range(minGravity, maxGravity);
                stats.lockRotation = true;
                stats.ignoreAegis = true;
                stats.canOpenDoors = true;
                stats.homing = _attack.projectileStats.homing;
                stats.homingRadius = _attack.projectileStats.homingRadius;
                stats.size = _attack.projectileStats.size > 1 ? 2 : 1;

                var angleMod = (((float)i / (actualArcShots - 1f)) * 2f) - 1f;
                var shotDirection = (Quaternion.AngleAxis(angleMod * actualFireArc / 2, Vector3.forward) * aimingInfo.direction).normalized;
                ProjectileManager.instance.Shoot(stats, aimingInfo.origin, shotDirection);                
            }
        }
    }
}
