using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// Expected monsters in a room and the budget it is measured against. A room is counted with every exit
    /// present and in its heavier corruption half.
    /// </summary>
    public static class SpawnBudget
    {
        public const string AllExitsPresent = "AllExitsPresent";

        public static float ExpectedMonsters(CorpusRoom room)
        {
            PhaseTotals(room, out var always, out var early, out var late);
            return always + Mathf.Max(early, late);
        }

        /// <summary>Expected monsters shared by both halves, and in each half, with every exit present.</summary>
        public static void PhaseTotals(CorpusRoom room, out float always, out float early, out float late)
        {
            always = 0f;
            early = 0f;
            late = 0f;

            foreach (var spawn in room.spawns)
            {
                if (!string.IsNullOrEmpty(spawn.probeConfiguration) && spawn.probeConfiguration != AllExitsPresent)
                {
                    continue;
                }

                if (FleshLumps.IsLump(spawn)) { continue; }

                switch (Corruption.Parse(spawn.corruptionPhase))
                {
                    case CorruptionPhase.Early: early += spawn.effectiveProbability; break;
                    case CorruptionPhase.Late: late += spawn.effectiveProbability; break;
                    default: always += spawn.effectiveProbability; break;
                }
            }
        }

        /// <summary>
        /// Expected monsters in the open room, counted as the corpus counts: every exit present and the heavier
        /// corruption half.
        /// </summary>
        public static float ExpectedMonsters(Room room)
        {
            var toggles = room.GetComponentsInChildren<ExitObjectToggle>(true);
            float always = 0f, early = 0f, late = 0f;

            foreach (var spawn in room.GetComponentsInChildren<MonsterSpawnPoint>(true))
            {
                if (toggles.Any(t => t.exitNotMatch && spawn.transform.IsChildOf(t.exitNotMatch.transform))) { continue; }
                if (FleshLumps.IsLump(spawn)) { continue; }

                var probability = SpawnSceneContext.EffectiveProbability(spawn, room);
                switch (CorruptionPhaseOf(spawn, room))
                {
                    case CorruptionPhase.Early: early += probability; break;
                    case CorruptionPhase.Late: late += probability; break;
                    default: always += probability; break;
                }
            }

            return always + Mathf.Max(early, late);
        }

        /// <summary>Which half of a corruption toggle holds the spawn, if any.</summary>
        private static CorruptionPhase CorruptionPhaseOf(MonsterSpawnPoint spawn, Room room)
        {
            for (var t = spawn.transform.parent; t != null && t != room.transform; t = t.parent)
            {
                var corruption = t.GetComponent<ToggleBasedOnCorruption>();
                if (!corruption) { continue; }

                var half = spawn.transform;
                while (half.parent != t) { half = half.parent; }

                if (half.gameObject == corruption.underCorruption) { return CorruptionPhase.Early; }
                if (half.gameObject == corruption.overCorruption) { return CorruptionPhase.Late; }
            }

            return CorruptionPhase.Always;
        }

        /// <summary>Each environment's N, usual range and per-phase N, and the fitted size exponent.</summary>
        public static List<DigestBudget> Baselines(CorpusFile corpus, out float exponent)
        {
            var measured = corpus.rooms
                .Select(r => (room: r, expected: ExpectedMonsters(r)))
                .Where(r => r.expected > 0f)
                .ToList();

            var k = FitExponent(measured.Select(r => (r.room.environmentType, Cells(r.room), r.expected)));
            exponent = k;
            var lumpRates = LumpsPerCell(corpus);

            return measured
                .GroupBy(r => r.room.environmentType)
                .OrderByDescending(g => g.Count())
                .Select(g =>
                {
                    var rates = g.Select(r => r.expected / Budget(1f, Cells(r.room), k)).OrderBy(v => v).ToList();
                    return new DigestBudget
                    {
                        environmentType = g.Key,
                        rooms = rates.Count,
                        n = SpawnCorpusDigest.Percentile(rates, 0.5f),
                        low = SpawnCorpusDigest.Percentile(rates, Low),
                        high = SpawnCorpusDigest.Percentile(rates, High),
                        nEarly = PhaseN(g.Select(r => r.room), k, CorruptionPhase.Early),
                        nLate = PhaseN(g.Select(r => r.room), k, CorruptionPhase.Late),
                        lumpsPerCell = lumpRates.TryGetValue(g.Key, out var lumps) ? lumps : 0f,
                    };
                })
                .ToList();
        }

        /// <summary>
        /// The median of one half plus what both halves share, per 1x1-equivalent, over the rooms that fill that
        /// half.
        /// </summary>
        private static float PhaseN(IEnumerable<CorpusRoom> rooms, float exponent, CorruptionPhase phase)
        {
            var rates = new List<float>();
            foreach (var room in rooms)
            {
                PhaseTotals(room, out var always, out var early, out var late);
                var half = phase == CorruptionPhase.Early ? early : late;
                if (half <= 0f) { continue; }
                rates.Add((always + half) / Budget(1f, Cells(room), exponent));
            }

            rates.Sort();
            return SpawnCorpusDigest.Percentile(rates, 0.5f);
        }

        /// <summary>Each environment's median flesh lumps per room cell, over its rooms with lumps, every exit present.</summary>
        private static Dictionary<string, float> LumpsPerCell(CorpusFile corpus)
        {
            return corpus.rooms
                .Select(r => (room: r, lumps: r.spawns.Count(s => FleshLumps.IsLump(s) &&
                    (string.IsNullOrEmpty(s.probeConfiguration) || s.probeConfiguration == AllExitsPresent))))
                .Where(r => r.lumps > 0)
                .GroupBy(r => r.room.environmentType)
                .ToDictionary(g => g.Key, g =>
                {
                    var rates = g.Select(r => (float)r.lumps / Cells(r.room)).OrderBy(v => v).ToList();
                    return SpawnCorpusDigest.Percentile(rates, 0.5f);
                });
        }

        /// <summary>
        /// How each environment arranges the inside of a corruption half: loose, or grouped with some number of
        /// branches. A half is grouped if any of its spawns sits in a SpawnOneChild inside it.
        /// </summary>
        public static List<DigestHalfShape> HalfShapes(CorpusFile corpus)
        {
            var halves = new Dictionary<(string env, string phase, string key), int>();

            foreach (var room in corpus.rooms)
            {
                foreach (var spawn in room.spawns)
                {
                    if (!string.IsNullOrEmpty(spawn.probeConfiguration) && spawn.probeConfiguration != AllExitsPresent) { continue; }

                    var ti = spawn.containers.FindIndex(c => c.type == "ToggleBasedOnCorruption");
                    if (ti < 0) { continue; }

                    var toggle = spawn.containers[ti];
                    if (toggle.branchName != Corruption.EarlyName && toggle.branchName != Corruption.LateName) { continue; }

                    var key = (room.environmentType, toggle.branchName,
                        $"{room.sceneName}|{PathTo(spawn.hierarchyPath, toggle.name)}");
                    var gi = spawn.containers.FindIndex(0, ti, c => c.type == "SpawnOneChild");
                    var branches = gi >= 0 ? spawn.containers[gi].branchCount : 0;

                    halves.TryGetValue(key, out var seen);
                    halves[key] = Mathf.Max(seen, branches);
                }
            }

            return halves
                .GroupBy(h => (h.Key.env, h.Key.phase))
                .Select(g =>
                {
                    var shape = new DigestHalfShape { environmentType = g.Key.env, phase = g.Key.phase };
                    foreach (var half in g)
                    {
                        if (half.Value <= 0) { shape.loose++; continue; }
                        shape.grouped.TryGetValue(half.Value, out var count);
                        shape.grouped[half.Value] = count + 1;
                    }

                    return shape;
                })
                .ToList();
        }

        /// <summary>The hierarchy path down to the named ancestor.</summary>
        private static string PathTo(string hierarchyPath, string ancestor)
        {
            if (string.IsNullOrEmpty(hierarchyPath)) { return ancestor; }

            var segments = hierarchyPath.Split('/');
            for (var i = segments.Length - 2; i >= 0; i--)
            {
                if (segments[i] == ancestor) { return string.Join("/", segments, 0, i + 1); }
            }

            return ancestor;
        }

        public const float Low = 0.10f;
        public const float High = 0.90f;

        /// <summary>The room's size in grid cells.</summary>
        public static int Cells(CorpusRoom room)
        {
            return Mathf.Max(1, room.sizeX * room.sizeY);
        }

        /// <summary>The budget for a room of this many cells: n x cells^exponent.</summary>
        public static float Budget(float n, int cells, float exponent)
        {
            return n * Mathf.Pow(cells, exponent);
        }

        /// <summary>
        /// Least-squares slope of log(expected monsters) against log(cells), pooled across environments with a
        /// separate intercept for each. 1 when every room is one size.
        /// </summary>
        public static float FitExponent(IEnumerable<(string environment, int cells, float expected)> rooms)
        {
            double numerator = 0, denominator = 0;

            foreach (var group in rooms.Where(r => r.expected > 0f).GroupBy(r => r.environment))
            {
                var points = group.Select(r => (x: System.Math.Log(r.cells), y: System.Math.Log(r.expected))).ToList();
                var meanX = points.Average(p => p.x);
                var meanY = points.Average(p => p.y);

                foreach (var p in points)
                {
                    numerator += (p.x - meanX) * (p.y - meanY);
                    denominator += (p.x - meanX) * (p.x - meanX);
                }
            }

            return denominator > 0 ? (float)(numerator / denominator) : 1f;
        }
    }
}
