using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// The questions AddRoomsToPath asks a room about its doors, each of which is a pure function of the room
/// (and, for IsConnectedTo, a read-only grid). They sit under nearly every decision the path builder makes
/// and none of them had coverage.
///
/// The coordinate conventions they compose are the ones RoomAbstractPositionTests pins down: gridPosition
/// is the room's TOP-left cell, local (0, 0) is its BOTTOM-left.
/// </summary>
[TestFixture]
public class RoomAbstractDoorTests
{
    private static ExitLimitations Limit(int localX, int localY, Direction direction) =>
        new ExitLimitations { localGridPosition = new Int2D(localX, localY), direction = direction };

    private static RoomInfo Info(string name, int width, int height, params ExitLimitations[] possibleExits) =>
        new RoomInfo
        {
            sceneName = name,
            size = new Int2D(width, height),
            possibleExits = new List<ExitLimitations>(possibleExits),
        };

    private static RoomAbstract Room(int x, int y, int width = 1, int height = 1,
        params ExitLimitations[] possibleExits) =>
        new RoomAbstract(Info($"Room{x}_{y}", width, height, possibleExits), new Int2D(x, y));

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

    /// <summary>A door on the room's own side, placed at the global cell its local position maps to.</summary>
    private static ExitAbstract Door(RoomAbstract room, int localX, int localY, Direction direction)
    {
        var local = new Int2D(localX, localY);
        return new ExitAbstract(room.GetGridPosition(local), local, direction);
    }

    // ---- GetExitTarget ---------------------------------------------------------------------------

    [TestCase(Direction.Up, 5, 6)]
    [TestCase(Direction.Right, 6, 5)]
    [TestCase(Direction.Down, 5, 4)]
    [TestCase(Direction.Left, 4, 5)]
    public void GetExitTarget_SingleSpaceRoom_StepsOneCellInTheExitDirection(Direction direction,
        int expectedX, int expectedY)
    {
        var room = Room(5, 5);

        var target = room.GetExitTarget(Limit(0, 0, direction));

        Assert.AreEqual(new Int2D(expectedX, expectedY), target);
    }

    /// <summary>
    /// The local-to-global flip happens before the step, so a door low in a tall room targets a low cell -
    /// not one measured down from gridPosition.
    /// </summary>
    [Test]
    public void GetExitTarget_TallRoom_ResolvesLocalYBeforeStepping()
    {
        //3 tall at (10,20), so it covers y 18..20 and local (0,0) is the cell at (10,18)
        var room = Room(10, 20, 2, 3);

        Assert.AreEqual(new Int2D(10, 17), room.GetExitTarget(Limit(0, 0, Direction.Down)),
            "bottom row steps down out of the room");
        Assert.AreEqual(new Int2D(11, 21), room.GetExitTarget(Limit(1, 2, Direction.Up)),
            "top row steps up out of the room");
        Assert.AreEqual(new Int2D(9, 19), room.GetExitTarget(Limit(0, 1, Direction.Left)),
            "middle row steps left out of the room");
    }

    /// <summary>
    /// GetExitTarget is arithmetic, not a validity check - it will happily name a cell the room itself
    /// covers. Callers are the ones that decide whether the target is usable, which is why every one of
    /// them looks the target up in the grid afterwards.
    /// </summary>
    [Test]
    public void GetExitTarget_InteriorExit_ReturnsACellInsideTheSameRoom()
    {
        var room = Room(0, 2, 3, 3);

        var target = room.GetExitTarget(Limit(1, 1, Direction.Up));

        Assert.AreEqual(new Int2D(1, 2), target);
        Assert.IsTrue(room.ContainsGridPosition(target), "still inside the room, and not reported as a problem");
    }

    [Test]
    public void GetExitTarget_NegativeGridPosition_StepsTheSameWay()
    {
        var room = Room(-4, -6, 1, 2);

        Assert.AreEqual(new Int2D(-4, -8), room.GetExitTarget(Limit(0, 0, Direction.Down)));
        Assert.AreEqual(new Int2D(-4, -5), room.GetExitTarget(Limit(0, 1, Direction.Up)));
    }

    // ---- GetExpectedCapabilitiesIndex ------------------------------------------------------------

    [Test]
    public void GetExpectedCapabilitiesIndex_NoSpecialCases_ReturnsTheRoomsIndex()
    {
        var room = Room(3, 3, 2, 2);
        room.expectedCapabilitiesIndex = 4;

        Assert.AreEqual(4, room.GetExpectedCapabilitiesIndex(new Int2D(0, 0)));
        Assert.AreEqual(4, room.GetExpectedCapabilitiesIndex(new Int2D(1, 1)));
    }

    [Test]
    public void GetExpectedCapabilitiesIndex_SpecialCaseForTheSpace_OverridesTheRoomsIndex()
    {
        var room = Room(3, 3, 2, 2);
        room.expectedCapabilitiesIndex = 4;
        room.specialExpectedCapabilities = new Dictionary<Int2D, int> { { new Int2D(1, 0), 7 } };

        Assert.AreEqual(7, room.GetExpectedCapabilitiesIndex(new Int2D(1, 0)));
        Assert.AreEqual(4, room.GetExpectedCapabilitiesIndex(new Int2D(0, 0)), "other spaces are unaffected");
    }

