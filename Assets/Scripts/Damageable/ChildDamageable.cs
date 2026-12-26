using UnityEngine;
using System.Collections.Generic;

public class ChildDamageable : MonoBehaviour, IDamageable, IReceivesStatusEffects
{
    public Damageable parent;
    public bool targetable => parent.targetable;
    public Vector3 position => transform.position;

    public DamageableState state
    {
        get => parent.state;
        set => parent.state = value;
    }

    public void Awake()
    {
        if(!parent)
        {
            parent = GetComponentInParent<Damageable>();
        }
    }

    public bool Hurt(float damage, GameObject source = null, DamageType damageType = DamageType.Generic, bool ignoreAegis = false)
    {
        return parent.Hurt(damage, source, damageType, ignoreAegis);
    }
    
    public void ApplyStatusEffects(IEnumerable<StatusEffect> statusEffects, Team team)
    {
        parent.ApplyStatusEffects(statusEffects, team);
    }
}
