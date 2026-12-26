using System.Collections.Generic;
using NUnit.Framework;

[TestFixture]
public class RoomSingleOptionToggleAuditTests
{
    private static RoomExitToggleAudit.SceneAuthoring Scene(GatedAbility presents)
    {
        var scene = new RoomExitToggleAudit.SceneAuthoring();
        scene.traversalToggles.Add(new RoomExitToggleAudit.TraversalToggle
        {
            component = nameof(VersatileTraversalToggle), direction = Direction.Left,
            localGridPosition = new Int2D(0, 0), presents = presents,
        });
        return scene;
    }

    private static List<ExitLimitations> Door(bool supportsSmallGap, bool supportsPhase)
    {
        return new List<ExitLimitations>
        {
            new ExitLimitations
            {
                direction = Direction.Left, localGridPosition = new Int2D(0, 0),
                toExit = new TraversalLimitations
                {
                    supportsGroundedSmallGaps = supportsSmallGap, supportsPhaseThroughWalls = supportsPhase,
                },
            },
        };
    }

    [Test]
    public void OnlyTogglesWithExactlyOneBranchAreReported()
    {
        Assert.IsFalse(RoomSingleOptionToggleAudit.HasSingleOption(GatedAbility.None));
        Assert.IsTrue(RoomSingleOptionToggleAudit.HasSingleOption(GatedAbility.ShotIgnoresTerrain));
        Assert.IsFalse(RoomSingleOptionToggleAudit.HasSingleOption(
            GatedAbility.GroundedSmallGaps | GatedAbility.PhaseThroughWalls));
    }

    [Test]
    public void ASingleOptionToggleNamesWhatTheDoorCouldAlsoCarry()
    {
        var scenes = new Dictionary<string, RoomExitToggleAudit.SceneAuthoring>
        {
            { "Single", Scene(GatedAbility.GroundedSmallGaps) },
            { "Full", Scene(GatedAbility.GroundedSmallGaps | GatedAbility.PhaseThroughWalls) },
        };
        var doors = new Dictionary<string, List<ExitLimitations>>
        {
            { "Single", Door(true, true) },
            { "Full", Door(true, true) },
        };

        var found = RoomSingleOptionToggleAudit.Find(scenes, doors);

        Assert.AreEqual(1, found.Count);
        Assert.AreEqual("Single", found[0].sceneName);
        Assert.AreEqual(GatedAbility.PhaseThroughWalls, found[0].couldAlsoCarry);
    }
}
