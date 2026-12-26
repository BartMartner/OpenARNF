using UnityEngine;

public class ExitDependentObject : MonoBehaviour, IAbstractDependantObject
{
    public int priority;
    public int m_priority
    {
        get => priority;
        set => priority = value;
    }

    public ExitLimitations exitRequirements;

    public virtual void CompareWithAbstract(RoomAbstract roomAbstract)
    {
        if (!exitRequirements.MatchExists(roomAbstract))
        {
            DestroyImmediate(gameObject);
        }
    }
}
