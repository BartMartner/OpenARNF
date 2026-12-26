using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Copies a room scene into the player replay harness as a standalone course: the room is resolved as a sealed
/// room with no minor item, prefabs are unpacked so later prefab edits cannot move a baseline, and everything
/// that reaches for Core or a layout is removed. The copy is then edited by hand; building never overwrites one.
/// </summary>
public static class PlayerCourseBuilder
{
    private const string k_Menu = "MegaBeast/Player Replay/";
    private const string k_CourseSource = "Assets/Scenes/Rooms/GreyBox/Concepts/GreyBox4x2AllExits01.unity";
    private const string k_CoursePath = PlayerReplayBaselines.root + "Scenes/PlayerCourse.unity";
    private const string k_StationsRoot = "Stations";

    public static readonly string[] stationNames =
    {
        "Runway", "IceStrip", "LowCeiling", "LowGap", "Crawlspace", "Step1", "Slope45", "SlopeShallow",
        "WallShaft", "TallDrop", "PhaseWall1", "PhaseWall3", "CeilingRun", "BuzzsawLane"
    };

    [MenuItem(k_Menu + "Build Course Scene")]
    public static void BuildCourse() => Build(k_CourseSource, k_CoursePath, stationNames);

    [MenuItem(k_Menu + "Pin Selected Room As Course Scene")]
    public static void PinSelectedRoom()
    {
        var source = AssetDatabase.GetAssetPath(Selection.activeObject);
        Build(source, PlayerReplayBaselines.root + "Scenes/" + Path.GetFileNameWithoutExtension(source) + "Course.unity",
            new string[0]);
    }

    [MenuItem(k_Menu + "Pin Selected Room As Course Scene", true)]
    private static bool CanPinSelectedRoom()
    {
        var path = AssetDatabase.GetAssetPath(Selection.activeObject);
        return path.StartsWith("Assets/Scenes/Rooms/") && path.EndsWith(".unity");
    }

    private static void Build(string source, string target, string[] stations)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Leave play mode before building a course scene.");
            return;
        }

        if (File.Exists(target))
        {
            Debug.LogError($"{target} already exists and may hold hand-painted stations. Delete it first to rebuild it.");
            return;
        }

        if (!File.Exists(source))
        {
            Debug.LogError("No room scene at " + source);
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Directory.CreateDirectory(Path.GetDirectoryName(target));
        if (!AssetDatabase.CopyAsset(source, target))
        {
            Debug.LogError($"Could not copy {source} to {target}.");
            return;
        }

        var scene = EditorSceneManager.OpenScene(target, OpenSceneMode.Single);
        var report = new List<string>();
        try
        {
            Strip(scene, report);
            if (stations.Length > 0) AddStations(stations);
            Lightmapping.SetLightingSettingsForScene(scene, null);
            EditorSceneManager.SaveScene(scene);
        }
        catch
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(target);
            Debug.LogError($"Building {target} failed; the partial copy was deleted.");
            throw;
        }

        AssetDatabase.Refresh();
        Debug.Log($"Built {target} from {source}." + (report.Count > 0 ? "\n  " + string.Join("\n  ", report) : "") +
                  (stations.Length > 0 ? $"\nMove each marker under '{k_StationsRoot}' to where its station is painted." : ""));
    }

    private static void Strip(Scene scene, List<string> report)
    {
        foreach (var instance in All<Transform>(scene).Where(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)))
        {
            PrefabUtility.UnpackPrefabInstance(instance.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }

        var dependants = All<MonoBehaviour>(scene).OfType<IAbstractDependantObject>().OrderByDescending(d => d.m_priority).ToArray();
        foreach (var dependant in dependants)
        {
            var behaviour = (MonoBehaviour)dependant;
            if (!behaviour) continue;
            switch (dependant)
            {
                case ExitObjectToggle exit:
                    Seal(exit.exitMatch, exit.exitNotMatch);
                    Object.DestroyImmediate(exit);
                    break;
                case MinorItemObjectToggle item:
                    Seal(item.minorItemExists, item.minorItemDoesNotExists);
                    Object.DestroyImmediate(item);
                    break;
                case MinorItemSpawnPoint:
                    Object.DestroyImmediate(behaviour.gameObject);
                    break;
                default:
                    report.Add($"left {behaviour.GetType().Name} on {behaviour.name}; it only runs under a layout");
                    break;
            }
        }

        Remove(All<CoreLoader>(scene), report);
        Remove(All<RoomTransitionTrigger>(scene), report);
        Remove(All<Transform>(scene).Where(t => t.CompareTag("PlayerStart")), report);
    }

    /// <summary>What the room's toggles do when the layout gives it no exit or item there.</summary>
    private static void Seal(GameObject present, GameObject absent)
    {
        if (present) Object.DestroyImmediate(present);
        if (absent) absent.SetActive(true);
    }

    private static T[] All<T>(Scene scene) where T : Component
    {
        return scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
    }

    private static void Remove<T>(IEnumerable<T> components, List<string> report) where T : Component
    {
        foreach (var component in components.ToArray())
        {
            if (!component) continue;
            report.Add($"removed {component.name} ({typeof(T).Name})");
            Object.DestroyImmediate(component.gameObject);
        }
    }

    private static void AddStations(string[] stations)
    {
        var root = new GameObject(k_StationsRoot);
        var icon = EditorGUIUtility.IconContent("sv_label_1").image as Texture2D;
        for (var i = 0; i < stations.Length; i++)
        {
            var marker = new GameObject(stations[i]);
            marker.transform.SetParent(root.transform, false);
            marker.transform.localPosition = new Vector3(2 + i * 3, 0, 0);
            if (icon) EditorGUIUtility.SetIconForObject(marker, icon);
        }
    }
}
