using System.Collections.Generic;
using UnityEngine;

public class DamageEventTrigger : BaseEvent, IDamageable
{
    public bool targetable => true;
    public Vector3 position => transform.position;

    public DamageableState state
    {
        get => DamageableState.Alive;

        set => Debug.LogWarning("The damageable state of a DamageTrigger cannot be set.");
    }

    public bool Hurt(float damage, GameObject source = null, DamageType damageType = DamageType.Generic, bool ignoreAegis = false)
    {
        if (!_eventCycleActive)
        {
            StartEvent();
            return true;
        }
        else
        {
            return false;
        }
    }
}
