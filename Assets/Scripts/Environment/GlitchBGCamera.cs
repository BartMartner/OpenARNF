using UnityEngine;

/// <summary>
/// Renders the glitch background with trails: each frame starts from a copy of the last instead of a clear, which
/// does not depend on the render pipeline keeping an uncleared target. Each view has its own textures.
/// </summary>
public class GlitchBGCamera : MonoBehaviour
{
    private Camera _camera;
    public Camera gameCamera;
    private MainCamera _mainCamera;
    private RenderTexture _current;
    private Renderer _history;

    /// <summary>The last frame this camera finished, which the glitch background shows.</summary>
    public RenderTexture texture { get; private set; }
    public Camera camera => _camera;

    public void Awake()
    {
        _camera = GetComponent<Camera>();
        _mainCamera = gameCamera.GetComponent<MainCamera>();
        _mainCamera.glitchBG = this;

        texture = PlayerView.CopyTexture(_camera.targetTexture);
        _current = PlayerView.CopyTexture(_camera.targetTexture);
        Clear(texture);
        Clear(_current);
        _camera.targetTexture = _current;
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = Color.clear;

        _history = CreateHistory();
        _history.SetPropertyBlock(Block(texture));
    }

    private Renderer CreateHistory()
    {
        var quad = new GameObject("GlitchBGHistory");
        quad.transform.SetParent(transform, false);
        quad.transform.localPosition = new Vector3(0, 0, _camera.farClipPlane * 0.5f);
        quad.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var renderer = quad.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = Resources.Load<Material>("Materials/GlitchBGHistory");
        renderer.sortingLayerName = "FarBackground";
        renderer.sortingOrder = short.MinValue;
        renderer.enabled = false;
        return renderer;
    }

    private static MaterialPropertyBlock Block(Texture texture)
    {
        var block = new MaterialPropertyBlock();
        block.SetTexture("_MainTex", texture);
        return block;
    }

    private static void Clear(RenderTexture texture)
    {
        var active = RenderTexture.active;
        RenderTexture.active = texture;
        GL.Clear(true, true, Color.clear);
        RenderTexture.active = active;
    }

    /// <summary>Shows the history quad to this camera alone.</summary>
    public void BeforeRender(Camera rendering) => _history.enabled = rendering == _camera;

    private void OnDestroy()
    {
        Destroy(texture);
        Destroy(_current);
    }

    private void LateUpdate()
    {
        _camera.enabled = !LayoutManager.instance || LayoutManager.instance.EnvironmentFor(_mainCamera ? _mainCamera.player : null) == EnvironmentType.Glitch;
        if (_camera.enabled) { Graphics.CopyTexture(_current, texture); }

        if (_camera.orthographicSize != gameCamera.orthographicSize)
        {
            _camera.orthographicSize = gameCamera.orthographicSize;
        }

        var height = _camera.orthographicSize * 2;
        _history.transform.localScale = new Vector3(height * _camera.aspect, height, 1);
    }
}
