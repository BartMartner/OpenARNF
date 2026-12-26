using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// Populates the open room: plans spawns toward the budget for each of its setups and creates them with
    /// Undo. Only adds spawns.
    ///
    /// A setup is the whole room when its spawns are loose, each branch of a SpawnOneChild that holds them,
    /// or either of those inside each half of a corruption split, with that half's monster pool and budget.
    /// An empty room in an environment that corrupts gets a split first. Rooms with several groups or splits
    /// are refused.
    /// </summary>
    public static class AutoPlacement
    {
        private const string EnemiesRoot = "Enemies";
        private const string EarlyHalf = "EarlyEnemies";
        private const string LateHalf = "LateEnemies";

        /// <summary>A part of the room that is filled on its own.</summary>
        private class Setup
        {
            /// <summary>Where new spawns go. Null means the room's Enemies object, created if missing.</summary>
            public Transform parent;
            public string name;

            /// <summary>Which half of a corruption split this fills, or Always outside one.</summary>
            public CorruptionPhase phase = CorruptionPhase.Always;

            /// <summary>The spawns present alongside this setup: its own and any shared by all setups.</summary>
            public List<MonsterSpawnPoint> neighbours = new();

            /// <summary>Expected monsters while this setup is the one in the room, shared spawns included.</summary>
            public float expected;

            /// <summary>An empty half, to be shaped loose or grouped before it is filled.</summary>
            public bool unshaped;
        }

        /// <summary>Why this room cannot be populated, or null when it can.</summary>
        public static string Refusal(Room room)
        {
            return Classify(room, out _, out _);
        }

        /// <param name="split">True when the room is empty and its environment corrupts, so a split is built first.</param>
        private static string Classify(Room room, out List<Setup> setups, out bool split)
        {
            setups = null;
            split = false;
            if (room == null) { return "No Room in the open scene."; }

            var digest = DigestCache.Current;
            var environment = room.roomInfo.environmentType.ToString();
            if (digest?.FindBudget(environment) == null)
            {
                return $"No budget for {environment} in the digest. Rebuild the digest.";
            }

            var spawns = room.GetComponentsInChildren<MonsterSpawnPoint>(true).Where(sp => !FleshLumps.IsLump(sp)).ToArray();
            var groups = room.GetComponentsInChildren<SpawnOneChild>(true);
            var splits = room.GetComponentsInChildren<ToggleBasedOnCorruption>(true);
            var exitToggles = room.GetComponentsInChildren<ExitObjectToggle>(true);

            if (spawns.Length == 0 && groups.Length == 0 && splits.Length == 0 && digest.UsesCorruption(environment))
            {
                split = true;
                return null;
            }

            if (splits.Length > 1)
            {
                return
                    $"This room has {splits.Length} corruption splits, one per area. Populate only fills a single split for now.";
            }

            if (splits.Length == 1)
            {
                var toggle = splits[0];
                if (!toggle.underCorruption || !toggle.overCorruption)
                {
                    return $"The corruption split on {toggle.name} is missing a half.";
                }

                var early = toggle.underCorruption.transform;
                var late = toggle.overCorruption.transform;
                var shared = spawns.Where(sp => !sp.transform.IsChildOf(early) && !sp.transform.IsChildOf(late)).ToList();
                var sharedGrouped = shared.FirstOrDefault(sp => sp.GetComponentInParent<SpawnOneChild>(true));
                if (sharedGrouped != null)
                {
                    return
                        $"A spawn outside the corruption halves ({sharedGrouped.name}) sits in a group, so there is no single setup it belongs to.";
                }

                var sharedExpected = Expected(shared, room.transform, exitToggles);
                setups = new List<Setup>();
                var refusal = SetupsIn(early, CorruptionPhase.Early, shared, sharedExpected, exitToggles, setups) ??
                              SetupsIn(late, CorruptionPhase.Late, shared, sharedExpected, exitToggles, setups);
                if (refusal != null) { setups = null; }
                return refusal;
            }

            setups = new List<Setup>();
            if (groups.Length == 0)
            {
                setups.Add(new Setup { name = room.sceneName, neighbours = spawns.ToList(), expected = SpawnBudget.ExpectedMonsters(room) });
                return null;
            }

            var containerRefusal = SetupsIn(room.transform, CorruptionPhase.Always, new List<MonsterSpawnPoint>(), 0f, exitToggles, setups);
            if (containerRefusal != null) { setups = null; }
            return containerRefusal;
        }

        /// <summary>
        /// The setups inside one container, the room or a corruption half: the container itself when its spawns
        /// are loose, or each branch of the single group that holds them.
        /// </summary>
        private static string SetupsIn(Transform container, CorruptionPhase phase, List<MonsterSpawnPoint> shared,
            float sharedExpected, ExitObjectToggle[] exitToggles, List<Setup> setups)
        {
            var spawns = container.GetComponentsInChildren<MonsterSpawnPoint>(true)
                .Where(sp => !shared.Contains(sp) && !FleshLumps.IsLump(sp)).ToList();
            var groups = container.GetComponentsInChildren<SpawnOneChild>(true);

            if (groups.Length > 1)
            {
                return
                    $"{container.name} has {groups.Length} spawn groups, one per area. Populate only fills a single group of setups for now.";
            }

            if (groups.Length == 0)
            {
                setups.Add(new Setup
                {
                    parent = container,
                    name = container.name,
                    phase = phase,
                    neighbours = spawns.Concat(shared).ToList(),
                    expected = Expected(spawns, container, exitToggles) + sharedExpected,
                    unshaped = spawns.Count == 0 && phase != CorruptionPhase.Always,
                });
                return null;
            }

            var group = groups[0].transform;
            var outside = spawns.FirstOrDefault(sp => !sp.transform.IsChildOf(group));
            if (outside != null)
            {
                return
                    $"{container.name} mixes loose spawns ({outside.name}) with a group of setups ({group.name}), so there is no single place new ones belong.";
            }

            foreach (Transform branch in group)
            {
                var inBranch = branch.GetComponentsInChildren<MonsterSpawnPoint>(true).ToList();
                setups.Add(new Setup
                {
                    parent = branch,
                    name = (phase == CorruptionPhase.Always ? "" : $"{container.name}/") + branch.name,
                    phase = phase,
                    neighbours = inBranch.Concat(shared).ToList(),
                    expected = Expected(inBranch, branch, exitToggles) + sharedExpected,
                });
            }

            return group.childCount == 0 ? $"{group.name} has no branches to fill." : null;
        }

        /// <summary>
        /// Expected monsters from these spawns given that everything above stop was rolled, with every exit
        /// present.
        /// </summary>
        private static float Expected(IEnumerable<MonsterSpawnPoint> spawns, Transform stop, ExitObjectToggle[] toggles)
        {
            var total = 0f;
            foreach (var spawn in spawns)
            {
                if (SpawnSceneContext.NotMatchOwner(spawn, toggles) != null) { continue; }
                total += SpawnSceneContext.EffectiveProbability(spawn, stop);
            }

            return total;
        }

        public static string Populate(Room room, int seed)
        {
            var refusal = Classify(room, out var setups, out var split);
            if (refusal != null) { return refusal; }

            var digest = DigestCache.Current;
            var environment = room.roomInfo.environmentType.ToString();
            var baseline = digest.FindBudget(environment);
            var cells = Mathf.Max(1, room.roomInfo.size.x * room.roomInfo.size.y);
            var scale = SpawnBudget.Budget(1f, cells, digest.budgetExponent);
            var random = new System.Random(seed);

            float BudgetFor(CorruptionPhase phase)
            {
                var n = phase == CorruptionPhase.Early && baseline.nEarly > 0f ? baseline.nEarly
                    : phase == CorruptionPhase.Late && baseline.nLate > 0f ? baseline.nLate
                    : baseline.n;
                return n * scale;
            }

            if (!split && setups.All(setup => !setup.unshaped && setup.expected >= BudgetFor(setup.phase)))
            {
                return "Already at budget: every setup has as many expected monsters as its budget or more.";
            }

            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();

            if (split) { setups = BuildSplit(room); }
            setups = setups.SelectMany(setup => setup.unshaped ? Shape(setup, environment, digest, random) : new[] { setup }).ToList();

            var lumpSpawns = room.GetComponentsInChildren<MonsterSpawnPoint>(true).Where(FleshLumps.IsLump).ToList();
            foreach (var setup in setups)
            {
                setup.neighbours = setup.neighbours.Concat(lumpSpawns).Distinct().ToList();
            }

            var plans = new List<(Setup setup, List<PlannedSpawn> plan)>();
            var snapshot = new ToggleSnapshot(room);
            var previousTriggers = Physics2D.queriesHitTriggers;
            Physics2D.queriesHitTriggers = false;

            try
            {
                SpawnCorpusExporter.ApplyToggles(room, null);
                Physics2D.SyncTransforms();

                for (var i = 0; i < setups.Count; i++)
                {
                    var setup = setups[i];
                    var target = BudgetFor(setup.phase) - setup.expected;
                    if (target <= 0f) { continue; }

                    var candidates = Candidates(room, digest, setup.phase);
                    if (candidates.Count == 0) { continue; }

                    var request = new SpawnPlanRequest { target = target, seed = seed + i + 1, candidates = candidates };
                    var space = new EditorPlacementSpace(room, seed + i + 1, setup.neighbours);
                    plans.Add((setup, SpawnPlanner.Plan(request, space)));
                }
            }
            finally
            {
                snapshot.Restore();
                Physics2D.SyncTransforms();
                Physics2D.queriesHitTriggers = previousTriggers;
            }

            Create(room, plans);
            Undo.CollapseUndoOperations(undoGroup);
            Undo.SetCurrentGroupName("Populate Room");

            var lines = new List<string>();
            foreach (var (setup, plan) in plans)
            {
                var total = setup.expected + plan.Sum(pl => pl.candidate.expectedMonsters);
                lines.Add(
                    $"{(setups.Count > 1 ? $"{setup.name}: " : "")}placed {plan.Count}, {total:0.0} of {BudgetFor(setup.phase):0.0}");
            }

            return $"{(lines.Count == 0 ? "Nothing placed" : string.Join("; ", lines))} (seed {seed}).";
        }

        private const string FlesheningRoot = "TheFleshening";

        /// <summary>Why flesh lumps cannot be populated in this room, or null when they can.</summary>
        public static string LumpRefusal(Room room)
        {
            if (room == null) { return "No Room in the open scene."; }

            var environment = room.roomInfo.environmentType.ToString();
            var baseline = DigestCache.Current?.FindBudget(environment);
            if (baseline == null) { return $"No budget for {environment} in the digest. Rebuild the digest."; }
            if (baseline.lumpsPerCell <= 0f) { return $"No flesh lumps in {environment} rooms."; }
            if (LumpCandidates(room).Count == 0) { return $"No flesh lump is offered in {environment}."; }

            return null;
        }

        /// <summary>
        /// Adds flesh lump spawn points under the room's TheFleshening, created at the room root if missing, up
        /// to the environment's lumps per cell. Each lump is placed in a rotation and contact the rooms use for it.
        /// </summary>
        public static string PopulateLumps(Room room, int seed)
        {
            var refusal = LumpRefusal(room);
            if (refusal != null) { return refusal; }

            var baseline = DigestCache.Current.FindBudget(room.roomInfo.environmentType.ToString());
            var cells = Mathf.Max(1, room.roomInfo.size.x * room.roomInfo.size.y);
            var budget = baseline.lumpsPerCell * cells;
            var existing = ExistingLumps(room);
            var target = budget - existing;
            if (target <= 0f) { return $"Already at budget: {existing} lumps of {budget:0.0}."; }

            var neighbours = room.GetComponentsInChildren<MonsterSpawnPoint>(true).ToList();
            var snapshot = new ToggleSnapshot(room);
            var previousTriggers = Physics2D.queriesHitTriggers;
            Physics2D.queriesHitTriggers = false;
            List<PlannedSpawn> plan;

            try
            {
                SpawnCorpusExporter.ApplyToggles(room, null);
                Physics2D.SyncTransforms();

                var request = new SpawnPlanRequest { target = target, seed = seed, candidates = LumpCandidates(room) };
                plan = SpawnPlanner.Plan(request, new EditorPlacementSpace(room, seed, neighbours, exactContact: true));
            }
            finally
            {
                snapshot.Restore();
                Physics2D.SyncTransforms();
                Physics2D.queriesHitTriggers = previousTriggers;
            }

            if (plan.Count == 0) { return $"Nothing placed, {existing} lumps of {budget:0.0} (seed {seed})."; }

            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();
            var setup = new Setup { parent = FlesheningOf(room), name = FlesheningRoot };
            Create(room, new List<(Setup, List<PlannedSpawn>)> { (setup, plan) });
            Undo.CollapseUndoOperations(undoGroup);
            Undo.SetCurrentGroupName("Populate Lumps");

            return $"Placed {plan.Count}, {existing + plan.Count} lumps of {budget:0.0} (seed {seed}).";
        }

        /// <summary>The flesh lump spawn points offered and used in this room's environment, weighted by use.</summary>
        private static List<SpawnCandidate> LumpCandidates(Room room)
        {
            var environment = room.roomInfo.environmentType.ToString();
            var mask = Environments.ToMask(room.roomInfo.environmentType);
            var result = new List<SpawnCandidate>();

            foreach (var entry in SpawnCatalog.All())
            {
                if (!FleshLumps.IsLump(entry)) { continue; }
                if (!SpawnRules.OfferedInEnvironment(entry, mask)) { continue; }
                if (!entry.environments.TryGetValue(environment, out var uses) || uses <= 0) { continue; }

                result.Add(new SpawnCandidate { id = entry.path, weight = uses, expectedMonsters = 1f });
            }

            return result;
        }

        /// <summary>Lump spawn points and hand-placed lumps in the room.</summary>
        private static int ExistingLumps(Room room)
        {
            var spawned = room.GetComponentsInChildren<MonsterSpawnPoint>(true).Count(FleshLumps.IsLump);
            var placed = room.GetComponentsInChildren<Enemy>(true).Count(enemy =>
                PrefabUtility.IsAnyPrefabInstanceRoot(enemy.gameObject) &&
                PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(enemy.gameObject).Contains("/Enemies/FleshLumps/"));
            return spawned + placed;
        }

        /// <summary>The room's TheFleshening at its root, or the one with the most children, created at the root if there is none.</summary>
        private static Transform FlesheningOf(Room room)
        {
            var all = room.GetComponentsInChildren<TheFleshening>(true);
            var atRoot = all.FirstOrDefault(f => f.transform.parent == room.transform);
            if (atRoot != null) { return atRoot.transform; }

            var busiest = all.OrderByDescending(f => f.transform.childCount).FirstOrDefault();
            if (busiest != null) { return busiest.transform; }

            var go = new GameObject(FlesheningRoot);
            Undo.RegisterCreatedObjectUndo(go, "Populate Lumps");
            Undo.SetTransformParent(go.transform, room.transform, "Populate Lumps");
            go.transform.localPosition = Vector3.zero;
            Undo.AddComponent<TheFleshening>(go);
            return go.transform;
        }

        /// <summary>
        /// Adds a ToggleBasedOnCorruption to Enemies with an active early half and an inactive late half, and
        /// returns them as unshaped setups.
        /// </summary>
        private static List<Setup> BuildSplit(Room room)
        {
            var enemies = EnemiesOf(room);
            var toggle = Undo.AddComponent<ToggleBasedOnCorruption>(enemies.gameObject);

            var early = NewChild(EarlyHalf, enemies, true);
            var late = NewChild(LateHalf, enemies, false);
            toggle.underCorruption = early.gameObject;
            toggle.overCorruption = late.gameObject;

            return new List<Setup>
            {
                new() { parent = early, name = EarlyHalf, phase = CorruptionPhase.Early, unshaped = true },
                new() { parent = late, name = LateHalf, phase = CorruptionPhase.Late, unshaped = true },
            };
        }

        /// <summary>
        /// Shapes an empty half from the environment's measured half shapes: loose, or a SpawnOneChild on the half
        /// with equally weighted branches Group1..N.
        /// </summary>
        private static IEnumerable<Setup> Shape(Setup half, string environment, Digest digest, System.Random random)
        {
            var measured = digest.FindHalfShape(environment, half.phase);
            var branches = measured == null ? 0 : SpawnShapes.PickBranches(measured.loose, measured.grouped, random);
            if (branches == 0)
            {
                half.unshaped = false;
                return new[] { half };
            }

            var group = Undo.AddComponent<SpawnOneChild>(half.parent.gameObject);
            group.weights = Enumerable.Repeat(1f, branches).ToList();

            var result = new List<Setup>();
            for (var b = 1; b <= branches; b++)
            {
                result.Add(new Setup
                {
                    parent = NewChild($"Group{b}", half.parent, b == 1),
                    name = $"{half.name}/Group{b}",
                    phase = half.phase,
                    neighbours = half.neighbours,
                    expected = half.expected,
                });
            }

            return result;
        }

        private static Transform NewChild(string name, Transform parent, bool active)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Populate Room");
            Undo.SetTransformParent(go.transform, parent, "Populate Room");
            go.transform.localPosition = Vector3.zero;
            go.SetActive(active);
            return go.transform;
        }

        /// <summary>
        /// The spawn points used in this room's environment and offered in the phase, weighted by how often the
        /// environment uses them.
        /// </summary>
        private static List<SpawnCandidate> Candidates(Room room, Digest digest, CorruptionPhase phase)
        {
            var environment = room.roomInfo.environmentType.ToString();
            var mask = Environments.ToMask(room.roomInfo.environmentType);
            var corruption = digest.UsesCorruption(environment);
            var result = new List<SpawnCandidate>();

            foreach (var entry in SpawnCatalog.All())
            {
                if (FleshLumps.IsLump(entry)) { continue; }
                if (!SpawnRules.OfferedInEnvironment(entry, mask)) { continue; }
                if (!entry.environments.TryGetValue(environment, out var uses) || uses <= 0) { continue; }

                if (phase == CorruptionPhase.Early || phase == CorruptionPhase.Late)
                {
                    if (!SpawnRules.OfferedInPhase(entry, phase)) { continue; }
                }
                else if (corruption && entry.allowedPhases != CorruptionPhase.None && entry.allowedPhases != CorruptionPhase.Always)
                {
                    continue;
                }

                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(entry.path);
                var spawnPoint = asset ? asset.GetComponent<MonsterSpawnPoint>() : null;
                if (spawnPoint == null) { continue; }

                result.Add(new SpawnCandidate
                {
                    id = entry.path,
                    weight = uses,
                    expectedMonsters = 1f - spawnPoint.spawnNothingChance,
                });
            }

            return result;
        }

        private static void Create(Room room, List<(Setup setup, List<PlannedSpawn> plan)> plans)
        {
            foreach (var (setup, plan) in plans)
            {
                if (plan.Count == 0) { continue; }
                var parent = setup.parent != null ? setup.parent : EnemiesOf(room);

                foreach (var planned in plan)
                {
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(planned.candidate.id);
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
                    Undo.RegisterCreatedObjectUndo(instance, "Populate Room");

                    instance.transform.SetPositionAndRotation(
                        new Vector3(planned.position.x, planned.position.y, parent.position.z), planned.rotation);

                    if (planned.startingDirection != Vector3.zero)
                    {
                        var spawn = instance.GetComponent<MonsterSpawnPoint>();
                        EntryThreatCheck.ApplyStart(spawn, planned.startingDirection);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(spawn);
                    }
                }
            }
        }

        private static Transform EnemiesOf(Room room)
        {
            var enemies = room.transform.Find(EnemiesRoot);
            if (enemies != null) { return enemies; }

            var go = new GameObject(EnemiesRoot);
            Undo.RegisterCreatedObjectUndo(go, "Populate Room");
            Undo.SetTransformParent(go.transform, room.transform, "Populate Room");
            go.transform.localPosition = Vector3.zero;
            return go.transform;
        }

        /// <summary>The active state of each door toggle's branches, restorable after planning.</summary>
        private class ToggleSnapshot
        {
            private readonly List<(GameObject go, bool active)> _states = new();

            public ToggleSnapshot(Room room)
            {
                foreach (var toggle in room.GetComponentsInChildren<ExitObjectToggle>(true))
                {
                    Keep(toggle.exitMatch);
                    Keep(toggle.exitNotMatch);
                }

                foreach (var toggle in room.GetComponentsInChildren<NeedLocalPositionToggle>(true))
                {
                    Keep(toggle.needed);
                    Keep(toggle.notNeeded);
                }
            }

            private void Keep(GameObject go)
            {
                if (go) { _states.Add((go, go.activeSelf)); }
            }

            public void Restore()
            {
                foreach (var (go, active) in _states)
                {
                    if (go && go.activeSelf != active) { go.SetActive(active); }
                }
            }
        }
    }

    /// <summary>
    /// The open room scene as an IPlacementSpace. Each try instantiates the spawn point, snaps it, runs the
    /// Room Report's checks on it, and destroys it.
    /// </summary>
    internal class EditorPlacementSpace : IPlacementSpace
    {
        private readonly Room _room;
        private readonly RoomTransitionTrigger[] _exits;
        private readonly ExitObjectToggle[] _toggles;
        private readonly List<Vector2> _points = new();
        private readonly List<Rect> _bodies = new();
        private readonly System.Random _random;
        private readonly bool _exactContact;

        public IReadOnlyList<Vector2> CandidatePoints => _points;

        /// <summary>Expects the room in its all-exits configuration.</summary>
        /// <param name="neighbours">The spawns already present alongside anything placed here.</param>
        /// <param name="exactContact">
        /// Tries each half-tile point in all four rotations without snapping, and accepts only rotation and
        /// contact pairs the prefab has been placed with.
        /// </param>
        public EditorPlacementSpace(Room room, int seed, IEnumerable<MonsterSpawnPoint> neighbours, bool exactContact = false)
        {
            _room = room;
            _random = new System.Random(seed);
            _exactContact = exactContact;
            _exits = room.GetComponentsInChildren<RoomTransitionTrigger>(true);
            _toggles = room.GetComponentsInChildren<ExitObjectToggle>(true);

            var bounds = room.worldBounds;
            var step = exactContact ? 0.5f : 1f;
            for (var x = bounds.min.x + 0.5f; x < bounds.max.x; x += step)
            {
                for (var y = bounds.min.y + 0.5f; y < bounds.max.y; y += step)
                {
                    var point = new Vector2(x, y);
                    if (!Physics2D.OverlapPoint(point, SpawnSnapping.k_TerrainMask)) { _points.Add(point); }
                }
            }

            foreach (var spawn in neighbours)
            {
                _bodies.Add(Solid(EntryThreatCheck.Body(spawn)));
            }
        }

        public bool TryPlace(SpawnCandidate candidate, Vector2 point, IReadOnlyList<PlannedSpawn> planned, out PlannedSpawn placed)
        {
            placed = default;

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(candidate.id);
            var entry = SpawnCatalog.Find(asset.name);
            if (entry == null) { return false; }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, _room.transform);
            try
            {
                foreach (var rotation in Rotations(instance.transform.rotation))
                {
                    instance.transform.SetPositionAndRotation(point, rotation);

                    if (!_exactContact && SpawnRules.RequiresSurface(entry) &&
                        !SpawnSnapping.SnapToSurface(instance.transform, SpawnRules.AllowedSurfacesOf(entry)))
                    {
                        return false;
                    }

                    if (Accept(candidate, entry, instance, out placed)) { return true; }
                }

                return false;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        /// <summary>The prefab's own rotation, or in exact-contact mode all four quarter turns from a random start.</summary>
        private IEnumerable<Quaternion> Rotations(Quaternion own)
        {
            if (!_exactContact)
            {
                yield return own;
                yield break;
            }

            var first = _random.Next(4);
            for (var i = 0; i < 4; i++)
            {
                yield return Quaternion.Euler(0f, 0f, (first + i) % 4 * 90f);
            }
        }

        /// <summary>Runs every placement check on the instance as posed, and records it when it passes.</summary>
        private bool Accept(SpawnCandidate candidate, DigestPrefab entry, GameObject instance, out PlannedSpawn placed)
        {
            placed = default;
            var position = (Vector2)instance.transform.position;
            var spawn = instance.GetComponent<MonsterSpawnPoint>();
            var body = Solid(EntryThreatCheck.Body(spawn));
            if (Overlaps(body)) { return false; }

            if (!SpawnRules.AllowsInsideSolid(entry) && Buried(spawn, position, instance.transform.rotation)) { return false; }
            var start = Vector3.zero;
            if (EntryThreatCheck.AimsPongers(spawn))
            {
                var safest = EntryThreatCheck.SafestStart(spawn, _exits, _toggles);
                if (!safest.HasValue) { return false; }
                start = safest.Value;
                EntryThreatCheck.ApplyStart(spawn, start);
            }

            var issues = new List<SpawnIssue>();
            RoomAnalysis.InspectPlacement(spawn, _room, issues);
            EntryThreatCheck.InspectSpawn(spawn, _exits, _toggles, issues);
            if (issues.Count > 0 || !HoldsWithEachDoorAbsent(spawn)) { return false; }
            if (!AsOftenAsTheRooms(entry, spawn, position, instance.transform.rotation)) { return false; }

            _bodies.Add(body);

            placed = new PlannedSpawn
            {
                candidate = candidate,
                position = position,
                rotation = instance.transform.rotation,
                startingDirection = start,
            };
            return true;
        }

        /// <summary>Whether the monster's collider, inset slightly, overlaps terrain.</summary>
        private static bool Buried(MonsterSpawnPoint spawn, Vector2 position, Quaternion rotation)
        {
            var extents = SpawnProbe.Rotate(SpawnProbe.ExtentsFor(spawn), rotation);
            if (!extents.valid) { return Physics2D.OverlapPoint(position, SpawnSnapping.k_TerrainMask) != null; }

            const float inset = 0.05f;
            var size = new Vector2(Mathf.Max(extents.Width - 2f * inset, 0.01f), Mathf.Max(extents.Height - 2f * inset, 0.01f));
            var centre = position + new Vector2((extents.left + extents.right) / 2f, (extents.bottom + extents.top) / 2f);
            return Physics2D.OverlapBox(centre, size, 0f, SpawnSnapping.k_TerrainMask) != null;
        }

        /// <summary>
        /// Keeps a spot with probability equal to the prefab's share of placements with this contact, relative to
        /// its most common contact, and never below one placement's worth. In exact-contact mode the share is of
        /// this rotation and contact together, and an unmeasured pair is never kept.
        /// </summary>
        private bool AsOftenAsTheRooms(DigestPrefab entry, MonsterSpawnPoint spawn, Vector2 position, Quaternion rotation)
        {
            var shares = _exactContact ? entry.poseShares : entry.contactShares;
            if (entry.uses <= 0 || shares.Count == 0) { return !_exactContact; }

            var contact = SpawnProbe.Contact(position, SpawnProbe.ExtentsFor(spawn), rotation, SpawnRules.SurfaceGapOf(spawn));
            if (_exactContact)
            {
                var posed = entry.PoseShareOf(SpawnPlacement.DescribePose(rotation.eulerAngles.z, contact));
                return posed > 0f && _random.NextDouble() < posed / shares.Values.Max();
            }

            var share = Mathf.Max(entry.ShareOf(SpawnPlacement.Describe(contact)), 1f / entry.uses);
            return _random.NextDouble() < share / shares.Values.Max();
        }

        /// <summary>Whether the body overlaps a neighbour's or an accepted placement's. Touching edges do not count.</summary>
        private bool Overlaps(Rect body)
        {
            const float inset = 0.05f;
            var inner = Rect.MinMaxRect(body.xMin + inset, body.yMin + inset, body.xMax - inset, body.yMax - inset);
            foreach (var other in _bodies)
            {
                if (inner.Overlaps(other)) { return true; }
            }

            return false;
        }

        /// <summary>The body, or the tile around its pivot when it has no collider to measure.</summary>
        private static Rect Solid(Rect body)
        {
            return body.width > 0f && body.height > 0f ? body : new Rect(body.center - Vector2.one / 2f, Vector2.one);
        }

        /// <summary>Whether the spawn passes the placement checks with each door toggle inverted in turn.</summary>
        private bool HoldsWithEachDoorAbsent(MonsterSpawnPoint spawn)
        {
            if (_toggles.Length == 0) { return true; }

            var issues = new List<SpawnIssue>();
            try
            {
                foreach (var toggle in _toggles)
                {
                    SpawnCorpusExporter.ApplyToggles(_room, toggle);
                    Physics2D.SyncTransforms();
                    RoomAnalysis.InspectPlacement(spawn, _room, issues);
                    if (issues.Count > 0) { return false; }
                }

                return true;
            }
            finally
            {
                SpawnCorpusExporter.ApplyToggles(_room, null);
                Physics2D.SyncTransforms();
            }
        }
    }
}
