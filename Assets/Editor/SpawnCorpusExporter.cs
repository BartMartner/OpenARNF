using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Opens every room scene and records each MonsterSpawnPoint: its world position, the containers that
/// gate it, the enemies it can roll, and how far each face of its collider sits from the geometry around
/// it. A full export rebuilds the digest when it finishes.
/// </summary>
public static class SpawnCorpusExporter
{
    private const string k_RoomScenesRoot = "Assets/Scenes/Rooms";
    private const string k_OutputDir = "SpawnCorpus";
    private const string k_OutputFile = "spawn-corpus.json";


    [MenuItem("MegaBeast/Monster Placement/Export Corpus")]
    public static void ExportFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) { return; }

        var restore = SceneManager.GetActiveScene().path;
        try { Export(); }
        finally
        {
            if (!string.IsNullOrEmpty(restore)) { EditorSceneManager.OpenScene(restore, OpenSceneMode.Single); }
        }
    }

    /// <summary>
    /// Entry point for -executeMethod. -spawnCorpusFilter limits the export to scene paths containing the
    /// given text, and writes to a separate file.
    /// </summary>
    public static void Export()
    {
        Export(CommandLineArg("-spawnCorpusFilter"));
    }

    public static void Export(string filter)
    {
        var scenePaths = AssetDatabase.FindAssets("t:Scene", new[] { k_RoomScenesRoot })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
            .Where(p => string.IsNullOrEmpty(filter) || p.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderBy(p => p)
            .ToList();

        if (!string.IsNullOrEmpty(filter))
        {
            Debug.Log("Spawn corpus: filter '" + filter + "' matched " + scenePaths.Count + " scenes.");
        }

        var prevHitTriggers = Physics2D.queriesHitTriggers;
        var prevStartInColliders = Physics2D.queriesStartInColliders;
        Physics2D.queriesHitTriggers = false;
        Physics2D.queriesStartInColliders = false;

        var corpus = new Corpus
        {
            exportedUtc = DateTime.UtcNow.ToString("o"),
            unityVersion = Application.unityVersion,
            filter = filter,
        };

        try
        {
            for (var i = 0; i < scenePaths.Count; i++)
            {
                var path = scenePaths[i];
                if (EditorUtility.DisplayCancelableProgressBar("Exporting spawn corpus",
                        Path.GetFileNameWithoutExtension(path), (float)i / scenePaths.Count))
                {
                    Debug.LogWarning("Spawn corpus export cancelled; writing what we have.");
                    break;
                }

                try
                {
                    var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    Physics2D.SyncTransforms();
                    ReadScene(scene, path, corpus);
                }
                catch (Exception e)
                {
                    corpus.skipped.Add(new SkippedRoom { scenePath = path, reason = e.Message });
                    Debug.LogError("Spawn corpus: failed to read " + path + ": " + e);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            Physics2D.queriesHitTriggers = prevHitTriggers;
            Physics2D.queriesStartInColliders = prevStartInColliders;
        }

        Write(corpus);
    }

    private static void ReadScene(Scene scene, string scenePath, Corpus corpus)
    {
        var room = scene.GetRootGameObjects()
            .Select(r => r.GetComponentInChildren<Room>(true))
            .FirstOrDefault(r => r != null);

        if (room == null)
        {
            corpus.skipped.Add(new SkippedRoom { scenePath = scenePath, reason = "no Room component" });
            return;
        }

        var record = new RoomRecord
        {
            scenePath = scenePath,
            sceneName = room.sceneName,
            folder = Path.GetFileName(Path.GetDirectoryName(scenePath)),
            environmentType = room.roomInfo.environmentType.ToString(),
            roomType = room.roomInfo.roomType.ToString(),
            sizeX = room.roomInfo.size.x,
            sizeY = room.roomInfo.size.y,
            baseWeight = room.roomInfo.baseWeight,
        };

        ApplyToggles(room, null);
        Physics2D.SyncTransforms();

        var bounds = room.worldBounds;
        record.boundsMin = V(bounds.min);
        record.boundsMax = V(bounds.max);

        foreach (var exit in room.GetComponentsInChildren<RoomTransitionTrigger>(true))
        {
            record.exits.Add(new ExitRecord
            {
                direction = exit.direction.ToString(),
                localGridX = exit.localGridPosition.x,
                localGridY = exit.localGridPosition.y,
                unsafeEntry = exit.unsafeEntry,
                position = V(exit.transform.position),
                entryPoint = V(exit.exitPoint),
                optional = exit.GetComponentInParent<ExitObjectToggle>() != null,
            });
        }

        // Spawns on a toggle's "exit absent" branch are measured in a second pass with that toggle inverted.
        var deferred = new Dictionary<ExitObjectToggle, List<MonsterSpawnPoint>>();

        foreach (var spawn in room.GetComponentsInChildren<MonsterSpawnPoint>(true))
        {
            var owner = NotMatchOwner(spawn, room);
            if (owner == null)
            {
                record.spawns.Add(ReadSpawn(spawn, room, "AllExitsPresent"));
                continue;
            }

            List<MonsterSpawnPoint> pending;
            if (!deferred.TryGetValue(owner, out pending))
            {
                deferred[owner] = pending = new List<MonsterSpawnPoint>();
            }

            pending.Add(spawn);
        }

        foreach (var pair in deferred)
        {
            ApplyToggles(room, pair.Key);
            Physics2D.SyncTransforms();

            var configuration = "Without" + pair.Key.exitRequirements.direction;
            foreach (var spawn in pair.Value)
            {
                record.spawns.Add(ReadSpawn(spawn, room, configuration));
            }
        }

        corpus.rooms.Add(record);
    }

    /// <summary>
    /// Sets every exit present except the toggle named by <paramref name="inverted"/>, and sets local
    /// position toggles as RoomEditor does on export.
    /// </summary>
    public static void ApplyToggles(Room room, ExitObjectToggle inverted)
    {
        foreach (var toggle in room.GetComponentsInChildren<ExitObjectToggle>(true))
        {
            var match = toggle != inverted;
            if (toggle.exitMatch) { toggle.exitMatch.SetActive(match); }
            if (toggle.exitNotMatch) { toggle.exitNotMatch.SetActive(!match); }
        }

        foreach (var toggle in room.GetComponentsInChildren<NeedLocalPositionToggle>(true))
        {
            if (toggle.needed) { toggle.needed.SetActive(true); }
            if (toggle.notNeeded) { toggle.notNeeded.SetActive(false); }
        }
    }

    private static ExitObjectToggle NotMatchOwner(MonsterSpawnPoint spawn, Room room)
    {
        foreach (var toggle in room.GetComponentsInChildren<ExitObjectToggle>(true))
        {
            if (toggle.exitNotMatch && spawn.transform.IsChildOf(toggle.exitNotMatch.transform))
            {
                return toggle;
            }
        }

        return null;
    }

    private static SpawnRecord ReadSpawn(MonsterSpawnPoint spawn, Room room, string configuration)
    {
        var go = spawn.gameObject;

        var triggered = spawn as MonsterSpawnPointTriggered;
        var origin = triggered != null && triggered.spawnPoint ? triggered.spawnPoint : spawn.transform;

        var record = new SpawnRecord
        {
            hierarchyPath = HierarchyPath(spawn.transform, room.transform),
            componentType = spawn.GetType().Name,
            prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go),
            position = V(origin.position),
            rotationX = origin.eulerAngles.x,
            rotationY = origin.eulerAngles.y,
            rotationZ = origin.eulerAngles.z,
            scaleX = origin.lossyScale.x,
            scaleY = origin.lossyScale.y,
            spawnNothingChance = spawn.spawnNothingChance,
        };

        if (!string.IsNullOrEmpty(record.prefabPath))
        {
            record.prefabName = Path.GetFileNameWithoutExtension(record.prefabPath);
            record.prefabFolder = Path.GetFileName(Path.GetDirectoryName(record.prefabPath));
            record.prefabGuid = AssetDatabase.AssetPathToGUID(record.prefabPath);
        }

        ReadContainers(spawn, room, record);
        record.probeConfiguration = configuration;

        var extents = MegaBeast.Editor.SpawnCorpus.SpawnProbe.ExtentsFor(spawn);
        var gaps = MegaBeast.Editor.SpawnCorpus.SpawnProbe.MeasureGaps(
            origin.position, extents, origin.rotation);
        record.gapDown = gaps.down;
        record.gapUp = gaps.up;
        record.gapLeft = gaps.left;
        record.gapRight = gaps.right;
        record.overlapping = gaps.overlapping;
        record.colliderBottom = extents.bottom;
        record.colliderTop = extents.top;
        record.colliderLeft = extents.left;
        record.colliderRight = extents.right;
        record.contact = MegaBeast.Editor.SpawnCorpus.SpawnPlacement
            .Describe(MegaBeast.Editor.SpawnCorpus.SpawnPlacement.FromGaps(gaps));

        var variants = spawn.spawns ?? new EnemySpawnInfo[0];
        var weightSum = Mathf.Max(variants.Sum(s => s.weight), float.Epsilon);
        foreach (var info in variants)
        {
            var variant = new VariantRecord
            {
                weight = info.weight,
                normalizedWeight = info.weight / weightSum,
                matchRotation = info.matchRotation,
                offset = V(info.offset),
                championVariantCount = info.championVariants != null ? info.championVariants.Length : 0,
                requiredAchievements = info.requiredAchievements != null
                    ? info.requiredAchievements.Select(a => a.ToString()).ToList()
                    : new List<string>(),
                prohibitedGameModes = info.prohibittedGameModes.ToString(),
            };

            if (info.prefab)
            {
                variant.enemyName = info.prefab.name;
                variant.enemyPath = AssetDatabase.GetAssetPath(info.prefab);
                variant.health = info.prefab.health;
                variant.maxHealth = info.prefab.maxHealth;
                variant.selfDestruct = info.prefab.selfDestruct;
            }

            record.variants.Add(variant);
        }

        return record;
    }

    /// <summary>
    /// Records every container between the spawn and the room, and folds SpawnChance and SpawnOneChild into
    /// one probability. Exit and corruption toggles are recorded but not folded in.
    /// </summary>
    private static void ReadContainers(MonsterSpawnPoint spawn, Room room, SpawnRecord record)
    {
        var probability = 1f - spawn.spawnNothingChance;

        for (var t = spawn.transform.parent; t != null && t != room.transform; t = t.parent)
        {
            var chance = t.GetComponent<SpawnChance>();
            if (chance)
            {
                record.containers.Add(new ContainerRecord
                {
                    type = "SpawnChance",
                    name = t.name,
                    chance = chance.spawnChance,
                });

                probability *= chance.spawnChance;
            }

            var oneChild = t.GetComponent<SpawnOneChild>();
            if (oneChild)
            {
                var branch = spawn.transform;
                while (branch.parent != t) { branch = branch.parent; }
                var index = branch.GetSiblingIndex();

                var weight = 1f;
                float sum = Mathf.Max(t.childCount, 1);
                if (oneChild.weights != null && oneChild.weights.Count == t.childCount)
                {
                    sum = Mathf.Max(oneChild.weights.Sum(), float.Epsilon);
                    weight = oneChild.weights[index];
                }

                record.containers.Add(new ContainerRecord
                {
                    type = "SpawnOneChild",
                    name = t.name,
                    chance = 1f - oneChild.spawnNothingChance,
                    branchIndex = index,
                    branchCount = t.childCount,
                    branchName = branch.name,
                    branchWeight = weight / sum,
                });

                probability *= (1f - oneChild.spawnNothingChance) * (weight / sum);
            }

            var corruption = t.GetComponent<ToggleBasedOnCorruption>();
            if (corruption)
            {
                var half = spawn.transform;
                while (half.parent != t) { half = half.parent; }

                var phase = half.gameObject == corruption.underCorruption ? "Early"
                    : half.gameObject == corruption.overCorruption ? "Late"
                    : "Both";

                record.containers.Add(new ContainerRecord
                {
                    type = "ToggleBasedOnCorruption",
                    name = t.name,
                    branchName = phase,
                    chance = 1f,
                });

                record.corruptionPhase = phase;
            }

            var toggle = t.GetComponent<ExitObjectToggle>();
            if (toggle)
            {
                record.containers.Add(new ContainerRecord
                {
                    type = "ExitObjectToggle",
                    name = t.name,
                    exitDirection = toggle.exitRequirements.direction.ToString(),
                });

                record.requiresExit = toggle.exitRequirements.direction.ToString();
            }

            if (!t.gameObject.activeSelf) { record.underInactiveParent = true; }
        }

        record.effectiveProbability = probability;
    }

    private static string HierarchyPath(Transform t, Transform stopAt)
    {
        var parts = new List<string>();
        for (var c = t; c != null && c != stopAt; c = c.parent) { parts.Add(c.name); }
        parts.Reverse();
        return string.Join("/", parts);
    }

    private static Vec V(Vector3 v)
    {
        return new Vec { x = v.x, y = v.y };
    }

    private static string CommandLineArg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) { return args[i + 1]; }
        }

        return null;
    }

    private static void Write(Corpus corpus)
    {
        var dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), k_OutputDir);
        Directory.CreateDirectory(dir);

        var name = string.IsNullOrEmpty(corpus.filter)
            ? k_OutputFile
            : "spawn-corpus." + string.Join("_", corpus.filter.Split(Path.GetInvalidFileNameChars())) + ".json";

        var file = Path.Combine(dir, name);

        File.WriteAllText(file, JsonConvert.SerializeObject(corpus, Formatting.Indented));

        var spawns = corpus.rooms.Sum(r => r.spawns.Count);
        var populated = corpus.rooms.Count(r => r.spawns.Count > 0);
        Debug.Log("Spawn corpus: " + corpus.rooms.Count + " rooms (" + populated + " populated), " +
                  spawns + " spawn points, " + corpus.skipped.Count + " skipped -> " + file);

        if (string.IsNullOrEmpty(corpus.filter)) { MegaBeast.Editor.SpawnCorpus.SpawnCorpusDigest.Build(); }
    }

    private class Corpus
    {
        public string exportedUtc;
        public string unityVersion;
        public string filter;
        public List<RoomRecord> rooms = new List<RoomRecord>();
        public List<SkippedRoom> skipped = new List<SkippedRoom>();
    }

    private class SkippedRoom
    {
        public string scenePath;
        public string reason;
    }

    private class RoomRecord
    {
        public string scenePath;
        public string sceneName;
        public string folder;
        public string environmentType;
        public string roomType;
        public int sizeX;
        public int sizeY;
        public float baseWeight;
        public Vec boundsMin;
        public Vec boundsMax;
        public List<ExitRecord> exits = new List<ExitRecord>();
        public List<SpawnRecord> spawns = new List<SpawnRecord>();
    }

    private class ExitRecord
    {
        public string direction;
        public int localGridX;
        public int localGridY;
        public bool unsafeEntry;
        public bool optional;
        public Vec position;
        public Vec entryPoint;
    }

    private class SpawnRecord
    {
        public string hierarchyPath;
        public string componentType;
        public string prefabName;
        public string prefabPath;
        public string prefabFolder;
        public string prefabGuid;
        public Vec position;
        public float rotationX;
        public float rotationY;
        public float rotationZ;
        public float scaleX;
        public float scaleY;
        public float spawnNothingChance;
        public float effectiveProbability;
        public string requiresExit;
        public string probeConfiguration;
        public bool underInactiveParent;

        public string contact;
        public float gapDown;
        public float gapUp;
        public float gapLeft;
        public float gapRight;
        public bool overlapping;
        public float colliderBottom;
        public float colliderTop;
        public float colliderLeft;
        public float colliderRight;

        /// <summary>Early, Late, or Both when a corruption toggle gates this spawn; empty when none does.</summary>
        public string corruptionPhase;

        public List<ContainerRecord> containers = new List<ContainerRecord>();
        public List<VariantRecord> variants = new List<VariantRecord>();
    }

    private class ContainerRecord
    {
        public string type;
        public string name;
        public float chance;
        public int branchIndex;
        public int branchCount;
        public string branchName;
        public float branchWeight;
        public string exitDirection;
    }

    private class VariantRecord
    {
        public string enemyName;
        public string enemyPath;
        public float weight;
        public float normalizedWeight;
        public bool matchRotation;
        public Vec offset;
        public float health;
        public float maxHealth;
        public bool selfDestruct;
        public int championVariantCount;
        public List<string> requiredAchievements = new List<string>();
        public string prohibitedGameModes;
    }

    private class Vec
    {
        public float x;
        public float y;
    }
}
