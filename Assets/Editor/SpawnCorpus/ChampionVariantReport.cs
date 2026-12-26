using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// Lists the monsters that spawn points can spawn without a champion variant, and writes the list to
    /// champion-variants.txt. Placement counts come from the digest.
    /// </summary>
    public static class ChampionVariantReport
    {
        private const string SpawnPointsRoot = "Assets/Prefabs/SpawnPoints";

        private class SpawnUse
        {
            public string spawnPath;
            public int champions;
            public int placements;
        }

        [MenuItem("MegaBeast/Monster Placement/Monsters Without Champions")]
        public static void WriteFromMenu()
        {
            var outputPath = Path.Combine(SpawnCorpusPaths.Directory, "champion-variants.txt");
            Directory.CreateDirectory(SpawnCorpusPaths.Directory);
            File.WriteAllText(outputPath, Build());
            Debug.Log($"Monsters without champions -> {outputPath}");
            if (!Application.isBatchMode) { EditorUtility.RevealInFinder(outputPath); }
        }

        public static string Build()
        {
            var placements = DigestCache.Current?.prefabs.ToDictionary(p => p.path, p => p.uses) ?? new Dictionary<string, int>();
            var byEnemy = new Dictionary<string, List<SpawnUse>>();

            foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { SpawnPointsRoot }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var point = root != null ? root.GetComponent<MonsterSpawnPoint>() : null;
                if (point == null || point.spawns == null) { continue; }

                foreach (var info in point.spawns)
                {
                    if (info?.prefab == null) { continue; }

                    var enemyPath = AssetDatabase.GetAssetPath(info.prefab);
                    if (!byEnemy.TryGetValue(enemyPath, out var uses)) { byEnemy[enemyPath] = uses = new List<SpawnUse>(); }
                    uses.Add(new SpawnUse
                    {
                        spawnPath = path,
                        champions = info.championVariants?.Count(c => c?.prefab != null) ?? 0,
                        placements = placements.TryGetValue(path, out var count) ? count : 0,
                    });
                }
            }

            var none = byEnemy.Where(e => e.Value.All(u => u.champions == 0))
                .OrderByDescending(e => e.Value.Sum(u => u.placements)).ThenBy(e => e.Key).ToList();

            var report = new StringBuilder();
            report.AppendLine("MONSTERS WITHOUT CHAMPIONS");
            report.AppendLine(DigestCache.Current == null
                ? "No digest, so placement counts are 0. Export the corpus to fill them."
                : $"Placements are from the digest ({DigestCache.Current.roomsAnalyzed} rooms); re-export the corpus after moving spawn points.");
            report.AppendLine($"{byEnemy.Count} monsters on spawn points, {none.Count} without a champion variant.");
            report.AppendLine();

            report.AppendLine("(placements, monster, spawn points)");
            foreach (var (enemy, uses) in none)
            {
                report.AppendLine($"{uses.Sum(u => u.placements),5}  {Path.GetFileNameWithoutExtension(enemy),-32} {Describe(uses)}");
            }

            return report.ToString();
        }

        private static string Describe(IEnumerable<SpawnUse> uses)
        {
            return string.Join(", ", uses.OrderByDescending(u => u.placements)
                .Select(u => $"{u.spawnPath.Substring(SpawnPointsRoot.Length + 1).Replace(".prefab", "")} ({u.placements})"));
        }
    }
}
