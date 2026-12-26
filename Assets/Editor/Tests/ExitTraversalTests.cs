using System.Linq;
using NUnit.Framework;

/// <summary>
/// Unit tests for walking through a single door: the third layer a layout validator rests on. Built from
/// two-room synthetic layouts so each failure reason can be provoked on its own.
/// </summary>
[TestFixture]
public class ExitTraversalTests
{
    private static TraversalCapabilities Caps(EnvironmentalEffect resistance = EnvironmentalEffect.None,
        bool phaseThroughWalls = false)
    {
        return new TraversalCapabilities
        {
            damageTypes = DamageType.Generic,
            baseJumpHeight = Constants.startingMaxJumpHeight,
            jumps = 1,
            environmentalResistance = resistance,
            canPhaseThroughWalls = phaseThroughWalls,
            lastGainedAffordance = new TraversalRequirements(),
        };
    }

    private static RoomInfo Info(string name, int width = 1, int height = 1) =>
        new RoomInfo { sceneName = name, size = new Int2D(width, height) };

    /// <summary>
    /// Two rooms side by side, A at (5,5) and B at (6,5), joined by a door in A's right wall. The door
    /// back from B is added unless <paramref name="reciprocal"/> says otherwise.
    /// </summary>
    private static RoomLayout TwoRooms(out RoomAbstract a, out RoomAbstract b,
        TraversalRequirements doorRequirements = null, EnvironmentalEffect bEffect = EnvironmentalEffect.None,
        bool reciprocal = true, RoomInfo aInfo = null)
    {
        var layout = new RoomLayout();
        layout.Initialize(RoomLayout.standardWidth, RoomLayout.standardHeight, 0, 0);

        a = new RoomAbstract(aInfo ?? Info("A"), new Int2D(5, 5));
        b = new RoomAbstract(Info("B"), new Int2D(6, 5)) { environmentalEffect = bEffect };
        layout.Add(a, 0);
        layout.Add(b, 0);

        /* The door out of A's right-hand wall. gridPosition is the room's TOP-left cell, so for a taller
         * A the top row is the one level with B - local y = height - 1. */
        var doorLocal = new Int2D(a.width - 1, a.height - 1);
        a.exits.Add(new ExitAbstract(a.GetGridPosition(doorLocal), doorLocal, Direction.Right,
            doorRequirements));

        if (reciprocal)
        {
            b.exits.Add(new ExitAbstract(b.GetGridPosition(Int2D.zero), Int2D.zero, Direction.Left, null));
        }

        return layout;
    }

    private static ExitAbstract OnlyExitOf(RoomAbstract room) => room.exits.Single();

    // ---- the happy path --------------------------------------------------------------------------

    [Test]
    public void TryTraverseExit_OpenDoor_ArrivesInTheRoomBeyond()
    {
        var layout = TwoRooms(out var a, out var b);

        var result = a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(), out var next,
            out var entryLocal);

