using UnityEngine;

public class WfcSource : MonoBehaviour, IWfcSource
{
    public string sceneName => name;
    
    public EnvironmentType EnvironmentType;
    public EnvironmentType environmentType => EnvironmentType;
    public bool ignoreForWfc => false;

    public Int2D Size;
    public Int2D size => Size;
}
