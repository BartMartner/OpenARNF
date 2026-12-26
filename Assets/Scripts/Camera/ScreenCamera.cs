using UnityEngine;

/// <summary>The camera that draws each player's screen to the display.</summary>
[RequireComponent(typeof(Camera))]
public class ScreenCamera : MonoBehaviour
{
    public void ShowQuadrants()
    {
        GetComponent<Camera>().orthographicSize = QuadrantScreenPosition.screenCameraSize;
    }
}
