using UnityEngine;

/// <summary>Builds a player's camera rig and map from their prefabs, each with its own render textures and materials.</summary>
public static class PlayerView
{
    public static MainCamera Create(GameObject prefab, Player player, int index, Transform parent)
    {
        var view = Object.Instantiate(prefab, parent);
        view.name = $"{prefab.name} ({index})";

        var camera = view.GetComponentInChildren<MainCamera>(true);
        camera.renderT384 = CopyTexture(camera.renderT384);
        camera.renderT768 = CopyTexture(camera.renderT768);
        camera.renderMat384 = CopyMaterial(camera.renderMat384, camera.renderT384);
        camera.renderMat768 = CopyMaterial(camera.renderMat768, camera.renderT768);
        camera.player = player;
        camera.SetPixelPerfect();
        if (camera.audioListener) { camera.audioListener.enabled = index == 0; }
        player.mainCamera = camera;

        var fade = view.GetComponentInChildren<TransitionFade>(true);
        var fadeCamera = fade.GetComponent<Camera>();
        fadeCamera.targetTexture = CopyTexture(fadeCamera.targetTexture);
        fade.transitionFadeScreen.material = CopyMaterial(fade.transitionFadeScreen.sharedMaterial, fadeCamera.targetTexture);
        return camera;
    }

    public static Automap CreateMap(Automap prefab, Player player, Transform parent)
    {
        var map = Object.Instantiate(prefab, parent, false);
        map.name = prefab.name;
        map.player = player;
        return map;
    }

    public static RenderTexture CopyTexture(RenderTexture original)
    {
        var copy = new RenderTexture(original.descriptor) { filterMode = original.filterMode, name = original.name + " (view)" };
        copy.Create();
        return copy;
    }

    private static Material CopyMaterial(Material original, Texture texture) => new(original) { mainTexture = texture };
}
