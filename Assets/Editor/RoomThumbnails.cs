using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Pictures of rooms, rendered from each room scene by a temporary orthographic camera framed on the
/// room's cells, and kept as PNGs in Layout Info.
/// </summary>
public static class RoomThumbnails
{
    /// <summary>
    /// Output resolution, in pixels per world unit: half the art's native 16, so a 1x1 room comes out
    /// 192x112.
    /// </summary>
    public const int PixelsPerUnit = 8;

    /// <summary>
    /// Rendered this many times larger, then halved step by step.
    /// </summary>
    private const int Supersample = 2;

    private const string RoomScenesFolder = "Assets/Scenes/Rooms";

    public static string Folder => LayoutInfo.PathTo("RoomThumbnails");

    public static string PathFor(string sceneName) => Path.Combine(Folder, sceneName + ".png");

    private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

    /// <summary>The room's thumbnail, or null when none has been exported. Misses are cached too.</summary>
    public static Texture2D Get(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return null;
        if (Cache.TryGetValue(sceneName, out var cached)) return cached;

        Texture2D texture = null;
        var path = PathFor(sceneName);
        if (File.Exists(path))
        {
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            if (!texture.LoadImage(File.ReadAllBytes(path)))
            {
                Object.DestroyImmediate(texture);
                texture = null;
            }
        }

        Cache[sceneName] = texture;
        return texture;
    }

    /// <summary>Drops every loaded thumbnail, so the next request rereads the folder.</summary>
    public static void ClearCache()
    {
        foreach (var texture in Cache.Values)
        {
            if (texture != null) Object.DestroyImmediate(texture);
        }

        Cache.Clear();
    }

    private static void Forget(string sceneName)
    {
        if (Cache.TryGetValue(sceneName, out var texture) && texture != null) Object.DestroyImmediate(texture);
        Cache.Remove(sceneName);
    }

    /// <summary>
    /// The world rectangle a room's cells cover. The centre of the room's top left cell is at the Room's
    /// origin.
    /// </summary>
    public static Rect WorldBounds(Room room)
    {
        var size = room.roomInfo.size;
        var origin = room.transform.position;
        var width = size.x * Constants.roomWidth;
        var height = size.y * Constants.roomHeight;
        return new Rect(origin.x - Constants.roomWidth * 0.5f, origin.y + Constants.roomHeight * 0.5f - height, width, height);
    }

    /// <summary>Renders the room in the open scene and writes its thumbnail. Returns the path written.</summary>
    public static string Capture(Room room)
    {
        var sceneName = room.gameObject.scene.name;
        var size = room.roomInfo.size;
        if (size.x <= 0 || size.y <= 0)
        {
            Debug.LogWarning($"[thumbnails] {sceneName} has no size yet - run Find and Assign Data first");
            return null;
        }

        BuildTilemaps(room.gameObject.scene);
        var bounds = WorldBounds(room);
        var width = Mathf.RoundToInt(bounds.width * PixelsPerUnit);
        var height = Mathf.RoundToInt(bounds.height * PixelsPerUnit);

        var cameraObject = new GameObject("RoomThumbnailCamera") { hideFlags = HideFlags.HideAndDontSave };
        var previousActive = RenderTexture.active;
        var renderTextures = new List<RenderTexture>();

        try
        {
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = bounds.height * 0.5f;
            camera.aspect = bounds.width / bounds.height;
            camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, -100f);
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 1000f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = ~LayerMask.GetMask("UI");

            var scale = Supersample;
            var target = RenderTexture.GetTemporary(width * scale, height * scale, 24, RenderTextureFormat.ARGB32);
            renderTextures.Add(target);
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;

            while (scale > 1)
            {
                scale /= 2;
                var half = RenderTexture.GetTemporary(width * scale, height * scale, 0, RenderTextureFormat.ARGB32);
                half.filterMode = FilterMode.Bilinear;
                target.filterMode = FilterMode.Bilinear;
                renderTextures.Add(half);
                Graphics.Blit(target, half);
                target = half;
            }

            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            var png = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);

            Directory.CreateDirectory(Folder);
            var path = PathFor(sceneName);
            File.WriteAllBytes(path, png);
            Forget(sceneName);
            return path;
        }
        finally
        {
            RenderTexture.active = previousActive;
            foreach (var renderTexture in renderTextures) RenderTexture.ReleaseTemporary(renderTexture);
            Object.DestroyImmediate(cameraObject);
        }
    }

    /// <summary>
    /// Builds every tilemap's meshes in the scene now, rather than on a later editor Update.
    /// </summary>
    private static void BuildTilemaps(UnityEngine.SceneManagement.Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var tilemap in root.GetComponentsInChildren<CreativeSpore.SuperTilemapEditor.STETilemap>(true))
            {
                tilemap.Refresh(refreshMesh: true, refreshMeshCollider: false);
                tilemap.UpdateMeshImmediate();
            }
        }
    }

    [MenuItem("MegaBeast/Layout Generation/Export Room Thumbnails (Missing Only)")]
    public static void ExportMissing() => ExportScenes(onlyMissing: true);

    [MenuItem("MegaBeast/Layout Generation/Export Room Thumbnails (All)")]
    public static void ExportAll() => ExportScenes(onlyMissing: false);

    /// <summary>
    /// Opens every room scene in turn and captures it. Scenes are opened and never saved, and whatever was
    /// open beforehand is put back afterwards.
    /// </summary>
    private static void ExportScenes(bool onlyMissing)
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var scenePaths = AssetDatabase.FindAssets("t:Scene", new[] { RoomScenesFolder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => !onlyMissing || !File.Exists(PathFor(Path.GetFileNameWithoutExtension(p))))
            .OrderBy(p => p)
            .ToList();

        var setup = Application.isBatchMode ? null : EditorSceneManager.GetSceneManagerSetup();
        int written = 0, skipped = 0;

        try
        {
            for (var i = 0; i < scenePaths.Count; i++)
            {
                var path = scenePaths[i];
                var name = Path.GetFileNameWithoutExtension(path);
                if (!Application.isBatchMode &&
                    EditorUtility.DisplayCancelableProgressBar("Room Thumbnails", $"{name} ({i + 1}/{scenePaths.Count})",
                        i / (float)scenePaths.Count))
                {
                    break;
                }

                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var room = scene.GetRootGameObjects()
                    .Select(root => root.GetComponentInChildren<Room>(true))
                    .FirstOrDefault(r => r != null);

                if (room == null || room.name.Contains("Template") || room.roomInfo.environmentType == EnvironmentType.GreyBox)
                {
                    skipped++;
                    continue;
                }

                if (Capture(room) != null) written++;
                else skipped++;
            }
        }
        finally
        {
            if (!Application.isBatchMode)
            {
                EditorUtility.ClearProgressBar();
                if (setup != null && setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
        }

        ClearCache();
        Debug.Log($"[thumbnails] wrote {written}, skipped {skipped} (no Room, template or grey box) to {LayoutInfo.Describe("RoomThumbnails")}");
    }
}
