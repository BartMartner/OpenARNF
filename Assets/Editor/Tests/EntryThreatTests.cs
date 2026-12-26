using System.Collections.Generic;
using System.Linq;
using MegaBeast.Editor.SpawnCorpus;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Tests for the entry-threat descriptions and the geometry that judges them against a door.
/// </summary>
[TestFixture]
public class EntryThreatTests
{
    private readonly List<GameObject> _created = new List<GameObject>();

    [TearDown]
    public void TearDown()
    {
        foreach (var go in _created) { Object.DestroyImmediate(go); }
        _created.Clear();
    }

    private T Make<T>() where T : Component
    {
        var go = new GameObject(typeof(T).Name);
        _created.Add(go);
        return go.AddComponent<T>();
    }

    private static List<EntryThreat> Describe(IEntryThreat describer, Quaternion rotation, Vector3 startingDirection = default)
    {
        var threats = new List<EntryThreat>();
        describer.DescribeEntryThreats(new EntryThreatContext(Vector2.zero, rotation, startingDirection), threats);
        return threats;
    }

    private static readonly Rect k_Zone = new Rect(10, -2, 4, 4);

    [Test]
    public void ALineReachingTheZoneReportsWhereItEnters()
    {
        Assert.IsTrue(EntryThreatCheck.SegmentEnters(Vector2.zero, Vector2.right, 100, k_Zone, out var distance));
        Assert.AreEqual(10f, distance, 1e-4f);
    }

    [Test]
    public void ALineThatStopsShortOrPointsAwayMisses()
    {
        Assert.IsFalse(EntryThreatCheck.SegmentEnters(Vector2.zero, Vector2.right, 9.9f, k_Zone, out _));
        Assert.IsFalse(EntryThreatCheck.SegmentEnters(Vector2.zero, Vector2.left, 100, k_Zone, out _));
        Assert.IsFalse(EntryThreatCheck.SegmentEnters(Vector2.zero, Vector2.up, 100, k_Zone, out _));
    }

    [Test]
    public void ALineStartingInsideTheZoneIsAtDistanceZero()
    {
        Assert.IsTrue(EntryThreatCheck.SegmentEnters(new Vector2(11, 0), Vector2.down, 1, k_Zone, out var distance));
        Assert.AreEqual(0f, distance);
    }

    [Test]
    public void ARandomPongerReportsEveryStartItCanPick()
    {
        var ponger = Make<PongerBehavior>();
        ponger.randomStartingDirection = true;

        var headings = Describe(ponger, Quaternion.identity).Select(t => t.direction).ToList();

        Assert.AreEqual(4, headings.Count, "judged on the worst start, so all four diagonals are candidates");
        Assert.IsTrue(headings.Any(d => d.x < 0 && d.y < 0));
    }

    [Test]
    public void TheSpawnPointsStartingDirectionReplacesARandomStart()
    {
        var ponger = Make<NewPongerBehavior>();
        ponger.randomStartingDirection = true;

        var headings = Describe(ponger, Quaternion.identity, new Vector3(-1, 1, 0));

        Assert.AreEqual(1, headings.Count);
        Assert.AreEqual(new Vector2(-1, 1).normalized, headings[0].direction);
    }

    [Test]
    public void AnUnflippingAdvancedPacerSetsOffRightwardWhicheverWayItFaces()
    {
        var pacer = Make<AdvancedPacer>();
        pacer.flipFacing = false;

        var heading = Describe(pacer, Quaternion.Euler(0, 180, 0)).Single().direction;

        Assert.Greater(heading.x, 0.99f);
    }

    [Test]
    public void AFacingPacerSetsOffTheWayItFaces()
    {
        var heading = Describe(Make<Pacer>(), Quaternion.Euler(0, 180, 0)).Single().direction;

        Assert.Less(heading.x, -0.99f);
    }

    [Test]
    public void TheDroppersOwnTargetDoesNotShieldTheDoor()
    {
        var dropper = Make<Dropper>();
        dropper.dropLayerMask = LayerMask.GetMask("Default", "Player");

        var ray = Describe(dropper, Quaternion.identity).Single();

        Assert.AreEqual(EntryThreatKind.Trigger, ray.kind);
        Assert.AreEqual(LayerMask.GetMask("Default"), ray.blockingMask);
    }
}