        Assert.AreEqual(ExitTraversal.Traversable, result);
        Assert.AreSame(b, next);
        Assert.AreEqual(Int2D.zero, entryLocal, "arrives in B's only cell");
    }

    // ---- each refusal reason ---------------------------------------------------------------------

    [Test]
    public void TryTraverseExit_UnmetExitRequirements_IsRefused()
    {
        var layout = TwoRooms(out var a, out _,
            doorRequirements: new TraversalRequirements { requiresPhaseThroughWalls = true });

        Assert.AreEqual(ExitTraversal.RequirementsUnmet,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(), out _, out _));

        Assert.AreEqual(ExitTraversal.Traversable,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(phaseThroughWalls: true), out _, out _));
    }

    [Test]
    public void TryTraverseExit_HazardousRoomBeyond_IsRefusedWithoutResistance()
    {
        var layout = TwoRooms(out var a, out _, bEffect: EnvironmentalEffect.Heat);

        Assert.AreEqual(ExitTraversal.RoomNotSurvivable,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(), out _, out _));

        Assert.AreEqual(ExitTraversal.Traversable,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(EnvironmentalEffect.Heat), out _, out _));
    }

    [Test]
    public void TryTraverseExit_NothingBeyond_IsRefused()
    {
        var layout = new RoomLayout();
        layout.Initialize(RoomLayout.standardWidth, RoomLayout.standardHeight, 0, 0);
        var a = new RoomAbstract(Info("A"), new Int2D(5, 5));
        layout.Add(a, 0);
        a.exits.Add(new ExitAbstract(a.GetGridPosition(Int2D.zero), Int2D.zero, Direction.Right, null));

        Assert.AreEqual(ExitTraversal.NoRoomBeyond,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(), out _, out _));
    }

    /// <summary>
    /// Doors are two-sided. A room beyond with no door facing back is a generation fault, and treating it
    /// as passable would have a validator claim a route through a wall.
    /// </summary>
    [Test]
    public void TryTraverseExit_NoDoorBack_IsRefused()
    {
        var layout = TwoRooms(out var a, out _, reciprocal: false);

        Assert.AreEqual(ExitTraversal.NoReciprocalExit,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(), out _, out _));
    }

    /// <summary>
    /// The case worth having this layer for: the door is fine and the room beyond is fine, but the player
    /// is on the wrong side of a gate inside their own room and cannot reach the door at all.
    /// </summary>
    [Test]
    public void TryTraverseExit_DoorBehindATraversalPath_IsUnreachableFromTheFarSide()
    {
        var split = Info("Split", width: 1, height: 2);
        split.traversalPaths.Add(new TraversalPath
        {
            from = new TraversalPathPoint { minGridPosition = Int2D.zero, maxGridPosition = Int2D.zero },
            to = new TraversalPathPoint
            {
                minGridPosition = new Int2D(0, 1),
                maxGridPosition = new Int2D(0, 1),
            },
            reciprocal = true,
            limitations = new TraversalLimitations(),
        });

        var layout = TwoRooms(out var a, out var b, aInfo: split);
        a.traversalPathRequirements.Add(new TraversalRequirements { requiresPhaseThroughWalls = true });

        //the door is in A's top cell; standing in the bottom cell means crossing the gate to reach it
        Assert.AreEqual(ExitTraversal.DoorUnreachable,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(), out _, out _));

        Assert.AreEqual(ExitTraversal.Traversable,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(phaseThroughWalls: true),
                out var next, out _),
            "with the ability to cross the gate, the same door is usable");
        Assert.AreSame(b, next);

        Assert.AreEqual(ExitTraversal.Traversable,
            a.TryTraverseExit(layout.grid, new Int2D(0, 1), OnlyExitOf(a), Caps(), out _, out _),
            "standing in the same cell as the door needs no crossing at all");
    }

    /// <summary>
    /// A jump requirement gates *reaching* a door from inside its own room. It does not stop the player
    /// arriving through it from outside - you can always drop in.
    ///
    /// Modelling every requirement symmetrically severs the graph: measured over six seeds it dropped
    /// collectable items from 7/7 to 1/7 and made the starting room unescapable, because generation routes
    /// paths through these doors in both directions by design.
    /// </summary>
    [Test]
    public void TryTraverseExit_AJumpRequirementGovernsLeavingNotEntering()
    {
        var layout = TwoRooms(out var a, out var b,
            doorRequirements: new TraversalRequirements { minEffectiveJumpHeight = 100f });

        Assert.AreEqual(ExitTraversal.RequirementsUnmet,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(), out _, out _),
            "leaving A: cannot jump up to A's own door");

        Assert.AreEqual(ExitTraversal.Traversable,
            b.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(b), Caps(), out var intoA, out _),
            "arriving from B: dropping in through the same door costs nothing");
        Assert.AreSame(a, intoA);
    }

    /// <summary>
    /// The three ability requirements are different: they are authored as an obstacle just inside the
    /// doorway, separating that door from the rest of its room. Without the ability the player steps
    /// through into a pocket and can only turn back, so the move gains nothing.
    /// </summary>
    [TestCase(nameof(TraversalRequirements.requiresGroundedSmallGaps))]
    [TestCase(nameof(TraversalRequirements.requiresShotIgnoresTerrain))]
    [TestCase(nameof(TraversalRequirements.requiresPhaseThroughWalls))]
    public void TryTraverseExit_AnAbilityBarrierBeyondTheDoorMakesItAPocket(string requirement)
    {
        var doorRequirements = new TraversalRequirements();
        switch (requirement)
        {
            case nameof(TraversalRequirements.requiresGroundedSmallGaps):
                doorRequirements.requiresGroundedSmallGaps = true;
                break;
            case nameof(TraversalRequirements.requiresShotIgnoresTerrain):
                doorRequirements.requiresShotIgnoresTerrain = true;
                break;
            default:
                doorRequirements.requiresPhaseThroughWalls = true;
                break;
        }

        var layout = TwoRooms(out var a, out var b, doorRequirements: doorRequirements);

        Assert.AreEqual(ExitTraversal.BlockedBeyondDoor,
            b.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(b), Caps(), out _, out _),
            $"{requirement} sits just inside A, so arriving from B reaches only the doorway");
    }

    /// <summary>
    /// With the ability in hand the same door is an ordinary connection in both directions.
    /// </summary>
    [Test]
    public void TryTraverseExit_AbilityBarrier_OpensOnceTheAbilityIsHeld()
    {
        var layout = TwoRooms(out var a, out var b,
            doorRequirements: new TraversalRequirements { requiresPhaseThroughWalls = true });
        var caps = Caps(phaseThroughWalls: true);

        Assert.AreEqual(ExitTraversal.Traversable,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), caps, out var intoB, out _));
        Assert.AreSame(b, intoB);

        Assert.AreEqual(ExitTraversal.Traversable,
            b.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(b), caps, out var intoA, out _));
        Assert.AreSame(a, intoA);
    }

    /// <summary>
    /// With no gate on either side the connection is plainly two-way. Guards against the pocket check
    /// being applied where no gate exists.
    /// </summary>
    [Test]
    public void TryTraverseExit_UngatedDoors_WorkInBothDirections()
    {
        var layout = TwoRooms(out var a, out var b);

        Assert.AreEqual(ExitTraversal.Traversable,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(), out _, out _));
        Assert.AreEqual(ExitTraversal.Traversable,
            b.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(b), Caps(), out _, out _));
    }

    /// <summary>
    /// The refusal order matters for diagnostics: an unreachable door is reported as such even when the
    /// exit's requirements would also have failed, because that is the more specific cause.
    /// </summary>
    [Test]
    public void TryTraverseExit_UnreachableDoorIsReportedBeforeUnmetRequirements()
    {
        var split = Info("Split", width: 1, height: 2);
        split.traversalPaths.Add(new TraversalPath
        {
            from = new TraversalPathPoint { minGridPosition = Int2D.zero, maxGridPosition = Int2D.zero },
            to = new TraversalPathPoint
            {
                minGridPosition = new Int2D(0, 1),
                maxGridPosition = new Int2D(0, 1),
            },
            reciprocal = true,
            limitations = new TraversalLimitations(),
        });

        var layout = TwoRooms(out var a, out _, aInfo: split,
            doorRequirements: new TraversalRequirements { requiresPhaseThroughWalls = true });
        a.traversalPathRequirements.Add(new TraversalRequirements { requiresPhaseThroughWalls = true });

        Assert.AreEqual(ExitTraversal.DoorUnreachable,
            a.TryTraverseExit(layout.grid, Int2D.zero, OnlyExitOf(a), Caps(), out _, out _));
    }
}
