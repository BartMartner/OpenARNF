using System.Linq;
using UnityEngine;

/// <summary>Sets the blocks under it to the damage type this room's item gate rolled.</summary>
public class SetByItemGateDamageType : MonoBehaviour, IAbstractDependantObject
{
    public int priority;
    public int m_priority
    {
        get => priority;
        set => priority = value;
    }

    public void CompareWithAbstract(RoomAbstract roomAbstract)
    {
        var damageType = roomAbstract.itemGateRequirements?.requiredDamageType ?? DamageType.Generic;
        if (damageType == 0) damageType = DamageType.Generic;

        var targets = gameObject.GetInterfacesInChildren<ISetByDamageType>().ToList();
        if (targets.Count == 0)
        {
            Debug.LogWarning("SetByItemGateDamageType " + gameObject.name + " had no ISetByDamageTypes in children");
        }

        foreach (var target in targets) target.SetByDamageType(damageType);
    }
}
