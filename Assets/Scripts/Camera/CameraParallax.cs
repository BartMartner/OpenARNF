using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Places every parallax layer, scales every zoom-scaled object and binds the view's light and glitch background
/// textures for each of a view's cameras just before it renders. A room's layers are hidden from a view whose player is in another room.
/// </summary>
public static class CameraParallax
{
    private const float _hiddenDistance = 1000;
    private static readonly List<ParallaxLayer> _layers = new();
    private static readonly List<ScaleByCameraZoom> _scalers = new();
    private static readonly List<LightScreen> _lightScreens = new();
    private static readonly List<GlitchBGTexture> _glitchBGs = new();

    static CameraParallax()
    {
        Camera.onPreCull += BeforeRender;
        RenderPipelineManager.beginCameraRendering += (_, camera) => BeforeRender(camera);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        _layers.Clear();
        _scalers.Clear();
        _lightScreens.Clear();
        _glitchBGs.Clear();
    }

    public static void Add(ParallaxLayer layer) => _layers.Add(layer);
    public static void Remove(ParallaxLayer layer) => _layers.Remove(layer);
    public static void Add(ScaleByCameraZoom scaler) => _scalers.Add(scaler);
    public static void Remove(ScaleByCameraZoom scaler) => _scalers.Remove(scaler);
    public static void Add(LightScreen screen) => _lightScreens.Add(screen);
    public static void Remove(LightScreen screen) => _lightScreens.Remove(screen);
    public static void Add(GlitchBGTexture background) => _glitchBGs.Add(background);
    public static void Remove(GlitchBGTexture background) => _glitchBGs.Remove(background);

    private static void BeforeRender(Camera camera)
    {
        foreach (var view in MainCamera.all)
        {
            if (view.glitchBG) { view.glitchBG.BeforeRender(camera); }
        }

        var game = GameCamera(camera);
        if (!game) return;

        var position = game.transform.position;
        var hiddenPosition = position - game.transform.forward * _hiddenDistance;
        var playerRoom = PlayerRoom(game);
        foreach (var layer in _layers)
        {
            if (playerRoom && layer.room && layer.room != playerRoom) { layer.Hide(hiddenPosition); }
            else { layer.Show(position); }
        }

        var zoom = game.currentZoomScale;
        foreach (var scaler in _scalers) { scaler.Scale(zoom); }

        if (game.lightCamera)
        {
            foreach (var screen in _lightScreens) { screen.Sample(game.lightCamera.targetTexture); }
        }

        if (game.glitchBG)
        {
            foreach (var background in _glitchBGs) { background.Sample(game.glitchBG.texture); }
        }
    }

    /// <summary>The game camera of the view <paramref name="camera"/> belongs to.</summary>
    private static MainCamera GameCamera(Camera camera)
    {
        foreach (var game in MainCamera.all)
        {
            if (game.camera == camera || game.lightCamera == camera || (game.glitchBG && game.glitchBG.camera == camera)) return game;
        }
        return null;
    }

    private static Room PlayerRoom(MainCamera camera) =>
        LayoutManager.instance && camera.player ? LayoutManager.instance.RoomFor(camera.player) : null;
}
