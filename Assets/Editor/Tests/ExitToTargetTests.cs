using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// Unit tests for TryFindExitToTarget - the decision half of FindAndWireExitToTarget, separate from the
/// wiring so it can be asked questions directly. It reads the grid, consumes no random and writes nothing.
///
/// The cases that matter: required exits compared by position rather than reference, so a room with two
/// required exits can match; unusedOnly honoured on every path; and a door that already exists reported
/// rather than wired again. Each has a test here.
///
/// The standing scenario: room A at (5,5), target (6,5) immediately to its right.
/// </summary>
[TestFixture]
public class ExitToTargetTests
{
    private static readonly Int2D Target = new Int2D(6, 5);

    private static TraversalCapabilities Caps() => new TraversalCapabilities
    {
        damageTypes = DamageType.Generic,
        baseJumpHeight = Constants.startingMaxJumpHeight,
        jumps = 1,
        environmentalResistance = EnvironmentalEffect.None,
        lastGainedAffordance = new TraversalRequirements(),
    };

    private static ExitLimitations Limit(int localX, int localY, Direction direction) =>
        new ExitLimitations { localGridPosition = new Int2D(localX, localY), direction = direction };

    private static RoomInfo Info(string name, int width = 1, int height = 1,
        IEnumerable<ExitLimitations> possible = null, IEnumerable<ExitLimitations> required = null) =>
        new RoomInfo
        {
            sceneName = name,
            size = new Int2D(width, height),
            possibleExits = possible?.ToList() ?? new List<ExitLimitations>(),
            requiredExits = required?.ToList() ?? new List<ExitLimitations>(),
        };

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

    /// <summary>Room A at (5,5), able to leave through its right wall.</summary>
    private static RoomAbstract StartRoom(IEnumerable<ExitLimitations> possible = null,
        IEnumerable<ExitLimitations> required = null) =>
        new RoomAbstract(Info("Start", possible: possible ?? new[] { Limit(0, 0, Direction.Right) },
            required: required), new Int2D(5, 5));

    /// <summary>Room B at (6,5), able to be entered through its left wall.</summary>
    private static RoomAbstract Destination(IEnumerable<ExitLimitations> possible = null) =>
        new RoomAbstract(Info("Destination", possible: possible ?? new[] { Limit(0, 0, Direction.Left) }),
            Target);

    private static void AddDoor(RoomAbstract room, int localX, int localY, Direction direction)
    {
        var local = new Int2D(localX, localY);
        room.exits.Add(new ExitAbstract(room.GetGridPosition(local), local, direction));
    }

    private static List<RoomAbstract> Permitted(params RoomAbstract[] rooms) => rooms.ToList();

    /// <summary>
    /// permittedRooms is what the path builder is allowed to join onto. A door whose target cell holds a
    /// room outside that list is skipped, so any scenario with a destination has to name it.
    /// </summary>
    private static bool Find(RoomLayout layout, RoomAbstract start,
        out LayoutPathingExtensions.ExitToTarget found, bool useLastAffordance = false,
        List<RoomAbstract> permittedRooms = null) =>
        start.TryFindExitToTarget(layout.grid, Target, Caps(), useLastAffordance, permittedRooms, out found);

    // ---- finding the door ------------------------------------------------------------------------

    [Test]
    public void EmptyTargetCell_ReturnsTheDoorWithNoDestination()
    {
        var start = StartRoom();
        var layout = LayoutWith(start);

        Assert.IsTrue(Find(layout, start, out var found));
        Assert.AreEqual(Direction.Right, found.exit.direction);
        Assert.AreEqual(Target, found.target);
        Assert.IsNull(found.destination, "nothing is there yet");
        Assert.IsNull(found.entrance, "and so there is no far side to match");
    }

