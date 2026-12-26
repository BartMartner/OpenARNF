using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// Unit tests for GateHasSomewhereToGo - the question AddRoomsToPath asks before it starts placing rooms,
/// when the path it was handed has to carry a lock.
///
/// Placement settles how far apart the branch and special rooms are, the gate is drawn afterwards, and the
/// route is computed after that, so a gate can be demanded for geometry that cannot hold one. The loop used
/// to discover that only on arriving at the end room, by which point the answer was a dead path. This is the
/// same question asked while it is still free to answer.
///
/// The standing scenario mirrors ExitToTargetTests: start at (5,5), one cell of path at (6,5).
/// </summary>
[TestFixture]
public class GatePlacementTests
{
    private static readonly Int2D Target = new Int2D(6, 5);

    /// <summary>The gate under test: a jump the player has just been given, and nothing else.</summary>
    private static TraversalCapabilities Caps() => new TraversalCapabilities
    {
        damageTypes = DamageType.Generic,
        baseJumpHeight = Constants.startingMaxJumpHeight,
        jumps = 1,
        environmentalResistance = EnvironmentalEffect.None,
        lastGainedAffordance = new TraversalRequirements
        {
            minEffectiveJumpHeight = 8f,
            maxEffectiveJumpHeight = 12f,
        },
    };

    /// <summary>A door that demands a jump inside the gate's band, so it can express the gate.</summary>
    private static ExitLimitations GatedDoor(Direction direction) =>
        new ExitLimitations
        {
            localGridPosition = new Int2D(0, 0),
            direction = direction,
            toExit = new TraversalLimitations
            {
                supportedDamageTypes = ~(DamageType)0,
                requiredJumpHeight = 10f,
            },
        };

    /// <summary>A door anyone can walk through, so it cannot express the gate.</summary>
    private static ExitLimitations PlainDoor(Direction direction) =>
        new ExitLimitations
        {
            localGridPosition = new Int2D(0, 0),
            direction = direction,
            toExit = new TraversalLimitations { supportedDamageTypes = ~(DamageType)0 },
        };

    private static RoomAbstract Room(string name, Int2D position, params ExitLimitations[] possible) =>
        new RoomAbstract(
            new RoomInfo
            {
                sceneName = name,
                size = new Int2D(1, 1),
                possibleExits = possible.ToList(),
                requiredExits = new List<ExitLimitations>(),
            }, position);

    private static RoomLayout LayoutWith(params RoomAbstract[] rooms)
    {
        var layout = new RoomLayout();
        layout.Initialize(RoomLayout.standardWidth, RoomLayout.standardHeight, 0, 0);
        foreach (var room in rooms)
        {
            layout.Add(room, 0);
        }

        return layout;
    }

    private static List<Int2D> PathTo(params Int2D[] points) => points.ToList();

    // ---- a slot for a room is always enough ------------------------------------------------------

    /// <summary>
    /// The ordinary case: somewhere on the path there is empty space, so a room can be placed there and a
    /// room can carry any gate the catalogue has. Nothing needs pre-empting.
    /// </summary>
    [Test]
    public void EmptyCellOnThePath_LeavesRoomForTheGate()
    {
        var start = Room("Start", new Int2D(5, 5), PlainDoor(Direction.Right));
        var layout = LayoutWith(start);

        Assert.IsTrue(start.GateHasSomewhereToGo(layout, PathTo(Target), Caps(), null));
    }

    // ---- a full path leaves only the door --------------------------------------------------------

    /// <summary>
    /// Every cell built, and the door out of the start room already demands the jump. The placement loop's
    /// first choice works, so there is nothing to report.
    /// </summary>
    [Test]
    public void FullPath_ExitCarriesTheGate_HasSomewhereToGo()
    {
        var start = Room("Start", new Int2D(5, 5), GatedDoor(Direction.Right));
        var destination = Room("End", Target, PlainDoor(Direction.Left));
        var layout = LayoutWith(start, destination);

        Assert.IsTrue(start.GateHasSomewhereToGo(layout, PathTo(Target), Caps(),
            new List<RoomAbstract> { destination }));
    }

    /// <summary>
    /// The way out cannot express the gate but the way back in can, which is where the loop puts the lock
    /// instead. Still placeable.
    /// </summary>
    [Test]
    public void FullPath_EntranceCarriesTheGate_HasSomewhereToGo()
    {
        var start = Room("Start", new Int2D(5, 5), PlainDoor(Direction.Right));
        var destination = Room("End", Target, GatedDoor(Direction.Left));
        var layout = LayoutWith(start, destination);

        Assert.IsTrue(start.GateHasSomewhereToGo(layout, PathTo(Target), Caps(),
            new List<RoomAbstract> { destination }));
    }

    /// <summary>
    /// The failure this check exists for. The branch room and its destination are already touching, so the
    /// path is one node long and fully built, and neither side of the single door between them demands the
    /// jump. There is nowhere for the gate to go, and the placement loop would find that out only after
    /// wiring the two rooms together.
    /// </summary>
    [Test]
    public void FullPath_NeitherSideCarriesTheGate_HasNowhereToGo()
    {
        var start = Room("Start", new Int2D(5, 5), PlainDoor(Direction.Right));
        var destination = Room("End", Target, PlainDoor(Direction.Left));
        var layout = LayoutWith(start, destination);

        Assert.IsFalse(start.GateHasSomewhereToGo(layout, PathTo(Target), Caps(),
            new List<RoomAbstract> { destination }));
    }

    /// <summary>
    /// No door faces the target at all. That is a different failure with its own message - the check must
    /// not claim it as a gate problem, or the diagnostics start pointing at the wrong thing.
    /// </summary>
    [Test]
    public void FullPath_NoUsableDoorAtAll_IsNotReportedAsAGateProblem()
    {
        var start = Room("Start", new Int2D(5, 5), PlainDoor(Direction.Up));
        var destination = Room("End", Target, PlainDoor(Direction.Left));
        var layout = LayoutWith(start, destination);

        Assert.IsTrue(start.GateHasSomewhereToGo(layout, PathTo(Target), Caps(),
            new List<RoomAbstract> { destination }));
    }

    /// <summary>
    /// A longer path that happens to be fully built - the six cases in the golden set that threaded through
    /// existing rooms rather than arriving already adjacent. The rule is the same: no empty cell, so the
    /// door is the only candidate.
    /// </summary>
    [Test]
    public void LongerFullyBuiltPath_StillDependsOnTheDoor()
    {
        var start = Room("Start", new Int2D(5, 5), PlainDoor(Direction.Right));
        var middle = Room("Middle", Target, PlainDoor(Direction.Left));
        var far = Room("Far", new Int2D(7, 5), PlainDoor(Direction.Left));
        var layout = LayoutWith(start, middle, far);

        Assert.IsFalse(start.GateHasSomewhereToGo(layout, PathTo(Target, new Int2D(7, 5)), Caps(),
            new List<RoomAbstract> { middle, far }));
    }
}
