using UnityEngine;

/// <summary>Shows the glitch background of whichever view is about to render.</summary>
public class GlitchBGTexture : MonoBehaviour
{
    private static readonly int _mainTex = Shader.PropertyToID("_MainTex");

    private Renderer _renderer;
    private MaterialPropertyBlock _block;
    private Texture _texture;

    private void Awake()
    {
        _renderer = GetComponent<Renderer>();
        _block = new MaterialPropertyBlock();
    }

    private void Start()
    {
        _renderer.sortingLayerName = "FarBackground";
    }

    private void OnEnable() => CameraParallax.Add(this);

    private void OnDisable() => CameraParallax.Remove(this);

    public void Sample(Texture texture)
    {
        if (_texture == texture) return;
        _texture = texture;
        _renderer.GetPropertyBlock(_block);
        _block.SetTexture(_mainTex, texture);
        _renderer.SetPropertyBlock(_block);
    }
}
