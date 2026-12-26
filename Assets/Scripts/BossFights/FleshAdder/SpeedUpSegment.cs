using UnityEngine;

public class SpeedUpSegment : MonoBehaviour
{
    private ChildDamageable _childDamageable;
    public GameObject light;
    private ProjectileDeflector _deflector;
    private DamageCreatureTrigger _damageBounds;

    public void Awake()
    {
        _childDamageable = GetComponent<ChildDamageable>();
        _deflector = GetComponent<ProjectileDeflector>();
        _damageBounds = GetComponentInChildren<DamageCreatureTrigger>();
    }

    public void OnSpeedUpStart()
    {
        _childDamageable.enabled = false;
        light.SetActive(true);
        _deflector.enabled = true;
        _damageBounds.damage = 3;
    }

    public void OnSpeedUpEnd()
    {
        _childDamageable.enabled = true;
        light.SetActive(false);
        _deflector.enabled = false;
        _damageBounds.damage = 2;
    }
}
