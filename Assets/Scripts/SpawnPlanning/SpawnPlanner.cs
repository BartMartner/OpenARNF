using System.Collections.Generic;
using UnityEngine;

/// <summary>A spawn point the planner may place.</summary>
public class SpawnCandidate
{
    /// <summary>Identifies the spawn point to the caller. The editor uses the prefab's asset path.</summary>
    public string id;

    /// <summary>Relative likelihood of being picked.</summary>
    public float weight;

    /// <summary>Monsters it produces on average once placed: 1 - its own spawnNothingChance.</summary>
    public float expectedMonsters;
}

public struct PlannedSpawn
{
    public SpawnCandidate candidate;
    public Vector2 position;
    public Quaternion rotation;

    /// <summary>Zero leaves the prefab's own start; otherwise the direction every ponger variant takes.</summary>
    public Vector3 startingDirection;
}

/// <summary>The room as the planner sees it: candidate points, and placement with all its checks.</summary>
public interface IPlacementSpace
{
    /// <summary>Points worth trying, such as open cell centres.</summary>
    IReadOnlyList<Vector2> CandidatePoints { get; }

    /// <summary>
    /// Settles the candidate at or near the point and reports where it ended up. False when the result fails a
    /// placement check or lands where something already stands.
    /// </summary>
    bool TryPlace(SpawnCandidate candidate, Vector2 point, IReadOnlyList<PlannedSpawn> planned, out PlannedSpawn placed);
}

public class SpawnPlanRequest
{
    public List<SpawnCandidate> candidates = new List<SpawnCandidate>();

    /// <summary>Expected monsters to add.</summary>
    public float target;

    public int seed;

    /// <summary>Placement tries before giving up on reaching the target.</summary>
    public int maxAttempts = 400;
}

/// <summary>
/// Picks weighted candidates and places them at random points until the expected monsters are as close to
/// the target as whole spawns allow. Seeded with its own System.Random.
/// </summary>
public static class SpawnPlanner
{
    public static List<PlannedSpawn> Plan(SpawnPlanRequest request, IPlacementSpace space)
    {
        var planned = new List<PlannedSpawn>();
        var points = space.CandidatePoints;
        if (points.Count == 0 || request.candidates.Count == 0 || request.target <= 0f) { return planned; }

        var random = new System.Random(request.seed);
        var total = 0f;
        var open = new List<SpawnCandidate>(request.candidates);

        for (var attempt = 0; attempt < request.maxAttempts && total < request.target; attempt++)
        {
            open.RemoveAll(c => Overshoots(total, c.expectedMonsters, request.target));

            var candidate = Pick(open, random);
            if (candidate == null) { break; }

            var point = points[random.Next(points.Count)];
            if (!space.TryPlace(candidate, point, planned, out var placed)) { continue; }

            planned.Add(placed);
            total += candidate.expectedMonsters;
        }

        return planned;
    }

    private static bool Overshoots(float total, float adding, float target)
    {
        return total + adding - target > target - total;
    }

    public static SpawnCandidate Pick(List<SpawnCandidate> candidates, System.Random random)
    {
        var sum = 0f;
        foreach (var c in candidates) { sum += Mathf.Max(0f, c.weight); }
        if (sum <= 0f) { return null; }

        var roll = (float)random.NextDouble() * sum;
        foreach (var c in candidates)
        {
            roll -= Mathf.Max(0f, c.weight);
            if (roll < 0f) { return c; }
        }

        return candidates[candidates.Count - 1];
    }
}

/// <summary>
/// Chooses how to arrange a container's spawns, loose or a group with some number of branches, in
/// proportion to measured counts.
/// </summary>
public static class SpawnShapes
{
    /// <param name="loose">How many measured containers were loose.</param>
    /// <param name="grouped">Branch count -> how many measured containers were grouped that way.</param>
    /// <returns>The number of branches to build, or 0 for loose.</returns>
    public static int PickBranches(int loose, IDictionary<int, int> grouped, System.Random random)
    {
        var total = Mathf.Max(0, loose);
        var keys = new List<int>();
        if (grouped != null)
        {
            foreach (var pair in grouped)
            {
                if (pair.Key < 1 || pair.Value <= 0) { continue; }
                total += pair.Value;
                keys.Add(pair.Key);
            }
        }

        if (total == 0) { return 0; }

        keys.Sort();

        var roll = random.Next(total);
        if (roll < loose) { return 0; }
        roll -= loose;

        foreach (var key in keys)
        {
            roll -= grouped[key];
            if (roll < 0) { return key; }
        }

        return keys[keys.Count - 1];
    }
}
