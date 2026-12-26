using System;
using System.Collections.Generic;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// Checks each spawn point against the room's doors: a monster that hurts on contact standing in a door's
    /// entry zone, a trigger line that crosses the zone, or an opening heading that runs into it. Lines come
    /// from behaviours implementing IEntryThreat; other behaviours are not checked.
    /// </summary>
    public static class EntryThreatCheck
    {
        /// <summary>Side of the square around each arrival point, in tiles.</summary>
        public const float k_EntryZoneSize = 4f;

        /// <summary>
        /// How far from a door's zone a monster's opening heading still counts, measured from where it starts.
        /// Triggers have no limit.
        /// </summary>
        public const float k_HeadingRange = 4f;

        /// <param name="setGeometry">Inverts door toggles for spawns that need them; see SpawnSceneContext.ForEachSpawn.</param>
        public static void Inspect(Room room, List<SpawnIssue> issues, bool setGeometry = false)
        {
            var exits = room.GetComponentsInChildren<RoomTransitionTrigger>(true);
            if (exits.Length == 0) { return; }

            var toggles = room.GetComponentsInChildren<ExitObjectToggle>(true);
            SpawnSceneContext.ForEachSpawn(room, toggles, setGeometry, spawn => InspectSpawn(spawn, exits, toggles, issues));
        }

        /// <summary>One spawn against every door it can coexist with, in the geometry as it stands.</summary>
        public static void InspectSpawn(MonsterSpawnPoint spawn, RoomTransitionTrigger[] exits, ExitObjectToggle[] toggles,
            List<SpawnIssue> issues)
        {
            var threats = new List<(Enemy prefab, EntryThreat threat)>();
            spawn.DescribeEntryThreats(threats);
            var body = Body(spawn);
            var hurtsOnContact = HurtsOnContact(spawn);

            var firstIssue = issues.Count;
            foreach (var exit in exits)
            {
                if (!CoexistsWith(spawn, exit, toggles)) { continue; }

                var zone = EntryZone(exit);

                if (hurtsOnContact && zone.Overlaps(body))
                {
                    issues.Add(new SpawnIssue
                    {
                        kind = IssueKind.EntryOccupied,
                        target = spawn.gameObject,
                        prefabName = System.IO.Path.GetFileNameWithoutExtension(
                            UnityEditor.PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(spawn.gameObject)),
                        message =
                            $"sits where a player entering through the {exit.direction} door arrives{(exit.direction == Direction.Up ? " or falls" : "")}",
                    });

                    continue;
                }

                if (threats.Count == 0) { continue; }
                Report(spawn, exit, zone, threats, EntryThreatKind.Trigger, issues);
                Report(spawn, exit, zone, threats, EntryThreatKind.Heading, issues);
            }

            if (!AimsPongers(spawn)) { return; }

            Vector3? suggestion = null;
            var searched = false;
            for (var i = firstIssue; i < issues.Count; i++)
            {
                if (issues[i].kind != IssueKind.EntryHeading) { continue; }
                if (!searched) { suggestion = SafestStart(spawn, exits, toggles); searched = true; }
                issues[i].suggestedStart = suggestion;
            }
        }

        /// <summary>
        /// Writes a start onto every variant, champions included, that rolls a ponger. Records nothing for undo.
        /// </summary>
        public static void ApplyStart(MonsterSpawnPoint spawn, Vector3 start)
        {
            foreach (var info in spawn.spawns)
            {
                var steers = IsPonger(info.prefab) ||
                             (info.championVariants != null && System.Linq.Enumerable.Any(info.championVariants, c => c != null && IsPonger(c.prefab)));
                if (steers) { info.startingDirection = start; }
            }
        }

        /// <summary>
        /// The diagonal start that sends none of this point's pongers at a door, preferring the one turned
        /// furthest from its nearest door. Null when every diagonal reaches one.
        /// </summary>
        public static Vector3? SafestStart(MonsterSpawnPoint spawn, RoomTransitionTrigger[] exits, ExitObjectToggle[] toggles)
        {
            var threats = new List<(Enemy prefab, EntryThreat threat)>();
            Vector3? best = null;
            var bestClearance = -1f;

            foreach (var candidate in EntryThreat.RandomDiagonals)
            {
                threats.Clear();
                spawn.DescribeEntryThreats(threats, candidate);

                var hits = false;
                var clearance = float.PositiveInfinity;

                foreach (var exit in exits)
                {
                    if (!CoexistsWith(spawn, exit, toggles)) { continue; }

                    var zone = EntryZone(exit);
                    foreach (var (_, threat) in threats)
                    {
                        if (threat.kind != EntryThreatKind.Heading) { continue; }
                        if (HeadingCounts(threat, zone)) { hits = true; break; }
                        clearance = Mathf.Min(clearance, Vector2.Angle(threat.direction, zone.center - threat.origin));
                    }

                    if (hits) { break; }
                }

                if (!hits && clearance > bestClearance)
                {
                    bestClearance = clearance;
                    best = candidate;
                }
            }

            return best;
        }

        /// <summary>Whether this point can roll a ponger.</summary>
        public static bool AimsPongers(MonsterSpawnPoint spawn)
        {
            if (spawn.spawns == null) { return false; }
            foreach (var info in spawn.spawns)
            {
                if (IsPonger(info.prefab)) { return true; }
                if (info.championVariants == null) { continue; }
                foreach (var champion in info.championVariants)
                {
                    if (champion != null && IsPonger(champion.prefab)) { return true; }
                }
            }

            return false;
        }

        public static bool IsPonger(Enemy prefab)
        {
            return prefab && (prefab.GetComponentInChildren<PongerBehavior>(true) || prefab.GetComponentInChildren<NewPongerBehavior>(true));
        }

        private static bool HeadingCounts(EntryThreat threat, Rect zone)
        {
            return DistanceTo(zone, threat.origin) < k_HeadingRange && Reaches(threat, zone, out _);
        }

        /// <summary>False when the spawn sits on the "exit absent" side of that exit's own toggle.</summary>
        public static bool CoexistsWith(MonsterSpawnPoint spawn, RoomTransitionTrigger exit, ExitObjectToggle[] toggles)
        {
            foreach (var toggle in toggles)
            {
                if (!toggle.exitNotMatch || !spawn.transform.IsChildOf(toggle.exitNotMatch.transform)) { continue; }

                var requirement = toggle.exitRequirements;
                if (requirement.direction == exit.direction && requirement.localGridPosition == exit.localGridPosition)
                {
                    return false;
                }
            }

            return true;
        }

        private static float DistanceTo(Rect zone, Vector2 point)
        {
            var dx = Mathf.Max(zone.xMin - point.x, 0f, point.x - zone.xMax);
            var dy = Mathf.Max(zone.yMin - point.y, 0f, point.y - zone.yMax);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        public static Rect EntryZone(Vector2 arrival)
        {
            var size = new Vector2(k_EntryZoneSize, k_EntryZoneSize);
            return new Rect(arrival - size / 2f, size);
        }

        /// <summary>
        /// The square around where the player arrives, extended down to the floor below for an Up door.
        /// </summary>
        public static Rect EntryZone(RoomTransitionTrigger exit)
        {
            var zone = EntryZone((Vector2)exit.exitPoint);
            if (exit.direction != Direction.Up) { return zone; }

            var previousStart = Physics2D.queriesStartInColliders;
            Physics2D.queriesStartInColliders = false;
            try
            {
                var hit = Physics2D.Raycast(exit.exitPoint, Vector2.down, k_FallSearch, SpawnSnapping.k_TerrainMask);
                var floor = hit.collider ? hit.point.y : zone.yMin;
                return Rect.MinMaxRect(zone.xMin, Mathf.Min(floor, zone.yMin), zone.xMax, zone.yMax);
            }
            finally
            {
                Physics2D.queriesStartInColliders = previousStart;
            }
        }

        /// <summary>How far below an Up door to look for the floor.</summary>
        private const float k_FallSearch = 200f;

        /// <summary>
        /// Whether any monster this point can roll, champions included, carries a component that damages the
        /// player on contact.
        /// </summary>
        public static bool HurtsOnContact(MonsterSpawnPoint spawn)
        {
            if (spawn.spawns == null) { return false; }
            foreach (var info in spawn.spawns)
            {
                if (HurtsOnContact(info.prefab)) { return true; }
                if (info.championVariants == null) { continue; }
                foreach (var champion in info.championVariants)
                {
                    if (champion != null && HurtsOnContact(champion.prefab)) { return true; }
                }
            }

            return false;
        }

        private static bool HurtsOnContact(Enemy prefab)
        {
            return prefab &&
                   (prefab.GetComponentInChildren<DamageCreatureTrigger>(true) ||
                    prefab.GetComponentInChildren<SimpleDamageTriggerRect>(true) ||
                    prefab.GetComponentInChildren<SimpleDamageTriggerCircle>(true) ||
                    prefab.GetComponentInChildren<LatchOnPlayer>(true));
        }

        /// <summary>Where the spawned monster's collider will be, or its pivot when it has none to measure.</summary>
        public static Rect Body(MonsterSpawnPoint spawn)
        {
            var triggered = spawn as MonsterSpawnPointTriggered;
            var origin = triggered != null && triggered.spawnPoint ? triggered.spawnPoint : spawn.transform;
            var e = SpawnProbe.Rotate(SpawnProbe.ExtentsFor(spawn), origin.rotation);
            if (!e.valid) { e = ColliderExtents.Point; }

            var pivot = (Vector2)origin.position;
            return Rect.MinMaxRect(pivot.x + e.left, pivot.y + e.bottom, pivot.x + e.right, pivot.y + e.top);
        }

        /// <summary>Adds at most one issue per door and kind, naming the nearest offender.</summary>
        private static void Report(MonsterSpawnPoint spawn, RoomTransitionTrigger exit, Rect zone,
            List<(Enemy prefab, EntryThreat threat)> threats, EntryThreatKind kind, List<SpawnIssue> issues)
        {
            Enemy worst = null;
            var nearest = float.PositiveInfinity;

            foreach (var (prefab, threat) in threats)
            {
                if (threat.kind != kind) { continue; }
                if (kind == EntryThreatKind.Heading && !HeadingCounts(threat, zone)) { continue; }
                if (Reaches(threat, zone, out var distance) && distance < nearest)
                {
                    nearest = distance;
                    worst = prefab;
                }
            }

            if (worst == null) { return; }

            issues.Add(new SpawnIssue
            {
                kind = kind == EntryThreatKind.Trigger ? IssueKind.EntryTrigger : IssueKind.EntryHeading,
                target = spawn.gameObject,
                prefabName = System.IO.Path.GetFileNameWithoutExtension(
                    UnityEditor.PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(spawn.gameObject)),
                monster = worst.name,
                message =
                    $"{worst.name}{(kind == EntryThreatKind.Trigger ? " would be set off by a player entering through the " : " can start out heading at the ")}{exit.direction} door, {nearest:0.0} units away",
            });
        }

        /// <summary>Clips the threat at the first blocking collider, then tests what is left against the zone.</summary>
        public static bool Reaches(EntryThreat threat, Rect zone, out float distance)
        {
            var reach = threat.reach;
            if (threat.blockingMask != 0)
            {
                var hit = Physics2D.Raycast(threat.origin, threat.direction, reach, threat.blockingMask);
                if (hit.collider) { reach = hit.distance; }
            }

            return SegmentEnters(threat.origin, threat.direction, reach, zone, out distance);
        }

        /// <summary>
        /// Slab test: whether origin + t * direction, for t in [0, reach], touches the rectangle, and the first t
        /// at which it does. A line that starts inside is at distance zero.
        /// </summary>
        public static bool SegmentEnters(Vector2 origin, Vector2 direction, float reach, Rect zone, out float distance)
        {
            var tMin = 0f;
            var tMax = reach;
            distance = float.PositiveInfinity;

            for (var axis = 0; axis < 2; axis++)
            {
                var o = origin[axis];
                var d = direction[axis];
                var min = zone.min[axis];
                var max = zone.max[axis];

                if (Mathf.Approximately(d, 0f))
                {
                    if (o < min || o > max) { return false; }
                    continue;
                }

                var t1 = (min - o) / d;
                var t2 = (max - o) / d;
                if (t1 > t2) { (t1, t2) = (t2, t1); }

                tMin = Mathf.Max(tMin, t1);
                tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax) { return false; }
            }

            distance = tMin;
            return true;
        }
    }
}
