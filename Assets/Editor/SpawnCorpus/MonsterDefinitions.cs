using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>Looks up MonsterDefinitions by enemy name.</summary>
    public static class MonsterDefinitions
    {
        public const string Folder = "Assets/Prefabs/Enemies/MonsterDefinitions";

        private static Dictionary<string, MonsterDefinition> _byName;

        [InitializeOnLoadMethod]
        private static void WatchProject()
        {
            EditorApplication.projectChanged += Reload;
        }

        public static void Reload()
        {
            _byName = null;
        }

        /// <summary>Every definition with a prefab, by the prefab's name.</summary>
        public static IReadOnlyDictionary<string, MonsterDefinition> ByName
        {
            get
            {
                if (_byName != null) { return _byName; }

                _byName = new Dictionary<string, MonsterDefinition>();
                foreach (var definition in All())
                {
                    _byName.TryAdd(definition.prefab.name, definition);
                }

                return _byName;
            }
        }

        public static IEnumerable<MonsterDefinition> All()
        {
            return AssetDatabase.FindAssets("t:MonsterDefinition", new[] { Folder })
                .Select(g => AssetDatabase.LoadAssetAtPath<MonsterDefinition>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(d => d != null && d.prefab != null)
                .OrderBy(d => d.prefab.name, StringComparer.Ordinal);
        }

        /// <summary>Enemy name -> its authored terrain behaviour, for the definitions that set one.</summary>
        public static Dictionary<string, TerrainBehaviour> TerrainOverrides()
        {
            var result = new Dictionary<string, TerrainBehaviour>();
            foreach (var pair in ByName)
            {
                if (pair.Value.terrainBehaviour == TerrainBehaviourOverride.Auto) { continue; }
                result[pair.Key] = (TerrainBehaviour)Enum.Parse(typeof(TerrainBehaviour), pair.Value.terrainBehaviour.ToString());
            }

            return result;
        }

        /// <summary>The largest authored surface gap of any of these enemies.</summary>
        public static float SurfaceGapOf(IEnumerable<string> enemyNames)
        {
            if (enemyNames == null) { return 0f; }

            var gap = 0f;
            foreach (var name in enemyNames)
            {
                if (name != null && ByName.TryGetValue(name, out var definition)) { gap = Mathf.Max(gap, definition.surfaceGap); }
            }

            return gap;
        }
    }
}
