using UnityEngine;

public interface IWfcSource
{
    public string sceneName { get; }
    public EnvironmentType environmentType { get; }
    
    public bool ignoreForWfc { get; }
    public GameObject gameObject { get; }
    public Transform transform { get; }
    
    public Int2D size { get; }
}