using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// Reduces the corpus to the digest the editor tools read: each spawn prefab's surfaces, environments,
    /// phases and terrain behaviour, and each environment's monster budget.
    /// </summary>
    public static class SpawnCorpusDigest
    {
        /// <summary>Builds the digest from the corpus on disk and reloads the tools' caches.</summary>
        public static void Build()
        {
            SpawnProbe.ClearCache();

            var corpusPath = SpawnCorpusPaths.Corpus;
            if (!File.Exists(corpusPath))
            {
                Debug.LogError($"Spawn corpus: no corpus at {corpusPath}. Run Export Corpus first.");
                return;
            }

            var corpus = JsonConvert.DeserializeObject<CorpusFile>(File.ReadAllText(corpusPath));
            var digest = Summarize(corpus);

            Directory.CreateDirectory(SpawnCorpusPaths.Directory);
            File.WriteAllText(SpawnCorpusPaths.DigestFile, JsonConvert.SerializeObject(digest, Formatting.Indented));
            DigestCache.Reload();
            SpawnRules.Reload();

            Debug.Log(
                $"Spawn corpus: digest built from {digest.roomsAnalyzed} rooms / {digest.spawnsAnalyzed} spawns -> {SpawnCorpusPaths.DigestFile}");
        }

        public static Digest Summarize(CorpusFile corpus)
        {
            var digest = new Digest
            {
                roomsAnalyzed = corpus.rooms.Count,
            };

            var perPrefab = new Dictionary<string, Accumulator>();
            var behaviourCache = new Dictionary<string, TerrainBehaviour>();
            var stale = 0;

            foreach (var room in corpus.rooms)
            {
                foreach (var spawn in room.spawns)
                {
                    if (string.IsNullOrEmpty(spawn.prefabName)) { continue; }

                    digest.spawnsAnalyzed++;

                    if (!perPrefab.TryGetValue(spawn.prefabName, out var accumulator))
                    {
                        perPrefab[spawn.prefabName] = accumulator = new Accumulator
                        {
                            name = spawn.prefabName,
                            path = spawn.prefabPath,
                            guid = spawn.prefabGuid,
                            folder = spawn.prefabFolder,
                        };
                    }

                    if (!string.IsNullOrEmpty(spawn.corruptionPhase)
                        && !digest.corruptionEnvironments.Contains(room.environmentType))
                    {
                        digest.corruptionEnvironments.Add(room.environmentType);
                    }

                    if (string.IsNullOrEmpty(spawn.contact)) { stale++; continue; }

                    accumulator.Add(ContactOf(spawn), room, spawn, behaviourCache);
                }
            }

            digest.prefabs = perPrefab.Values
                .Select(a => a.ToDigest())
                .OrderByDescending(p => p.uses)
                .ToList();

            if (stale > 0)
            {
                Debug.LogError(
                    $"Spawn corpus: {stale} spawns have no recorded contact. This corpus predates the collider-aware probe; re-run Export Corpus before trusting the digest.");
            }

            digest.budgets = SpawnBudget.Baselines(corpus, out digest.budgetExponent);
            digest.halfShapes = SpawnBudget.HalfShapes(corpus);
            return digest;
        }

        /// <summary>A spawn's contact, decided from its recorded face gaps and its enemies' surface gaps.</summary>
        public static SurfaceContact ContactOf(CorpusSpawn spawn)
        {
            var gaps = new SurfaceGaps
            {
                down = spawn.gapDown,
                up = spawn.gapUp,
                left = spawn.gapLeft,
                right = spawn.gapRight,
                overlapping = spawn.overlapping,
            };

            var gap = SpawnRules.SurfaceGapOf(spawn.variants.Select(v => v.enemyName));
            return SpawnPlacement.FromGaps(gaps, SpawnPlacement.k_SurfaceTolerance, gap);
        }

        public static TerrainBehaviour ReadTerrainBehaviour(string enemyPath, Dictionary<string, TerrainBehaviour> cache)
        {
            if (cache != null && cache.TryGetValue(enemyPath, out var cached)) { return cached; }

            var result = TerrainBehaviour.Collides;
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(enemyPath);
            if (asset != null)
            {
                if (asset.GetComponentInChildren<BoundsCheck>(true) != null)
                {
                    result = TerrainBehaviour.Collides;
                }
                else
                {
                    result = asset.GetComponentInChildren<BaseMovementBehaviour>(true) != null
                        ? TerrainBehaviour.PassesThrough
                        : TerrainBehaviour.Stationary;
                }
            }

            if (cache != null) { cache[enemyPath] = result; }
            return result;
        }

        /// <summary>
        /// A spawn point's terrain behaviour from its variants': Collides if any variant collides, and Collides
        /// when there are none.
        /// </summary>
        public static TerrainBehaviour Combine(IEnumerable<TerrainBehaviour> variants)
        {
            var any = false;
            var anyPassesThrough = false;

            foreach (var variant in variants)
            {
                any = true;
                if (variant == TerrainBehaviour.Collides) { return TerrainBehaviour.Collides; }
                if (variant == TerrainBehaviour.PassesThrough) { anyPassesThrough = true; }
            }

            if (!any) { return TerrainBehaviour.Collides; }
            return anyPassesThrough ? TerrainBehaviour.PassesThrough : TerrainBehaviour.Stationary;
        }

        /// <summary>
        /// Fills the prefab's allowed surfaces by adding surfaces in order of how many placements they explain,
        /// until the set covers nearly all of them.
        ///
        /// Candidates depend on the terrain behaviour: none for PassesThrough, real surfaces for Collides, and
        /// Background as well for Stationary.
        /// </summary>
        public static void DeriveSurfaces(DigestPrefab prefab, Dictionary<SurfaceAffinity, int> classes, int total)
        {
            prefab.allowedSurfaces = SurfaceAffinity.None;
            prefab.surfaceCoverage = 0f;
            prefab.requiresSurface = false;

            if (total <= 0 || prefab.terrainBehaviour == TerrainBehaviour.PassesThrough) { return; }

            var candidates = new List<SurfaceAffinity>
            {
                SurfaceAffinity.Floor, SurfaceAffinity.Ceiling, SurfaceAffinity.Wall,
            };

            if (prefab.terrainBehaviour == TerrainBehaviour.Stationary)
            {
                candidates.Add(SurfaceAffinity.Background);
            }

            var chosen = SurfaceAffinity.None;
            var coverage = 0f;

            while (coverage < SpawnPlacement.k_SufficientCoverage)
            {
                var best = SurfaceAffinity.None;
                var bestCoverage = coverage;

                foreach (var candidate in candidates)
                {
                    if ((chosen & candidate) != 0) { continue; }

                    var next = Coverage(classes, total, chosen | candidate);
                    if (next > bestCoverage) { bestCoverage = next; best = candidate; }
                }

                if (best == SurfaceAffinity.None ||
                    bestCoverage - coverage < SpawnPlacement.k_MinimumSurfaceGain)
                {
                    break;
                }

                chosen |= best;
                coverage = bestCoverage;
            }

            prefab.allowedSurfaces = chosen;
            prefab.surfaceCoverage = coverage;
            prefab.requiresSurface = chosen != SurfaceAffinity.None &&
                                     coverage >= SpawnPlacement.k_RequiredCoverage;
        }

        /// <summary>Fills the prefab's allowed environments: every environment it has been placed in.</summary>
        public static void DeriveEnvironments(DigestPrefab prefab)
        {
            var mask = EnvironmentMask.None;
            foreach (var pair in prefab.environments) { mask |= Environments.ToMask(pair.Key); }

            prefab.allowedEnvironments = mask;
            prefab.requiresEnvironment = mask != EnvironmentMask.None &&
                                         prefab.uses >= SpawnPlacement.k_MinimumPlacementsToJudge;
        }

        /// <summary>Fills the prefab's allowed phases from the placements under a corruption toggle.</summary>
        public static void DerivePhases(DigestPrefab prefab)
        {
            var phases = CorruptionPhase.None;
            foreach (var pair in prefab.corruptionPhases) { phases |= Corruption.Parse(pair.Key); }

            prefab.allowedPhases = phases;
        }

        /// <summary>Share of placements satisfied by allowing this set of surfaces.</summary>
        public static float Coverage(Dictionary<SurfaceAffinity, int> classes, int total, SurfaceAffinity allowed)
        {
            if (total <= 0) { return 0f; }

            var satisfied = 0;
            foreach (var pair in classes)
            {
                if ((pair.Key & allowed) != 0) { satisfied += pair.Value; }
            }

            return (float)satisfied / total;
        }

        /// <summary>Nearest-rank percentile. Values must already be sorted ascending.</summary>
        public static float Percentile(List<float> sorted, float fraction)
        {
            if (sorted == null || sorted.Count == 0) { return 0f; }
            var index = Mathf.Clamp(Mathf.FloorToInt(fraction * sorted.Count), 0, sorted.Count - 1);
            return sorted[index];
        }

        private class Accumulator
        {
            public string name;
            public string path;
            public string guid;
            public string folder;

            private readonly Dictionary<string, int> _contacts = new();
            private readonly Dictionary<string, int> _poses = new();
            private readonly Dictionary<string, int> _environments = new();
            private readonly Dictionary<string, int> _containers = new();
            private readonly Dictionary<string, int> _phases = new();
            private readonly Dictionary<SurfaceAffinity, int> _affinityClasses = new();
            private readonly Dictionary<string, TerrainBehaviour> _variantBehaviours = new();
            private readonly HashSet<string> _rooms = new();
            private readonly List<float> _probabilities = new();

            private int _total;
            private int _inSolid;

            public void Add(SurfaceContact contact, CorpusRoom room, CorpusSpawn spawn,
                Dictionary<string, TerrainBehaviour> behaviourCache)
            {
                if (spawn.variants != null)
                {
                    foreach (var variant in spawn.variants)
                    {
                        if (string.IsNullOrEmpty(variant.enemyPath)) { continue; }
                        _variantBehaviours[variant.enemyName ?? variant.enemyPath] =
                            ReadTerrainBehaviour(variant.enemyPath, behaviourCache);
                    }
                }

                _total++;
                _rooms.Add(room.sceneName);
                _probabilities.Add(spawn.effectiveProbability);

                Bump(_contacts, SpawnPlacement.Describe(contact));
                Bump(_poses, SpawnPlacement.DescribePose(spawn.rotationZ, contact));
                Bump(_environments, room.environmentType);

                if (!string.IsNullOrEmpty(spawn.corruptionPhase))
                {
                    Bump(_phases, spawn.corruptionPhase);
                }

                var container = spawn.containers == null || spawn.containers.Count == 0
                    ? "none"
                    : string.Join("+", spawn.containers.Select(c => c.type).Distinct().OrderBy(t => t).ToArray());
                Bump(_containers, container);

                if (contact != SurfaceContact.InSolid)
                {
                    var affinity = SpawnPlacement.ToAffinity(contact);
                    _affinityClasses.TryGetValue(affinity, out var existing);
                    _affinityClasses[affinity] = existing + 1;
                }

                if (contact == SurfaceContact.InSolid) { _inSolid++; }
            }

            public DigestPrefab ToDigest()
            {
                float total = Mathf.Max(_total, 1);
                _probabilities.Sort();

                var result = new DigestPrefab
                {
                    name = name,
                    path = path,
                    guid = guid,
                    folder = folder,
                    uses = _total,
                    roomsUsedIn = _rooms.Count,
                    inSolidShare = _inSolid / total,
                    medianEffectiveProbability = Percentile(_probabilities, 0.5f),
                    commonContainer = _containers.Count == 0
                        ? "none"
                        : _containers.OrderByDescending(kv => kv.Value).First().Key,
                    environments = _environments,
                    corruptionPhases = _phases,
                    terrainBehaviour = Combine(_variantBehaviours.Values),
                };

                foreach (var pair in _variantBehaviours)
                {
                    result.variantBehaviours[pair.Key] = pair.Value.ToString();
                }

                foreach (var pair in _contacts)
                {
                    result.contactShares[pair.Key] = pair.Value / total;
                }

                foreach (var pair in _poses)
                {
                    result.poseShares[pair.Key] = pair.Value / total;
                }

                DeriveSurfaces(result, _affinityClasses, _total);
                DeriveEnvironments(result);
                DerivePhases(result);
                return result;
            }

            private static void Bump(Dictionary<string, int> map, string key)
            {
                map.TryGetValue(key, out var count);
                map[key] = count + 1;
            }
        }
    }
}
