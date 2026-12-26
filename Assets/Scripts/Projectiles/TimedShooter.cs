using UnityEngine;
using System.Collections;

public class TimedShooter : Shooter, IPausable
{
    public float shootTime = 1;
    public float shootCounter;
    [Range(0, 1)]
    [Tooltip("Fraction of shootTime to start the counter at, so identical shooters can be staggered out of sync.")]
    public float preWarm;
    public bool randomStartDelay;
    public bool resetOnPause;

    protected override void Start()
    {
        base.Start();
        // Only when asked, so a shootCounter authored on the prefab or the instance still stands.
        if (randomStartDelay) { shootCounter = Random.Range(0, shootTime * 0.8f); }
        else if (preWarm > 0) { shootCounter = preWarm * shootTime; }
    }

    private void Update()
    {
        if(LayoutManager.RoomPaused(transform.position)) { return; }

        if (!_shooting)
        {
            shootCounter += Time.deltaTime;
            if (shootCounter > shootTime - preShootDelay) { Shoot(); }
        }
    }

    public override IEnumerator ProjectileMotionShootCoroutine(Vector3 angle)
    {
        shootCounter = 0;
        return base.ProjectileMotionShootCoroutine(angle);
    }

    public override IEnumerator ShootCoroutine()
    {
        shootCounter = 0;
        return base.ShootCoroutine();
    }

    public override void Unpause()
    {
        base.Unpause();
        if (resetOnPause) { shootCounter = 0; }
    }
}
