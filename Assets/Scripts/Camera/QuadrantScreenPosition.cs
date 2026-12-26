using UnityEngine;

/// <summary>Places a player's screen in their quadrant of the screen camera's view, keeping the game's aspect ratio.</summary>
public class QuadrantScreenPosition : MonoBehaviour
{
    /// <summary>The screen camera's orthographic size that shows all four quadrants.</summary>
    public const float screenCameraSize = 1;

    public int playerId;
    private Vector2 _lastScreenSize;

    public void LateUpdate()
    {
        var screenSize = new Vector2(Screen.width, Screen.height);
        if (screenSize != _lastScreenSize)
        {
            var actualAspectRatio = screenSize.x / screenSize.y;
            var positon = new Vector2(actualAspectRatio, 1) * (screenCameraSize / 2);
            if (playerId == 0 || playerId == 2) { positon.x *= -1; }
            if (playerId == 2 || playerId == 3) { positon.y *= -1; }
            transform.position = positon;
            _lastScreenSize = screenSize;
        }
    }
}