    /// <summary>
    /// The dictionary is keyed by LOCAL position. A room away from the origin has global coordinates that
    /// look nothing like its local ones, so handing this a global position quietly returns the room default
    /// rather than the special value - worth pinning, because the two are the same only at gridPosition
    /// (0, 0) of a one-tall room.
    /// </summary>
    [Test]
    public void GetExpectedCapabilitiesIndex_IsKeyedByLocalNotGlobalPosition()
    {
        var room = Room(20, 15, 2, 2);
        room.expectedCapabilitiesIndex = 1;
        room.specialExpectedCapabilities = new Dictionary<Int2D, int> { { new Int2D(0, 0), 9 } };

        var globalOfLocalZero = room.GetGridPosition(new Int2D(0, 0));

        Assert.AreEqual(9, room.GetExpectedCapabilitiesIndex(new Int2D(0, 0)));
        Assert.AreEqual(1, room.GetExpectedCapabilitiesIndex(globalOfLocalZero),
            "the same space named globally misses the dictionary");
    }

    // ---- GetReciprocalExit -----------------------------------------------------------------------

    /// <summary>
    /// Asked of the destination room, given the door leading into it: which of my authored exits faces back
    /// through that doorway? This is what AddRoomsToPath uses to wire the far side of a connection.
    /// </summary>
    [Test]
    public void GetReciprocalExit_FindsTheAuthoredExitFacingBack()
    {
        var a = Room(5, 5);
        var b = Room(6, 5, 1, 1, Limit(0, 0, Direction.Left));

        var reciprocal = b.GetReciprocalExit(Door(a, 0, 0, Direction.Right));

        Assert.IsNotNull(reciprocal);
        Assert.AreEqual(Direction.Left, reciprocal.direction);
        Assert.AreEqual(new Int2D(0, 0), reciprocal.localGridPosition);
    }

    [Test]
    public void GetReciprocalExit_WrongDirection_ReturnsNull()
    {
        var a = Room(5, 5);
        var b = Room(6, 5, 1, 1, Limit(0, 0, Direction.Up));

        Assert.IsNull(b.GetReciprocalExit(Door(a, 0, 0, Direction.Right)));
    }

    /// <summary>
    /// A tall destination has a candidate exit on every row, and only the one level with the incoming door
    /// counts. Picking by direction alone would wire a door through a wall.
    /// </summary>
    [Test]
    public void GetReciprocalExit_TallDestination_PicksTheRowTheDoorArrivesAt()
    {
        var a = Room(5, 5);
        //2 tall at (6,6): covers y 5..6, so local (0,0) is the cell at (6,5) - level with A
        var b = Room(6, 6, 1, 2, Limit(0, 1, Direction.Left), Limit(0, 0, Direction.Left));

        var reciprocal = b.GetReciprocalExit(Door(a, 0, 0, Direction.Right));

        Assert.IsNotNull(reciprocal);
        Assert.AreEqual(new Int2D(0, 0), reciprocal.localGridPosition, "the bottom row is the one at y = 5");
    }

    [Test]
    public void GetReciprocalExit_DoorLeadsSomewhereElse_ReturnsNull()
    {
        var a = Room(5, 5);
        var b = Room(9, 9, 1, 1, Limit(0, 0, Direction.Left));

        Assert.IsNull(b.GetReciprocalExit(Door(a, 0, 0, Direction.Right)),
            "A's door targets {6,5}, which B does not cover");
    }

    // ---- IsConnectedTo ---------------------------------------------------------------------------

    [Test]
    public void IsConnectedTo_DoorOntoTheOtherRoom_IsTrue()
    {
        var a = Room(5, 5);
        var b = Room(6, 5);
        var layout = LayoutWith(a, b);
        a.exits.Add(Door(a, 0, 0, Direction.Right));

        Assert.IsTrue(a.IsConnectedTo(layout.grid, b));
    }

    [Test]
    public void IsConnectedTo_NoDoors_IsFalse()
    {
        var a = Room(5, 5);
        var b = Room(6, 5);
        var layout = LayoutWith(a, b);

        Assert.IsFalse(a.IsConnectedTo(layout.grid, b));
    }

    [Test]
    public void IsConnectedTo_DoorOntoEmptySpace_IsFalse()
    {
        var a = Room(5, 5);
        var b = Room(9, 9);
        var layout = LayoutWith(a, b);
        a.exits.Add(Door(a, 0, 0, Direction.Right));

        Assert.IsFalse(a.IsConnectedTo(layout.grid, b), "the door leads to an empty cell, not to B");
    }

    /// <summary>
    /// It reads only the receiver's own doors, so it is directional: a one-sided connection is visible from
    /// the room holding the door and invisible from the other side. Every caller in the path builder asks
    /// from the side it just wired, which is why this goes unnoticed.
    /// </summary>
    [Test]
    public void IsConnectedTo_OneSidedDoor_IsOnlyVisibleFromTheRoomHoldingIt()
    {
        var a = Room(5, 5);
        var b = Room(6, 5);
        var layout = LayoutWith(a, b);
        a.exits.Add(Door(a, 0, 0, Direction.Right));

        Assert.IsTrue(a.IsConnectedTo(layout.grid, b));
        Assert.IsFalse(b.IsConnectedTo(layout.grid, a), "B has no door of its own");
    }

    [Test]
    public void IsConnectedTo_DoorPointingOffTheGrid_IsFalseRatherThanThrowing()
    {
        var a = Room(0, 5);
        var b = Room(1, 5);
        var layout = LayoutWith(a, b);
        a.exits.Add(Door(a, 0, 0, Direction.Left));

        Assert.IsFalse(a.IsConnectedTo(layout.grid, b));
    }
}
