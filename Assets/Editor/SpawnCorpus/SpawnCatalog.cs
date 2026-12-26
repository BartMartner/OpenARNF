using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// Every spawn point prefab: the digest's measured entries plus those in the SpawnPoints folder that have
    /// never been placed.
    /// </summary>
    public static class SpawnCatalog
    {
        private const string SpawnPointsRoot = "Assets/Prefabs/SpawnPoints";

        private static List<DigestPrefab> _all;
        private static Dictionary<string, DigestPrefab> _byName;

        public static void Reload()
        {
            _all = null;
            _byName = null;
        }

        /// <summary>Measured prefabs first, then unplaced ones.</summary>
        public static List<DigestPrefab> All()
        {
            if (_all != null) { return _all; }

            var digest = DigestCache.Current;
            var result = new List<DigestPrefab>();
            var seen = new HashSet<string>();

            if (digest != null)
            {
                foreach (var prefab in digest.prefabs)
                {
                    result.Add(prefab);
                    seen.Add(prefab.name);
                }
            }

            var behaviourCache = new Dictionary<string, TerrainBehaviour>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { SpawnPointsRoot }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var name = Path.GetFileNameWithoutExtension(path);
                if (seen.Contains(name)) { continue; }

                var entry = Describe(path, name, guid, behaviourCache);
                if (entry == null) continue;
                result.Add(entry); seen.Add(name);
            }

            _all = result;
            _byName = result.ToDictionary(p => p.name, p => p);
            return _all;
        }

        public static DigestPrefab Find(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName)) { return null; }
            All();

            return _byName.GetValueOrDefault(prefabName);
        }

        /// <summary>True when this prefab has no corpus history.</summary>
        public static bool IsUnplaced(DigestPrefab entry)
        {
            return entry is { uses: 0 };
        }

        /// <summary>
        /// A digest entry for an unplaced prefab: its terrain behaviour read from the enemies, and nothing measured.
        /// </summary>
        private static DigestPrefab Describe(string path, string name, string guid,
            Dictionary<string, TerrainBehaviour> behaviourCache)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) { return null; }

            var point = go.GetComponentInChildren<MonsterSpawnPoint>(true);
            if (point == null) { return null; }

            var entry = new DigestPrefab
            {
                name = name,
                path = path,
                guid = guid,
                folder = Path.GetFileName(Path.GetDirectoryName(path)),
                uses = 0,
                roomsUsedIn = 0,
                medianEffectiveProbability = 1f - point.spawnNothingChance,
                commonContainer = "none",
                allowedSurfaces = SurfaceAffinity.None,
                requiresSurface = false,
                allowedEnvironments = EnvironmentMask.None,
                requiresEnvironment = false,
            };

            var behaviours = new List<TerrainBehaviour>();
            if (point.spawns != null)
            {
                foreach (var info in point.spawns)
                {
                    if (info == null || info.prefab == null) { continue; }

                    var enemyPath = AssetDatabase.GetAssetPath(info.prefab);
                    if (string.IsNullOrEmpty(enemyPath)) { continue; }

                    var behaviour = SpawnCorpusDigest.ReadTerrainBehaviour(enemyPath, behaviourCache);
                    entry.variantBehaviours[info.prefab.name] = behaviour.ToString();
                    behaviours.Add(behaviour);
                }
            }

            entry.terrainBehaviour = SpawnCorpusDigest.Combine(behaviours);
            return entry;
        }
    }
}
