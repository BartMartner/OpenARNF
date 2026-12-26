using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Writes <see cref="RoomTileMap"/>s for every room scene into Resources/RoomTileMaps.bytes, sampling each
/// tile with Physics2D. Each room is probed with every door present, then once per optional door with
/// that door sealed, over the tiles its toggled colliders reach. A tile gets a coarse 3x3 sample, and a
/// fine 6x6 one matched against <see cref="RoomTileShapes"/> when the coarse samples disagree.
/// </summary>
public static class RoomTileMapExporter
{
    private const string RoomScenesFolder = "Assets/Scenes/Rooms";
    private const string OutputPath = "Assets/Resources/" + RoomTileMaps.ResourceName + ".bytes";

    /// <summary>The layers the player stands on, as the spawn corpus defines them.</summary>
    private const int TerrainMask = MegaBeast.Editor.SpawnCorpus.SpawnProbe.TerrainMask;

    private const int CoarseSamples = 3;
    private const int FineSamples = 6;

    /// <summary>
    /// Where samples sit within their cell of the grid, on each axis.
    /// </summary>
    public static readonly Vector2 SampleOffset = new Vector2(0.91f, 0.64f);

    /// <summary>How close to a shape's edge, as a fraction of a tile, a sample stops counting for that shape.</summary>
    public const float EdgeMargin = 0.03f;

    private static readonly ulong[] NearEdge = RoomTileShapes.NearEdgeMasks(FineSamples, SampleOffset, EdgeMargin);

    public const int FineSamplesPerSide = FineSamples;
    public const int CoarseSamplesPerSide = CoarseSamples;

    private static readonly ulong[] ShapeMasks = RoomTileShapes.SampleMasks(FineSamples, SampleOffset);

    /// <summary>What the last export matched, for its closing report.</summary>
    private static int[] _shapeCounts = new int[RoomTileShapes.Polygons.Length];
    private static int _roughMatches;

    /// <summary>
    /// The patterns that matched loosely, how often, and a scene each was seen in.
    /// </summary>
    private static Dictionary<ulong, (int count, int shape, string example)> _roughPatterns = new();
    private static string _currentScene;

    /// <summary>What the hazard tiles came from, by parent and object name.</summary>
    private static Dictionary<string, int> _hazardSources = new();

    [System.Flags]
    private enum Hit
    {
        None = 0,
        Solid = 1,
        Door = 2,
        Hazard = 4,
        Water = 8,
    }

