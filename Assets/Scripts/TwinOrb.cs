using System.Collections;
using UnityEngine;

public class TwinOrb : TrailFollower
{
    private static readonly int Aiming = Animator.StringToHash("Aiming");
    private static readonly int Shoot1 = Animator.StringToHash("Shoot");
    private Animator _animator;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
    }

    public override IEnumerator Start()
    {
        yield return base.Start();
        _attack.onBolt += Shoot;
    }

    public override void Update()
    {
        base.Update();
        _animator.SetFloat(Aiming, player.spiderForm ? 0 : _aiming.aim);
    }

    public void Shoot(ProjectileStats stats, AimingInfo aimingInfo, int arcShots, float fireArc)
    {
        aimingInfo.origin = transform.position;
        var statsCopy = new ProjectileStats(stats);
        statsCopy.canOpenDoors = false;

        _animator.SetTrigger(Shoot1);

        if (arcShots > 0)
        {
            ProjectileManager.instance.ArcShoot(statsCopy, aimingInfo.origin, aimingInfo.direction, arcShots, fireArc);
        }
        else
        {
            ProjectileManager.instance.Shoot(statsCopy, aimingInfo);
        }
    }

    public override void OnDestroy()
    {
        if (_attack) { _attack.onBolt -= Shoot; }
        base.OnDestroy();
    }
}
