using UnityEngine;

/// <summary>Renders the light layers into a texture of its own, just before its game camera renders.</summary>
public class LightCamera : MonoBehaviour
{
    private Camera _camera;
    public Camera gameCamera;

    public void Awake()
    {
        _camera = GetComponent<Camera>();
        _camera.targetTexture = PlayerView.CopyTexture(_camera.targetTexture);
        _camera.depth = gameCamera.depth - 1;
        gameCamera.GetComponent<MainCamera>().lightCamera = _camera;
    }

    private void OnDestroy() => Destroy(_camera.targetTexture);

    private void LateUpdate()
    {
        if (_camera.orthographicSize != gameCamera.orthographicSize)
        {
            _camera.orthographicSize = gameCamera.orthographicSize;
        }
    }
}
