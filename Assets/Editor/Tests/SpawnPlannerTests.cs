using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Tests for the runtime-ready planner, driven through a stand-in placement space so they need no scene.
/// </summary>
[TestFixture]
public class SpawnPlannerTests
{
    /// <summary>Accepts every try at the point it was given, unless told to refuse some ids.</summary>
    private class OpenSpace : IPlacementSpace
    {
        public readonly HashSet<string> refused = new HashSet<string>();
        public int tries;

        public IReadOnlyList<Vector2> CandidatePoints { get; } = new List<Vector2> { Vector2.zero, Vector2.one, new Vector2(2, 0) };

        public bool TryPlace(SpawnCandidate candidate, Vector2 point, IReadOnlyList<PlannedSpawn> planned, out PlannedSpawn placed)
        {
            tries++;
            placed = new PlannedSpawn { candidate = candidate, position = point, rotation = Quaternion.identity };
            return !refused.Contains(candidate.id);
        }
    }

    private static SpawnCandidate Candidate(string id, float expected, float weight = 1f)
    {
        return new SpawnCandidate { id = id, expectedMonsters = expected, weight = weight };
    }

    private static float Total(List<PlannedSpawn> plan) => plan.Sum(p => p.candidate.expectedMonsters);

    [Test]
    public void ItStopsAtTheCountNearestTheTarget()
    {
        var request = new SpawnPlanRequest { target = 3.4f, seed = 1, candidates = { Candidate("a", 1f) } };

        var plan = SpawnPlanner.Plan(request, new OpenSpace());

        Assert.AreEqual(3, plan.Count, "a fourth would overshoot by 0.6 to close a 0.4 gap");
    }

    [Test]
    public void AHeavyPickDoesNotEndThePlanWhileALighterOneStillFits()
    {
        var request = new SpawnPlanRequest
        {
            target = 1.5f, seed = 7,
            candidates = { Candidate("heavy", 4f, 100f), Candidate("light", 0.5f, 1f) },
        };

        var plan = SpawnPlanner.Plan(request, new OpenSpace());

        Assert.AreEqual(1.5f, Total(plan), 1e-4f);
        Assert.IsTrue(plan.All(p => p.candidate.id == "light"));
    }

    [Test]
    public void TheSameSeedGivesTheSamePlan()
    {
        SpawnPlanRequest Request() => new SpawnPlanRequest
        {
            target = 4f, seed = 42, candidates = { Candidate("a", 1f, 3f), Candidate("b", 1f, 1f) },
        };

        var first = SpawnPlanner.Plan(Request(), new OpenSpace()).Select(p => p.candidate.id + p.position).ToList();
        var second = SpawnPlanner.Plan(Request(), new OpenSpace()).Select(p => p.candidate.id + p.position).ToList();

        CollectionAssert.AreEqual(first, second);
    }

    [Test]
    public void ItNeverTouchesUnityEngineRandom()
    {
        // The game's own seeded generation reads UnityEngine.Random, so planning must leave its state alone.
        Random.InitState(1234);
        var before = Random.state;

        SpawnPlanner.Plan(new SpawnPlanRequest { target = 5f, seed = 3, candidates = { Candidate("a", 1f) } }, new OpenSpace());

        Assert.AreEqual(before, Random.state);
    }

    [Test]
    public void AShapeIsPickedInProportionToTheRooms()
    {
        var random = new System.Random(5);
        var picks = Enumerable.Range(0, 2000)
            .Select(_ => SpawnShapes.PickBranches(1, new Dictionary<int, int> { { 2, 3 } }, random))
            .ToList();

        Assert.IsTrue(picks.All(b => b == 0 || b == 2));
        Assert.AreEqual(0.25, picks.Count(b => b == 0) / 2000.0, 0.05, "one loose half in four measured");
    }

    [Test]
    public void NothingMeasuredMeansLoose()
    {
        Assert.AreEqual(0, SpawnShapes.PickBranches(0, new Dictionary<int, int>(), new System.Random(1)));
    }

    [Test]
    public void ARoomThatRefusesEverythingGivesUpRatherThanLooping()
    {
        var space = new OpenSpace();
        space.refused.Add("a");
        var request = new SpawnPlanRequest { target = 2f, seed = 1, maxAttempts = 50, candidates = { Candidate("a", 1f) } };

        var plan = SpawnPlanner.Plan(request, space);

        Assert.AreEqual(0, plan.Count);
        Assert.AreEqual(50, space.tries);
    }
}
