using UnityEngine;

/// <summary>Multiplies the view by the light texture of whichever camera is about to render.</summary>
public class LightScreen : MonoBehaviour
{
    private static readonly int _mainTex = Shader.PropertyToID("_MainTex");

    private Renderer _renderer;
    private MaterialPropertyBlock _block;
    private Texture _lightTexture;

    private void Awake()
    {
        _renderer = GetComponent<Renderer>();
        _renderer.sortingLayerName = "Foreground1";
        _renderer.sortingOrder = 1000;
        _block = new MaterialPropertyBlock();
    }

    private void OnEnable() => CameraParallax.Add(this);

    private void OnDisable() => CameraParallax.Remove(this);

    public void Sample(Texture lightTexture)
    {
        if (_lightTexture == lightTexture) return;
        _lightTexture = lightTexture;
        _block.SetTexture(_mainTex, lightTexture);
        _renderer.SetPropertyBlock(_block);
    }
}
