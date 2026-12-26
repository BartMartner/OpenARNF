using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    public enum InSolidPolicy { Auto, Allowed, Flagged }

    /// <summary>
    /// Hand-authored corrections to spawn point prefabs, layered over the digest. Every field defaults to Auto,
    /// which follows the corpus. Corrections to an enemy live on its MonsterDefinition.
    /// </summary>
    public class SpawnPlacementRules : ScriptableObject
    {
        [Tooltip("Corrections for a spawn point prefab: which surfaces and environments it may be used in.")]
        public List<SpawnPrefabRule> spawnRules = new();

        public SpawnPrefabRule FindSpawnRule(string spawnPrefabName)
        {
            return spawnRules.FirstOrDefault(r => r.Matches(spawnPrefabName));
        }
    }

    [Serializable]
    public class SpawnPrefabRule
    {
        [Tooltip("The spawn point prefab this rule applies to.")]
        public GameObject spawnPrefab;

        [Tooltip("Filled in from the prefab. Kept so a rule still resolves if the reference is lost.")]
        public string spawnPrefabName;

        [Tooltip("Tick to state the surfaces yourself instead of taking them from the corpus.")]
        public bool overrideSurfaces;

        [Tooltip("Surfaces this may sit on. Background means fixed to the backdrop, touching nothing. " +
                 "Leave empty to say it may go anywhere.")]
        public SurfaceAffinity allowedSurfaces;

        [Tooltip("Tick to state the environments yourself instead of taking them from the corpus.")]
        public bool overrideEnvironments;

        [Tooltip("Environments this may appear in. Leave empty to say it may appear anywhere.")]
        public EnvironmentMask allowedEnvironments;

        [Tooltip("Whether being inside geometry is acceptable. Auto works it out from the enemy and the corpus.")]
        public InSolidPolicy insideSolid = InSolidPolicy.Auto;

        [TextArea]
        public string notes;

        public string Key => spawnPrefab ? spawnPrefab.name : spawnPrefabName;

        public bool Matches(string name)
        {
            return !string.IsNullOrEmpty(name) && string.Equals(Key, name, StringComparison.Ordinal);
        }
    }

    /// <summary>Resolves the digest against the authored overrides.</summary>
    public static class SpawnRules
    {
        public const string DefaultAssetPath = "Assets/Editor/SpawnCorpus/SpawnPlacementRules.asset";

        private static SpawnPlacementRules _asset;
        private static bool _searched;

        public static SpawnPlacementRules Asset
        {
            get
            {
                if (_searched) return _asset;
                _searched = true;
                var guid = AssetDatabase.FindAssets("t:SpawnPlacementRules").FirstOrDefault();
                if (guid != null)
                {
                    _asset = AssetDatabase.LoadAssetAtPath<SpawnPlacementRules>(AssetDatabase.GUIDToAssetPath(guid));
                }

                return _asset;
            }
        }

        public static void Reload()
        {
            _searched = false;
            _asset = null;
        }

        private static SpawnPrefabRule RuleFor(DigestPrefab entry)
        {
            return entry != null && Asset != null ? Asset.FindSpawnRule(entry.name) : null;
        }

        public static SurfaceAffinity AllowedSurfacesOf(DigestPrefab entry)
        {
            var rule = RuleFor(entry);
            if (rule is { overrideSurfaces: true }) { return rule.allowedSurfaces; }
            return entry?.allowedSurfaces ?? SurfaceAffinity.None;
        }

        /// <summary>Whether a person stated these surfaces, as opposed to them being measured.</summary>
        public static bool IsSurfaceAuthored(DigestPrefab entry)
        {
            var rule = RuleFor(entry);
            return rule is { overrideSurfaces: true };
        }

        /// <summary>
        /// Whether placements of this prefab are checked against its allowed surfaces. An authored set always is,
        /// whatever the terrain behaviour.
        /// </summary>
        public static bool RequiresSurface(DigestPrefab entry)
        {
            if (entry == null) { return false; }
            if (IsSurfaceAuthored(entry)) { return AllowedSurfacesOf(entry) != SurfaceAffinity.None; }

            if (TerrainBehaviourOf(entry) == TerrainBehaviour.PassesThrough) { return false; }
            return entry.requiresSurface;
        }

        /// <summary><see cref="RequiresSurface"/> with the asset lookups passed in.</summary>
        public static bool RequiresSurfaceGiven(DigestPrefab entry, bool authored, SurfaceAffinity authoredSurfaces)
        {
            if (entry == null) { return false; }
            if (authored) { return authoredSurfaces != SurfaceAffinity.None; }
            return entry.terrainBehaviour != TerrainBehaviour.PassesThrough && entry.requiresSurface;
        }

        public static EnvironmentMask AllowedEnvironmentsOf(DigestPrefab entry)
        {
            var rule = RuleFor(entry);
            if (rule is { overrideEnvironments: true }) { return rule.allowedEnvironments; }
            return entry?.allowedEnvironments ?? EnvironmentMask.None;
        }

        public static bool IsEnvironmentAuthored(DigestPrefab entry)
        {
            var rule = RuleFor(entry);
            return rule is { overrideEnvironments: true };
        }

        /// <summary>
        /// Whether placements of this prefab are checked against its environments: always for an authored list,
        /// otherwise once it has enough placements.
        /// </summary>
        public static bool RequiresEnvironment(DigestPrefab entry)
        {
            if (entry == null) { return false; }
            if (IsEnvironmentAuthored(entry)) { return AllowedEnvironmentsOf(entry) != EnvironmentMask.None; }
            return entry.requiresEnvironment;
        }

        /// <summary>
        /// Whether the palette offers this prefab for an environment: one it has been placed in or authored
        /// for. A prefab with no history and nothing authored is offered everywhere.
        /// </summary>
        public static bool OfferedInEnvironment(DigestPrefab entry, EnvironmentMask wanted)
        {
            if (entry == null) { return false; }

            var allowed = AllowedEnvironmentsOf(entry);
            if (allowed == EnvironmentMask.None) { return true; }

            return (allowed & wanted) != EnvironmentMask.None;
        }

        /// <summary>
        /// Whether the palette offers this prefab for a surface. An empty allowed set is offered under
        /// "Anywhere" and on every surface.
        /// </summary>
        public static bool OfferedOnSurface(DigestPrefab entry, SurfaceAffinity wanted)
        {
            if (entry == null) { return false; }

            var allowed = AllowedSurfacesOf(entry);
            if (wanted == SurfaceAffinity.None) { return allowed == SurfaceAffinity.None; }

            return allowed == SurfaceAffinity.None || (allowed & wanted) != 0;
        }

        /// <summary>
        /// Whether the palette offers this prefab for a phase of the run. A prefab never placed under a corruption
        /// toggle is offered for either.
        /// </summary>
        public static bool OfferedInPhase(DigestPrefab entry, CorruptionPhase wanted)
        {
            if (entry == null) { return false; }
            if (wanted == CorruptionPhase.None || wanted == CorruptionPhase.Always) { return true; }

            var allowed = entry.allowedPhases;
            return allowed == CorruptionPhase.None || (allowed & wanted) != 0;
        }

        /// <summary>The largest authored surface gap of any of these enemies.</summary>
        public static float SurfaceGapOf(IEnumerable<string> enemyNames)
        {
            return MonsterDefinitions.SurfaceGapOf(enemyNames);
        }

        public static float SurfaceGapOf(MonsterSpawnPoint spawn)
        {
            if (spawn == null || spawn.spawns == null) { return 0f; }
            return SurfaceGapOf(spawn.spawns.Where(i => i.prefab).Select(i => i.prefab.name));
        }

        /// <summary>Whether a person has set anything for this prefab.</summary>
        public static bool HasAuthoredRule(DigestPrefab entry)
        {
            var rule = RuleFor(entry);
            return rule != null &&
                   (rule.overrideSurfaces || rule.overrideEnvironments || rule.insideSolid != InSolidPolicy.Auto);
        }

        /// <summary>
        /// Whether a placement is checked at all: always when a rule is authored, otherwise once the prefab has
        /// enough placements.
        /// </summary>
        public static bool ShouldInspect(int uses, bool authored)
        {
            return authored || uses >= SpawnPlacement.k_MinimumPlacementsToJudge;
        }

        public static TerrainBehaviour TerrainBehaviourOf(DigestPrefab entry)
        {
            return Resolve(entry, MonsterDefinitions.TerrainOverrides());
        }

        /// <summary>The spawn point's terrain behaviour with any enemy overrides applied to its variants.</summary>
        public static TerrainBehaviour Resolve(DigestPrefab entry, IDictionary<string, TerrainBehaviour> enemyOverrides)
        {
            if (entry == null) { return TerrainBehaviour.Collides; }

            if (entry.variantBehaviours == null || entry.variantBehaviours.Count == 0)
            {
                return entry.terrainBehaviour;
            }

            var resolved = new List<TerrainBehaviour>(entry.variantBehaviours.Count);
            foreach (var pair in entry.variantBehaviours)
            {
                if (enemyOverrides == null || !enemyOverrides.TryGetValue(pair.Key, out var behaviour))
                {
                    if (!Enum.TryParse(pair.Value, out behaviour)) { behaviour = TerrainBehaviour.Collides; }
                }

                resolved.Add(behaviour);
            }

            return SpawnCorpusDigest.Combine(resolved);
        }

        public static bool AllowsInsideSolid(DigestPrefab entry)
        {
            var rule = RuleFor(entry);
            var policy = rule?.insideSolid ?? InSolidPolicy.Auto;
            return AllowsInsideSolid(TerrainBehaviourOf(entry), entry?.inSolidShare ?? 0f, policy);
        }

        /// <summary>
        /// Auto allows it when terrain does not stop the monster, or when nearly all of the prefab's placements
        /// are inside geometry.
        /// </summary>
        public static bool AllowsInsideSolid(TerrainBehaviour behaviour, float inSolidShare, InSolidPolicy policy)
        {
            return policy switch
            {
                InSolidPolicy.Allowed => true,
                InSolidPolicy.Flagged => false,
                _ => behaviour != TerrainBehaviour.Collides || inSolidShare >= SpawnPlacement.k_RequiredCoverage
            };
        }
    }
}
