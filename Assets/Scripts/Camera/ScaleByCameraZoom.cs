using UnityEngine;

public class ScaleByCameraZoom : MonoBehaviour
{
    private Vector3 _originalScale;

    private void Awake()
    {
        _originalScale = transform.localScale;
    }

    private void OnEnable() => CameraParallax.Add(this);

    private void OnDisable() => CameraParallax.Remove(this);

    public void Scale(float zoomScale)
    {
        var scale = _originalScale * zoomScale;
        if (transform.localScale != scale) { transform.localScale = scale; }
    }
}