    [Test]
    public void OccupiedTargetCell_ReturnsBothSidesOfTheDoorway()
    {
        var start = StartRoom();
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        Assert.IsTrue(Find(layout, start, out var found, permittedRooms: Permitted(destination)));
        Assert.AreEqual(Direction.Right, found.exit.direction);
        Assert.AreSame(destination, found.destination);
        Assert.AreEqual(Direction.Left, found.entrance.direction);
    }

    [Test]
    public void NoDoorFacingTheTarget_IsNotFound()
    {
        var start = StartRoom(possible: new[] { Limit(0, 0, Direction.Up), Limit(0, 0, Direction.Down) });
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        Assert.IsFalse(Find(layout, start, out var found, permittedRooms: Permitted(destination)));
        Assert.IsNull(found);
    }

    /// <summary>
    /// A connection needs both halves. A destination with no authored door facing back would leave the far
    /// side unwired, so the search reports nothing rather than half a doorway.
    /// </summary>
    [Test]
    public void DestinationWithNoDoorFacingBack_IsNotFound()
    {
        var start = StartRoom();
        var sealedRoom = Destination(possible: new[] { Limit(0, 0, Direction.Up) });
        var layout = LayoutWith(start, sealedRoom);

        Assert.IsFalse(Find(layout, start, out _, permittedRooms: Permitted(sealedRoom)));
    }

    /// <summary>
    /// permittedRooms is the gate on joining an existing room: the path builder passes the rooms it is
    /// allowed to connect to, and a door onto anything else is not one it may use.
    /// </summary>
    [Test]
    public void DestinationOutsideThePermittedRooms_IsNotFound()
    {
        var start = StartRoom();
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        Assert.IsFalse(Find(layout, start, out _, permittedRooms: Permitted()));
        Assert.IsTrue(Find(layout, start, out _, permittedRooms: Permitted(destination)),
            "the same door is usable once the destination is permitted");
    }

    /// <summary>
    /// A tall destination has a candidate door on every row and only the one level with the incoming door
    /// is in the right place.
    /// </summary>
    [Test]
    public void TallDestination_MatchesTheDoorOnTheArrivingRow()
    {
        var start = StartRoom();
        //2 tall at (6,6) covers y 5..6, so local (0,0) is the cell at (6,5) - level with A
        var tall = new RoomAbstract(Info("Tall", 1, 2,
            possible: new[] { Limit(0, 1, Direction.Left), Limit(0, 0, Direction.Left) }), new Int2D(6, 6));
        var layout = LayoutWith(start, tall);

        Assert.IsTrue(Find(layout, start, out var found, permittedRooms: Permitted(tall)));
        Assert.AreEqual(new Int2D(0, 0), found.entrance.localGridPosition);
    }

    // ---- required exits --------------------------------------------------------------------------

    /// <summary>
    /// The regression for the reference-equality bug. requiredExits and possibleExits hold separate
    /// instances of the same door, so matching them with List.Contains was false for every exit and no room
    /// with two required exits could ever produce one.
    /// </summary>
    [Test]
    public void TwoRequiredExits_MatchesThemByPositionAndDirectionNotByInstance()
    {
        var possible = new[] { Limit(0, 0, Direction.Left), Limit(0, 0, Direction.Right) };
        //separate instances describing the same two doors, as deserialised room data holds them
        var required = new[] { Limit(0, 0, Direction.Left), Limit(0, 0, Direction.Right) };
        var start = StartRoom(possible, required);
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        Assert.IsTrue(Find(layout, start, out var found, permittedRooms: Permitted(destination)),
            "the right-hand door is a required exit, described by a different object");
        Assert.AreEqual(Direction.Right, found.exit.direction);
    }

