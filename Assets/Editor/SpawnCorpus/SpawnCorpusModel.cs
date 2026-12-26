using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>Which solid surfaces a monster's collider faces are touching.</summary>
    [Flags]
    public enum SurfaceContact
    {
        None = 0,
        Floor = 1,
        Ceiling = 2,
        WallLeft = 4,
        WallRight = 8,
        InSolid = 16,
    }

    /// <summary>
    /// Distance from each face of a monster's collider to the nearest geometry, in world units, or NotFound
    /// when nothing is within reach.
    /// </summary>
    public struct SurfaceGaps
    {
        /// <summary>No geometry within reach of that face.</summary>
        public const float NotFound = -999f;

        public float down;
        public float up;
        public float left;
        public float right;

        /// <summary>The spawn pivot itself is inside geometry.</summary>
        public bool overlapping;
    }

    /// <summary>The set of surfaces a monster may be placed on.</summary>
    [Flags]
    [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public enum SurfaceAffinity
    {
        None = 0,
        Floor = 1,
        Ceiling = 2,
        Wall = 4,

        /// <summary>
        /// Mounted against the backdrop, touching no geometry. Unlike None, which places no requirement, this
        /// restricts the monster to open space.
        /// </summary>
        Background = 8,
    }

    public static class Environments
    {
        public static EnvironmentMask ToMask(EnvironmentType type)
        {
            return (EnvironmentMask)(1 << (int)type);
        }

        /// <summary>Parses an environment name. Unknown names contribute nothing.</summary>
        public static EnvironmentMask ToMask(string environmentName)
        {
            return Enum.TryParse(environmentName, out EnvironmentType parsed) ? ToMask(parsed) : EnvironmentMask.None;
        }

        public static string Describe(EnvironmentMask mask)
        {
            if (mask == EnvironmentMask.None) { return "nowhere"; }

            var parts = new List<string>();
            foreach (EnvironmentMask value in Enum.GetValues(typeof(EnvironmentMask)))
            {
                if (value != EnvironmentMask.None && (mask & value) == value) { parts.Add(value.ToString()); }
            }

            return string.Join("/", parts);
        }
    }

    /// <summary>
    /// Whether level geometry stops a monster: it collides with terrain, passes through it, or never moves.
    /// </summary>
    [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public enum TerrainBehaviour
    {
        Collides,
        PassesThrough,
        Stationary,
    }

    public static class SpawnPlacement
    {
        /// <summary>Share of a prefab's placements its allowed surfaces must cover before they are enforced.</summary>
        public const float k_RequiredCoverage = 0.8f;

        /// <summary>Coverage a surface must add to be admitted to the allowed set.</summary>
        public const float k_MinimumSurfaceGain = 0.03f;

        /// <summary>Coverage at which adding further surfaces stops.</summary>
        public const float k_SufficientCoverage = 0.95f;

        /// <summary>Placements a prefab needs before its surfaces and environments are enforced.</summary>
        public const int k_MinimumPlacementsToJudge = 8;

        /// <summary>
        /// How far a collider face may sit from its expected gap and still count as touching: one probe step.
        /// </summary>
        public const float k_SurfaceTolerance = 0.1f;

        /// <summary>How far beyond each face the probe looks; the largest gap the corpus records.</summary>
        public const float k_ProbeReach = 0.5f;

        /// <summary>
        /// The surfaces a monster is touching, from the gap between each collider face and the nearest geometry.
        /// InSolid when the pivot is in rock and no face is touching anything.
        /// </summary>
        /// <param name="surfaceGap">How far this monster's collider sits short of its surface when placed correctly.</param>
        public static SurfaceContact FromGaps(SurfaceGaps gaps, float tolerance = k_SurfaceTolerance, float surfaceGap = 0f)
        {
            var contact = SurfaceContact.None;
            if (Touching(gaps.down, tolerance, surfaceGap)) { contact |= SurfaceContact.Floor; }
            if (Touching(gaps.up, tolerance, surfaceGap)) { contact |= SurfaceContact.Ceiling; }
            if (Touching(gaps.left, tolerance, surfaceGap)) { contact |= SurfaceContact.WallLeft; }
            if (Touching(gaps.right, tolerance, surfaceGap)) { contact |= SurfaceContact.WallRight; }

            return contact == SurfaceContact.None && gaps.overlapping ? SurfaceContact.InSolid : contact;
        }

        /// <summary>Whether a face gap is within tolerance of the expected surface gap, on either side.</summary>
        private static bool Touching(float gap, float tolerance, float surfaceGap) =>
            gap > SurfaceGaps.NotFound && gap >= surfaceGap - tolerance && gap <= surfaceGap + tolerance;

        /// <summary>A rotation rounded to the nearest quarter turn, with the contact: "90 wallL".</summary>
        public static string DescribePose(float rotationZ, SurfaceContact contact)
        {
            var quarter = ((Mathf.RoundToInt(rotationZ / 90f) % 4) + 4) % 4 * 90;
            return $"{quarter} {Describe(contact)}";
        }

        public static string Describe(SurfaceContact contact)
        {
            if (contact == SurfaceContact.InSolid) { return "in-solid"; }
            if (contact == SurfaceContact.None) { return "open"; }

            var parts = new List<string>(4);
            if ((contact & SurfaceContact.Floor) != 0) { parts.Add("floor"); }
            if ((contact & SurfaceContact.Ceiling) != 0) { parts.Add("ceiling"); }
            if ((contact & SurfaceContact.WallLeft) != 0) { parts.Add("wallL"); }
            if ((contact & SurfaceContact.WallRight) != 0) { parts.Add("wallR"); }
            return string.Join("+", parts);
        }

        /// <summary>Inverse of <see cref="Describe(SurfaceContact)"/>.</summary>
        public static SurfaceContact Parse(string description)
        {
            if (string.IsNullOrEmpty(description) || description == "open") { return SurfaceContact.None; }
            if (description == "in-solid") { return SurfaceContact.InSolid; }

            var contact = SurfaceContact.None;
            foreach (var part in description.Split('+'))
            {
                switch (part)
                {
                    case "floor": contact |= SurfaceContact.Floor; break;
                    case "ceiling": contact |= SurfaceContact.Ceiling; break;
                    case "wallL": contact |= SurfaceContact.WallLeft; break;
                    case "wallR": contact |= SurfaceContact.WallRight; break;
                }
            }

            return contact;
        }

        public static string Describe(SurfaceAffinity affinity)
        {
            if (affinity == SurfaceAffinity.None) { return "anywhere"; }

            var parts = new List<string>(4);
            if ((affinity & SurfaceAffinity.Floor) != 0) { parts.Add("floor"); }
            if ((affinity & SurfaceAffinity.Ceiling) != 0) { parts.Add("ceiling"); }
            if ((affinity & SurfaceAffinity.Wall) != 0) { parts.Add("wall"); }
            if ((affinity & SurfaceAffinity.Background) != 0) { parts.Add("background"); }
            return string.Join("/", parts);
        }

        /// <summary>
        /// The surface set a contact belongs to: either wall reads as Wall, touching nothing as Background,
        /// and in-solid as None.
        /// </summary>
        public static SurfaceAffinity ToAffinity(SurfaceContact contact)
        {
            if (contact == SurfaceContact.InSolid) { return SurfaceAffinity.None; }
            if (contact == SurfaceContact.None) { return SurfaceAffinity.Background; }

            var affinity = SurfaceAffinity.None;
            if ((contact & SurfaceContact.Floor) != 0) { affinity |= SurfaceAffinity.Floor; }
            if ((contact & SurfaceContact.Ceiling) != 0) { affinity |= SurfaceAffinity.Ceiling; }
            if ((contact & (SurfaceContact.WallLeft | SurfaceContact.WallRight)) != 0)
            {
                affinity |= SurfaceAffinity.Wall;
            }

            return affinity;
        }

        /// <summary>Whether the contact touches any of the allowed surfaces. Always true when none are required.</summary>
        public static bool Satisfies(SurfaceAffinity allowed, SurfaceContact contact)
        {
            if (allowed == SurfaceAffinity.None) { return true; }
            return (ToAffinity(contact) & allowed) != 0;
        }

        /// <summary>The Y rotation of a wall mount: 0 against a wall on its left, 180 against one on its right.</summary>
        public static float WallRotationY(bool wallIsOnLeft)
        {
            return wallIsOnLeft ? 0f : 180f;
        }

        /// <summary>The surface a monster's bottom points at under this rotation.</summary>
        public static SurfaceContact SurfaceBelow(Quaternion rotation)
        {
            var bottom = rotation * Vector3.down;
            if (Mathf.Abs(bottom.x) > Mathf.Abs(bottom.y))
            {
                return bottom.x > 0f ? SurfaceContact.WallRight : SurfaceContact.WallLeft;
            }

            return bottom.y > 0f ? SurfaceContact.Ceiling : SurfaceContact.Floor;
        }

        /// <summary>Whether this point can roll a monster with StickyWalkerBehavior.</summary>
        public static bool AnchorsByBottom(MonsterSpawnPoint spawn)
        {
            if (spawn == null || spawn.spawns == null) { return false; }
            foreach (var info in spawn.spawns)
            {
                if (info.prefab && info.prefab.GetComponentInChildren<StickyWalkerBehavior>(true)) { return true; }
            }

            return false;
        }

        /// <summary>
        /// The Z rotation that points a monster's bottom at the surface, keeping its X and Y. Null when no
        /// quarter turn does.
        /// </summary>
        public static float? AnchorRotationZ(Vector3 euler, SurfaceContact surface)
        {
            for (var z = 0; z < 360; z += 90)
            {
                if (SurfaceBelow(Quaternion.Euler(euler.x, euler.y, z)) == surface) { return z; }
            }

            return null;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Corpus - the full export.
    // ---------------------------------------------------------------------------------------------

    public class CorpusFile
    {
        public List<CorpusRoom> rooms = new();
    }

    /// <summary>
    /// When in a run a spawn can appear: under a ToggleBasedOnCorruption's early half, its late half, or
    /// always.
    /// </summary>
    [Flags]
    public enum CorruptionPhase
    {
        None = 0,
        Early = 1,
        Late = 2,
        Always = Early | Late,
    }

    public static class Corruption
    {
        public const string EarlyName = "Early";
        public const string LateName = "Late";

        public static CorruptionPhase Parse(string phase)
        {
            if (string.Equals(phase, EarlyName, StringComparison.Ordinal)) { return CorruptionPhase.Early; }
            if (string.Equals(phase, LateName, StringComparison.Ordinal)) { return CorruptionPhase.Late; }

            return CorruptionPhase.Always;
        }

        public static string Describe(CorruptionPhase phase)
        {
            return phase switch
            {
                CorruptionPhase.Early => EarlyName,
                CorruptionPhase.Late => LateName,
                CorruptionPhase.Always => "early and late",
                _ => "none",
            };
        }
    }

    public class CorpusRoom
    {
        public string sceneName;
        public string environmentType;
        public int sizeX;
        public int sizeY;
        public List<CorpusSpawn> spawns = new();
    }

    public class CorpusSpawn
    {
        public string hierarchyPath;
        public string prefabName;
        public string prefabPath;
        public string prefabFolder;
        public string prefabGuid;
        public float rotationZ;
        public float effectiveProbability;
        public string probeConfiguration;

        /// <summary>The exporter's contact verdict. Empty in a corpus exported before contact was recorded.</summary>
        public string contact;

        /// <summary>Early, Late or Both when a corruption toggle gates this spawn; empty when none does.</summary>
        public string corruptionPhase;

        /// <summary>The raw distance from each collider face to the nearest geometry.</summary>
        public float gapDown = SurfaceGaps.NotFound;
        public float gapUp = SurfaceGaps.NotFound;
        public float gapLeft = SurfaceGaps.NotFound;
        public float gapRight = SurfaceGaps.NotFound;
        public bool overlapping;

        public List<CorpusContainer> containers = new();
        public List<CorpusVariant> variants = new();
    }

    public class CorpusVariant
    {
        public string enemyName;
        public string enemyPath;
    }

    public class CorpusContainer
    {
        public string type;
        public string name;

        /// <summary>For a SpawnOneChild, the branch this spawn is under; for a corruption toggle, Early or Late.</summary>
        public string branchName;
        public int branchCount;
    }

    // ---------------------------------------------------------------------------------------------
    // Digest - the summary of the corpus the editor tools read.
    // ---------------------------------------------------------------------------------------------

    public class Digest
    {
        public int roomsAnalyzed;
        public int spawnsAnalyzed;
        public List<DigestPrefab> prefabs = new();

        /// <summary>The size falloff k in a budget of N x cells^k.</summary>
        public float budgetExponent = 1f;

        public List<DigestBudget> budgets = new();

        public List<DigestHalfShape> halfShapes = new();

        public DigestHalfShape FindHalfShape(string environmentType, CorruptionPhase phase)
        {
            var name = phase.ToString();
            foreach (var shape in halfShapes)
            {
                if (shape.environmentType == environmentType && shape.phase == name) { return shape; }
            }

            return null;
        }

        public DigestBudget FindBudget(string environmentType)
        {
            foreach (var b in budgets)
            {
                if (b.environmentType == environmentType) { return b; }
            }

            return null;
        }

        /// <summary>Environments whose rooms gate spawns on corruption.</summary>
        public List<string> corruptionEnvironments = new();

        public bool UsesCorruption(string environmentType)
        {
            return !string.IsNullOrEmpty(environmentType) && corruptionEnvironments.Contains(environmentType);
        }

        [JsonIgnore] private Dictionary<string, DigestPrefab> _byName;

        public DigestPrefab Find(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName)) { return null; }

            if (_byName == null)
            {
                _byName = new Dictionary<string, DigestPrefab>();
                foreach (var p in prefabs) { _byName[p.name] = p; }
            }

            return _byName.TryGetValue(prefabName, out var found) ? found : null;
        }

    }

    public class DigestPrefab
    {
        public string name;
        public string path;
        public string guid;
        public string folder;
        public int uses;
        public int roomsUsedIn;

        /// <summary>The surfaces this prefab is placed on, as a set.</summary>
        public SurfaceAffinity allowedSurfaces;

        /// <summary>Share of this prefab's placements that <see cref="allowedSurfaces"/> accounts for.</summary>
        public float surfaceCoverage;

        /// <summary>Whether placements of this prefab are checked against its allowed surfaces.</summary>
        public bool requiresSurface;

        public float inSolidShare;

        /// <summary>Exact contact class -> share of this prefab's placements.</summary>
        public Dictionary<string, float> contactShares = new();

        /// <summary>Quarter turn and exact contact class, as DescribePose writes them -> share of this prefab's placements.</summary>
        public Dictionary<string, float> poseShares = new();

        /// <summary>Environment name -> number of placements.</summary>
        public Dictionary<string, int> environments = new();

        /// <summary>Every environment this prefab has been placed in.</summary>
        public EnvironmentMask allowedEnvironments;

        /// <summary>Whether placements of this prefab are checked against its environments.</summary>
        public bool requiresEnvironment;

        /// <summary>Phase name -> number of placements, in the environments that gate on corruption.</summary>
        public Dictionary<string, int> corruptionPhases = new();

        /// <summary>Every phase this prefab has been placed in. None when it has never been under a toggle.</summary>
        public CorruptionPhase allowedPhases;

        public float medianEffectiveProbability;
        public string commonContainer;

        /// <summary>Collides when at least one enemy this point can roll is stopped by terrain.</summary>
        public TerrainBehaviour terrainBehaviour;

        /// <summary>Enemy prefab -> its terrain behaviour.</summary>
        public Dictionary<string, string> variantBehaviours = new();

        public bool StoppedByTerrain => terrainBehaviour == TerrainBehaviour.Collides;

        public int UsesIn(string environmentType)
        {
            return environments.TryGetValue(environmentType, out var count) ? count : 0;
        }

        public float ShareOf(string contactDescription)
        {
            return contactShares.TryGetValue(contactDescription, out var share) ? share : 0f;
        }

        public float PoseShareOf(string poseDescription)
        {
            return poseShares.TryGetValue(poseDescription, out var share) ? share : 0f;
        }
    }

    /// <summary>
    /// One environment's monster budget, in expected monsters per 1x1-equivalent (expected / cells^k).
    /// </summary>
    public class DigestBudget
    {
        public string environmentType;
        public int rooms;
        public float n;
        public float low;
        public float high;

        /// <summary>
        /// N for each half of a corruption split: one half plus the spawns shared by both. Zero where the
        /// environment has no split.
        /// </summary>
        public float nEarly;
        public float nLate;

        /// <summary>Median flesh lumps per room cell, over the environment's rooms that have lumps. Zero where none do.</summary>
        public float lumpsPerCell;
    }

    /// <summary>
    /// How an environment arranges the spawns inside one half of a corruption split: loose, or a
    /// SpawnOneChild group with some number of branches.
    /// </summary>
    public class DigestHalfShape
    {
        public string environmentType;
        public string phase;
        public int loose;

        /// <summary>Branch count -> halves grouped that way.</summary>
        public Dictionary<int, int> grouped = new();
    }

    public static class SpawnCorpusPaths
    {
        public static string Directory => Path.Combine(Path.GetDirectoryName(Application.dataPath), "SpawnCorpus");

        public static string Corpus => Path.Combine(Directory, "spawn-corpus.json");

        public static string DigestFile => Path.Combine(Directory, "spawn-digest.json");
    }

    /// <summary>The loaded digest, shared by every tool.</summary>
    public static class DigestCache
    {
        private static Digest _digest;
        private static bool _attempted;

        public static Digest Current
        {
            get
            {
                if (!_attempted) { Reload(); }
                return _digest;
            }
        }

        public static bool Available => Current != null;

        public static void Reload()
        {
            _attempted = true;
            _digest = null;
            SpawnCatalog.Reload();

            var path = SpawnCorpusPaths.DigestFile;
            if (!File.Exists(path)) { return; }

            try
            {
                _digest = JsonConvert.DeserializeObject<Digest>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogError($"Spawn corpus: could not read digest at {path}: {e.Message}");
            }
        }

        public static string MissingMessage => "No digest yet. Run MegaBeast > Monster Placement > Export Corpus, which builds it.";
    }
}
