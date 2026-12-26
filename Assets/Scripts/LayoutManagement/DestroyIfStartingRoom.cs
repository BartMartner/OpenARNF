using UnityEngine;

public class DestroyIfStartingRoom : MonoBehaviour, IAbstractDependantObject
{
    public int priority;
    public int m_priority
    {
        get => priority;
        set => priority = value;
    }

    public void CompareWithAbstract(RoomAbstract roomAbstract)
    {
        if(roomAbstract.isStartingRoom)
        {
            DestroyImmediate(gameObject);
        }
    }
}