    /// <summary>
    /// With exactly two required exits the path must travel through them, so an optional door pointing the
    /// same way is not an acceptable substitute.
    /// </summary>
    [Test]
    public void TwoRequiredExits_WillNotUseAnOptionalDoorInstead()
    {
        var possible = new[]
        {
            Limit(0, 0, Direction.Up), Limit(0, 0, Direction.Down), Limit(0, 0, Direction.Right),
        };
        var required = new[] { Limit(0, 0, Direction.Up), Limit(0, 0, Direction.Down) };
        var start = StartRoom(possible, required);
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        Assert.IsFalse(Find(layout, start, out _, permittedRooms: Permitted(destination)),
            "the only door facing the target is optional, and this room owes its two required exits");
    }

    /// <summary>
    /// The restriction is specific to exactly two. One required exit leaves the room free to use any door.
    /// </summary>
    [Test]
    public void OneRequiredExit_DoesNotRestrictWhichDoorIsUsed()
    {
        var possible = new[] { Limit(0, 0, Direction.Up), Limit(0, 0, Direction.Right) };
        var start = StartRoom(possible, new[] { Limit(0, 0, Direction.Up) });
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        Assert.IsTrue(Find(layout, start, out var found, permittedRooms: Permitted(destination)));
        Assert.AreEqual(Direction.Right, found.exit.direction);
    }

    // ---- already-wired doors ---------------------------------------------------------------------

    /// <summary>
    /// A room with every door already placed still reports the one facing the target, so a fully wired
    /// tunnel can report the door it already has.
    /// </summary>
    [Test]
    public void RoomWithEveryDoorAlreadyPlaced_StillReportsTheOneFacingTheTarget()
    {
        var possible = new[] { Limit(0, 0, Direction.Left), Limit(0, 0, Direction.Right) };
        var start = StartRoom(possible, possible);
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        AddDoor(start, 0, 0, Direction.Left);
        AddDoor(start, 0, 0, Direction.Right);
        AddDoor(destination, 0, 0, Direction.Left);

        Assert.IsTrue(Find(layout, start, out var found, permittedRooms: Permitted(destination)),
            "the answer is the same whether or not it is wired");
        Assert.AreEqual(Direction.Right, found.exit.direction);
        Assert.AreSame(destination, found.destination);
    }

    /// <summary>
    /// Asking for the last gained affordance means the door has to be a new one - an already-placed door
    /// cannot be made to carry a lock it was not built with.
    /// </summary>
    [Test]
    public void UseLastAffordance_WillNotReuseAnAlreadyPlacedDoor()
    {
        var possible = new[] { Limit(0, 0, Direction.Left), Limit(0, 0, Direction.Right) };
        var start = StartRoom(possible);
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        AddDoor(start, 0, 0, Direction.Left);
        AddDoor(start, 0, 0, Direction.Right);

        Assert.IsFalse(Find(layout, start, out _, useLastAffordance: true,
            permittedRooms: Permitted(destination)));
        Assert.IsTrue(Find(layout, start, out _, permittedRooms: Permitted(destination)),
            "the same doors are fine when no lock is demanded");
    }

    // ---- it only looks ---------------------------------------------------------------------------

    /// <summary>
    /// The point of the split: discovery writes nothing. Wiring is WireExitToTarget's job, and it is the
    /// only half that touches the random stream.
    /// </summary>
    [Test]
    public void FindingADoorDoesNotWireIt()
    {
        var start = StartRoom();
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        Assert.IsTrue(Find(layout, start, out _, permittedRooms: Permitted(destination)));

        Assert.IsEmpty(start.exits, "no door was added to the near side");
        Assert.IsEmpty(destination.exits, "nor to the far side");
    }

    [Test]
    public void RepeatedSearchesGiveTheSameAnswer()
    {
        var start = StartRoom();
        var destination = Destination();
        var layout = LayoutWith(start, destination);

        Assert.IsTrue(Find(layout, start, out var first, permittedRooms: Permitted(destination)));
        Assert.IsTrue(Find(layout, start, out var second, permittedRooms: Permitted(destination)));

        Assert.AreEqual(first.exit.direction, second.exit.direction);
        Assert.AreEqual(first.target, second.target);
        Assert.AreSame(first.destination, second.destination);
    }
}
