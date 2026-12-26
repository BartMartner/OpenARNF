#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The objects a Player needs outside Core, built in a fixed order: input, managers, camera, the player prefab,
/// then the PlayerManager, whose Awake registers the player as player1.
/// </summary>
public class PlayerReplayRig
{
    private readonly List<GameObject> _objects = new();
    private IInputBackend _previousBackend;

    public Player player { get; private set; }
    public ReplayPlayerInput input { get; private set; }
    public MainCamera camera { get; private set; }

    /// <param name="live">When set, player 0 plays this controller and the recording is written as it goes.</param>
    public void Build(PlayerReplayRecording recording, IPlayerInput live = null)
    {
        _previousBackend = GameInput.backend;
        input = new ReplayPlayerInput(0, recording, strict: true, live: live);
        GameInput.backend = new ReplayInputBackend(input);

        Random.InitState(recording.seed);

        Spawn("Assets/Prefabs/FX/FXManager.prefab");
        Spawn("Assets/Prefabs/Managers/ProjectileManager.prefab");
        if (!AudioManager.instance) Spawn("Assets/Prefabs/Managers/AudioManager.prefab");
        Add<ResourcePrefabManager>("ResourcePrefabManager");

        var station = StationPosition(recording.station);
        camera = SpawnCamera().GetComponentInChildren<MainCamera>();
        camera.transform.position = new Vector3(station.x, station.y, camera.transform.position.z);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(recording.prefab);
        var playerObject = Object.Instantiate(prefab, station, Quaternion.identity);
        _objects.Add(playerObject);
        player = playerObject.GetComponent<Player>();
        player.mainCamera = camera;

        Add<PlayerManager>("PlayerManager");
        camera.player = player;
        Add<NPCDialogueManager>("NPCDialogueManager");
    }

    /// <summary>Applied once every Start has run.</summary>
    public void Setup(PlayerReplayRecording recording)
    {
        if (recording.items.Count > 0)
        {
            var items = player.GetComponent<PlayerItems>();
            items.itemsPossessed = recording.items.Select(i => (MajorItem)System.Enum.Parse(typeof(MajorItem), i)).ToList();
            items.MatchItems(false, SpriteMakerMode.Skip);
        }

        PlayerManager.instance.allowWallJump = recording.wallJump;
    }

    public void Teardown()
    {
        // A fired projectile unparents itself from ProjectileManager and reads PlayerManager.instance every frame.
        foreach (var p in Object.FindObjectsByType<Projectile>(FindObjectsInactive.Include))
        {
            Object.Destroy(p.gameObject);
        }

        foreach (var o in _objects)
        {
            if (o) Object.Destroy(o);
        }

        _objects.Clear();
        GameInput.backend = _previousBackend;
    }

    private static Vector3 StationPosition(string station)
    {
        var parts = station.Split(',');
        if (parts.Length == 2 &&
            float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
            float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
        {
            return new Vector3(x, y, 0);
        }

        var marker = GameObject.Find(station);
        if (!marker) throw new System.InvalidOperationException("No station named " + station + " in the scene.");
        return marker.transform.position;
    }

    /// <summary>The real camera, without the room-transition fade, whose screen only Core assigns.</summary>
    private GameObject SpawnCamera()
    {
        var holder = new GameObject();
        holder.SetActive(false);
        var o = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Main Camera.prefab"), holder.transform);
        foreach (var fade in o.GetComponentsInChildren<TransitionFade>(true)) Object.DestroyImmediate(fade.gameObject);
        o.transform.SetParent(null);
        Object.Destroy(holder);
        _objects.Add(o);
        return o;
    }

    private GameObject Spawn(string path)
    {
        var o = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        _objects.Add(o);
        return o;
    }

    private T Add<T>(string name) where T : Component
    {
        var o = new GameObject(name);
        _objects.Add(o);
        return o.AddComponent<T>();
    }
}
#endif