    [MenuItem("MegaBeast/Layout Generation/Export Room Tile Maps")]
    public static void ExportAll()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        //-roomFilter <substring> narrows the run to matching scene paths
        var filter = CommandLineArg("-roomFilter");
        var scenePaths = AssetDatabase.FindAssets("t:Scene", new[] { RoomScenesFolder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => filter == null || p.Contains(filter))
            .OrderBy(p => p)
            .ToList();

        var setup = Application.isBatchMode ? null : EditorSceneManager.GetSceneManagerSetup();
        var maps = new List<RoomTileMap>();
        _shapeCounts = new int[RoomTileShapes.Polygons.Length];
        _roughMatches = 0;
        _roughPatterns = new Dictionary<ulong, (int, int, string)>();
        _hazardSources = new Dictionary<string, int>();
        var skipped = 0;
        var cancelled = false;

        try
        {
            for (var i = 0; i < scenePaths.Count; i++)
            {
                var path = scenePaths[i];
                if (!Application.isBatchMode && EditorUtility.DisplayCancelableProgressBar("Room Tile Maps",
                        $"{Path.GetFileNameWithoutExtension(path)} ({i + 1}/{scenePaths.Count})", i / (float)scenePaths.Count))
                {
                    cancelled = true;
                    break;
                }

                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var room = FindRoom(scene);
                if (room == null)
                {
                    skipped++;
                    continue;
                }

                var map = Probe(room);
                if (map != null) maps.Add(map);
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

        //a partial run merges into the existing file
        var partial = cancelled || filter != null;
        if (partial) maps = Merge(Read(), maps);

        Write(maps);
        Debug.Log($"[tile maps] {maps.Count} rooms written to {OutputPath}, {skipped} scenes skipped" +
                  (partial ? " (partial run - merged into the existing file)" : ""));
        Debug.Log("[tile maps] shaped tiles matched: " + string.Join(", ", Enumerable.Range(1, _shapeCounts.Length - 1)
                      .Where(i => _shapeCounts[i] > 0).Select(i => $"{RoomTileShapes.Names[i]} {_shapeCounts[i]}")) +
                  $"; {_roughMatches} matched loosely (more than {RoughMatch} of {FineSamples * FineSamples} samples off)");

        Debug.Log("[tile maps] hazard samples by source: " + string.Join(", ", _hazardSources
            .OrderByDescending(h => h.Value).Take(20).Select(h => $"{h.Key} {h.Value}")));

        foreach (var pattern in _roughPatterns.OrderByDescending(p => p.Value.count).Take(8))
        {
            var drawnAs = pattern.Value.shape < 0 ? "empty" : RoomTileShapes.Names[pattern.Value.shape];
            Debug.Log($"[tile maps] loose pattern x{pattern.Value.count}, drawn as {drawnAs}, " +
                      $"e.g. {pattern.Value.example}:\n{Picture(pattern.Key)}");
        }
    }

    /// <summary>Re-exports just the room open in the editor, replacing its entry in the existing file.</summary>
    public static bool ExportOpenRoom(Room room)
    {
        var map = Probe(room);
        if (map == null) return false;

        Write(Merge(Read(), new List<RoomTileMap> { map }));
        Debug.Log($"[tile maps] updated {map.sceneName} ({map.width}x{map.height} tiles, " +
                  $"{map.sealedDoors.Count} doors that reshape it) in {OutputPath}");
        return true;
    }

    private static string CommandLineArg(string name)
    {
        var args = System.Environment.GetCommandLineArgs();
        var index = System.Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static Room FindRoom(Scene scene)
    {
        var room = scene.GetRootGameObjects()
            .Select(root => root.GetComponentInChildren<Room>(true))
            .FirstOrDefault(r => r != null);

        if (room == null || room.name.Contains("Template") || room.roomInfo.environmentType == EnvironmentType.GreyBox) return null;
        return room;
    }

    /// <summary>
    /// Samples one room. Every toggled object is put back as it was found afterwards.
    /// </summary>
    public static RoomTileMap Probe(Room room)
    {
        _currentScene = room.gameObject.scene.name;
        var size = room.roomInfo.size;
        if (size.x <= 0 || size.y <= 0)
        {
            Debug.LogWarning($"[tile maps] {room.gameObject.scene.name} has no size - run Find and Assign Data first");
            return null;
        }

        var restore = RecordToggleStates(room);
        var hitTriggers = Physics2D.queriesHitTriggers;
        Physics2D.queriesHitTriggers = true;

        try
        {
            var map = new RoomTileMap
            {
                sceneName = room.gameObject.scene.name,
                width = size.x * RoomTileMap.TilesPerCellX,
                height = size.y * RoomTileMap.TilesPerCellY,
            };

            var bounds = WorldBounds(room);
            var doorLayer = LayerMask.NameToLayer("Door");

            SetDoors(room, sealedDoor: null);
            map.tiles = Sample(room, bounds, map.width, map.height, doorLayer, null, null);

            //every toggle answering to a door is inverted together
            var doors = room.GetComponentsInChildren<ExitObjectToggle>(true)
                .Select(t => (t.exitRequirements.direction, t.exitRequirements.localGridPosition))
                .Distinct()
                .ToList();

            foreach (var door in doors)
            {
                //what the door's toggles occupy with it present, then with it sealed
                var reach = ToggledColliderBounds(room, door);
                SetDoors(room, door);
                reach = Union(reach, ToggledColliderBounds(room, door));
                if (reach == null) continue;

                var region = TileRegion(reach.Value, bounds, map.width, map.height);
                var sealedTiles = Sample(room, bounds, map.width, map.height, doorLayer, region, map.tiles);

                var indices = new List<int>();
                for (var i = 0; i < sealedTiles.Length; i++)
                {
                    if (sealedTiles[i] != map.tiles[i]) indices.Add(i);
                }

                if (indices.Count == 0) continue;

                map.sealedDoors.Add(new RoomTileMap.SealedDoor
                {
                    direction = door.direction,
                    localGridPosition = door.localGridPosition,
                    indices = indices.ToArray(),
                    tiles = indices.Select(i => sealedTiles[i]).ToArray(),
                });
            }

            return map;
        }
        finally
        {
            Physics2D.queriesHitTriggers = hitTriggers;
            foreach (var (gameObject, active) in restore)
            {
                if (gameObject != null) gameObject.SetActive(active);
            }

            Physics2D.SyncTransforms();
        }
    }

    /// <summary>
    /// Every door present except <paramref name="sealedDoor"/>, and every position toggle's needed object on.
    /// </summary>
    private static void SetDoors(Room room, (Direction direction, Int2D local)? sealedDoor)
    {
        foreach (var toggle in room.GetComponentsInChildren<ExitObjectToggle>(true))
        {
            var present = sealedDoor == null ||
                          toggle.exitRequirements.direction != sealedDoor.Value.direction ||
                          toggle.exitRequirements.localGridPosition != sealedDoor.Value.local;
            if (toggle.exitMatch) toggle.exitMatch.SetActive(present);
            if (toggle.exitNotMatch) toggle.exitNotMatch.SetActive(!present);
        }

        foreach (var toggle in room.GetComponentsInChildren<NeedLocalPositionToggle>(true))
        {
            if (toggle.needed) toggle.needed.SetActive(true);
            if (toggle.notNeeded) toggle.notNeeded.SetActive(false);
        }

        Physics2D.SyncTransforms();
    }

    /// <summary>
    /// The world rectangle a room's cells cover. The centre of the room's top left cell is at the Room's
    /// origin.
    /// </summary>
    private static Rect WorldBounds(Room room)
    {
        var size = room.roomInfo.size;
        var origin = room.transform.position;
        var height = size.y * Constants.roomHeight;
        return new Rect(origin.x - Constants.roomWidth * 0.5f, origin.y + Constants.roomHeight * 0.5f - height,
            size.x * Constants.roomWidth, height);
    }

    /// <summary>The colliders currently active under every toggle answering to <paramref name="door"/>.</summary>
    private static Bounds? ToggledColliderBounds(Room room, (Direction direction, Int2D local) door)
    {
        Bounds? total = null;
        foreach (var toggle in room.GetComponentsInChildren<ExitObjectToggle>(true))
        {
            if (toggle.exitRequirements.direction != door.direction || toggle.exitRequirements.localGridPosition != door.local) continue;

            foreach (var root in new[] { toggle.exitMatch, toggle.exitNotMatch })
            {
                if (root == null || !root.activeInHierarchy) continue;
                foreach (var collider in root.GetComponentsInChildren<Collider2D>(false))
                {
                    if (!collider.enabled) continue;
                    total = Union(total, collider.bounds);
                }
            }
        }

        return total;
    }

    private static Bounds? Union(Bounds? a, Bounds? b)
    {
        if (a == null) return b;
        if (b == null) return a;
        var union = a.Value;
        union.Encapsulate(b.Value);
        return union;
    }

    /// <summary>The tiles a world-space box touches, grown by one tile on every side.</summary>
    private static RectInt TileRegion(Bounds reach, Rect bounds, int width, int height)
    {
        var xMin = Mathf.Clamp(Mathf.FloorToInt(reach.min.x - bounds.xMin) - 1, 0, width);
        var yMin = Mathf.Clamp(Mathf.FloorToInt(reach.min.y - bounds.yMin) - 1, 0, height);
        var xMax = Mathf.Clamp(Mathf.CeilToInt(reach.max.x - bounds.xMin) + 1, 0, width);
        var yMax = Mathf.Clamp(Mathf.CeilToInt(reach.max.y - bounds.yMin) + 1, 0, height);
        return new RectInt(xMin, yMin, xMax - xMin, yMax - yMin);
    }

    private static List<(GameObject, bool)> RecordToggleStates(Room room)
    {
        var states = new List<(GameObject, bool)>();
        foreach (var toggle in room.GetComponentsInChildren<ExitObjectToggle>(true))
        {
            if (toggle.exitMatch) states.Add((toggle.exitMatch, toggle.exitMatch.activeSelf));
            if (toggle.exitNotMatch) states.Add((toggle.exitNotMatch, toggle.exitNotMatch.activeSelf));
        }

        foreach (var toggle in room.GetComponentsInChildren<NeedLocalPositionToggle>(true))
        {
            if (toggle.needed) states.Add((toggle.needed, toggle.needed.activeSelf));
            if (toggle.notNeeded) states.Add((toggle.notNeeded, toggle.notNeeded.activeSelf));
        }

        return states;
    }

    /// <summary>
    /// Every tile inside <paramref name="region"/> sampled afresh; outside it, copied from
    /// <paramref name="basis"/>. A null region samples the whole room.
    /// </summary>
    private static RoomTile[] Sample(Room room, Rect bounds, int width, int height, int doorLayer, RectInt? region,
        RoomTile[] basis)
    {
        var scene = room.gameObject.scene;
        var tiles = basis == null ? new RoomTile[width * height] : (RoomTile[])basis.Clone();
        var area = region ?? new RectInt(0, 0, width, height);

        for (var y = area.yMin; y < area.yMax; y++)
        {
            for (var x = area.xMin; x < area.xMax; x++)
            {
                tiles[y * width + x] = SampleTile(new Vector2(bounds.xMin + x, bounds.yMin + y), scene, doorLayer);
            }
        }

        return tiles;
    }

    /// <summary>
    /// One tile, from its bottom left corner. Doors win over walls, and walls over hazards and water. Only
    /// walls carry a shape.
    /// </summary>
    private static RoomTile SampleTile(Vector2 corner, Scene scene, int doorLayer)
    {
        Hit Probe(int x, int y, int side) =>
            Classify(Physics2D.OverlapPointAll(corner + new Vector2((x + SampleOffset.x) / side, (y + SampleOffset.y) / side)),
                scene, doorLayer);

        var first = Probe(0, 0, CoarseSamples);
        var uniform = true;
        for (var i = 1; i < CoarseSamples * CoarseSamples && uniform; i++)
        {
            uniform = Probe(i % CoarseSamples, i / CoarseSamples, CoarseSamples) == first;
        }

        if (uniform) return Resolve(first, 0);

        var all = Hit.None;
        ulong solid = 0;
        for (var i = 0; i < FineSamples * FineSamples; i++)
        {
            var hit = Probe(i % FineSamples, i / FineSamples, FineSamples);
            all |= hit;
            if ((hit & Hit.Solid) != 0) solid |= 1UL << i;
        }

        if ((all & Hit.Door) != 0 || solid == 0) return Resolve(all, 0);

        var shape = Match(solid);
        return shape < 0 ? Resolve(all & ~Hit.Solid, 0) : Resolve(all, shape);
    }

    private static RoomTile Resolve(Hit hit, int shape)
    {
        if ((hit & Hit.Door) != 0) return RoomTile.Door;
        if ((hit & Hit.Solid) != 0)
        {
            _shapeCounts[shape]++;
            return RoomTileShapes.With(RoomTile.Solid, shape);
        }

        if ((hit & Hit.Hazard) != 0) return RoomTile.Hazard;
        return (hit & Hit.Water) != 0 ? RoomTile.Water : RoomTile.Empty;
    }

    /// <summary>Samples a match may disagree on before it counts as loose in the report.</summary>
    private const int RoughMatch = 4;

    /// <summary>
    /// The shape whose samples best agree with what was measured, or -1 when an empty tile agrees better.
    /// Ties go to the lower index. A pattern whose every row or every column is uniform only matches
    /// straight shapes.
    /// </summary>
    private static int Match(ulong solid)
    {
        var best = -1;
        var bestDistance = BitCount(solid);
        var candidates = IsSlab(solid) ? RoomTileShapes.Straight : Enumerable.Range(0, ShapeMasks.Length);
        foreach (var shape in candidates)
        {
            var distance = BitCount((solid ^ ShapeMasks[shape]) & ~NearEdge[shape]);
            if (distance < bestDistance)
            {
                best = shape;
                bestDistance = distance;
            }
        }

        if (bestDistance > RoughMatch)
        {
            _roughMatches++;
            _roughPatterns.TryGetValue(solid, out var seen);
            _roughPatterns[solid] = (seen.count + 1, best, seen.example ?? _currentScene);
        }

        return best;
    }

    private static bool IsSlab(ulong solid)
    {
        bool Uniform(System.Func<int, int, int> bit)
        {
            for (var line = 0; line < FineSamples; line++)
            {
                var first = (solid >> bit(line, 0)) & 1;
                for (var along = 1; along < FineSamples; along++)
                {
                    if (((solid >> bit(line, along)) & 1) != first) return false;
                }
            }

            return true;
        }

        return Uniform((row, x) => row * FineSamples + x) || Uniform((column, y) => y * FineSamples + column);
    }

    /// <summary>A sample pattern as text, top row first: # for solid.</summary>
    private static string Picture(ulong solid)
    {
        var text = new System.Text.StringBuilder();
        for (var y = FineSamples - 1; y >= 0; y--)
        {
            for (var x = 0; x < FineSamples; x++) text.Append((solid & (1UL << (y * FineSamples + x))) != 0 ? '#' : '.');
            text.Append('\n');
        }

        return text.ToString();
    }

    private static int BitCount(ulong bits)
    {
        var count = 0;
        while (bits != 0)
        {
            bits &= bits - 1;
            count++;
        }

        return count;
    }

    private static Hit Classify(Collider2D[] hits, Scene scene, int doorLayer)
    {
        var result = Hit.None;

        foreach (var hit in hits)
        {
            var gameObject = hit.gameObject;
            if (gameObject.scene != scene) continue;

            var layer = gameObject.layer;
            if (layer == doorLayer)
            {
                result |= Hit.Door;
                continue;
            }

            if (!hit.isTrigger && ((1 << layer) & TerrainMask) != 0) result |= Hit.Solid;

            //water's own damage trigger counts as water
            if (hit.GetComponentInParent<Water>() != null)
            {
                result |= Hit.Water;
                continue;
            }

            if (hit.isTrigger && hit.GetComponentInParent<DamageCreatureTrigger>() != null && !IsCreature(gameObject))
            {
                result |= Hit.Hazard;
                var trigger = hit.GetComponentInParent<DamageCreatureTrigger>().transform;
                var source = (trigger.parent ? trigger.parent.name + "/" : "") + trigger.name;
                _hazardSources[source] = _hazardSources.TryGetValue(source, out var count) ? count + 1 : 1;
            }
        }

        return result;
    }

    /// <summary>
    /// Whether contact damage belongs to an enemy, boss or destructible rather than the room: an Enemy layer,
    /// a Damageable, or a dynamic rigidbody.
    /// </summary>
    private static bool IsCreature(GameObject gameObject)
    {
        var layer = LayerMask.LayerToName(gameObject.layer);
        return layer.StartsWith("Enemy") || gameObject.GetComponentInParent<Damageable>() != null ||
               gameObject.GetComponentInParent<Rigidbody2D>() is { bodyType: RigidbodyType2D.Dynamic };
    }

    private static List<RoomTileMap> Read()
    {
        if (!File.Exists(OutputPath)) return new List<RoomTileMap>();
        return RoomTileMap.Deserialize(File.ReadAllBytes(OutputPath));
    }

    private static List<RoomTileMap> Merge(List<RoomTileMap> existing, List<RoomTileMap> updates)
    {
        var byName = existing.ToDictionary(m => m.sceneName);
        foreach (var map in updates) byName[map.sceneName] = map;
        return byName.Values.OrderBy(m => m.sceneName).ToList();
    }

    private static void Write(List<RoomTileMap> maps)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
        File.WriteAllBytes(OutputPath, RoomTileMap.Serialize(maps.OrderBy(m => m.sceneName).ToList()));
        AssetDatabase.ImportAsset(OutputPath);
        RoomTileMaps.Reload();
    }
}
