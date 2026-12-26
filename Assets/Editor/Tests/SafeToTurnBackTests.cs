using System.Linq;
using NUnit.Framework;

/// <summary>
/// Which doors the player can enter and immediately turn back out of, and which drop them somewhere they
/// cannot climb back from.
///
/// The answer is authored - <see cref="ExitLimitations.unsafeEntry"/> - so these tests come in two halves.
/// The first half checks the lookup: that <see cref="RoomTraversalExtensions.IsSafeToTurnBack"/> reads the
/// flag off the room data and nothing else. The second half checks the room data itself against doors the
/// author labelled by hand, which is the part that catches a flag going missing in an edit.
/// </summary>
[TestFixture]
public class SafeToTurnBackTests
{
    private static RoomInfo Load(string sceneName)
    {
        var catalog = RoomCatalog.Load(null);
        var info = catalog.Values
            .SelectMany(lists => lists.AllRoomInfos())
            .FirstOrDefault(r => r.sceneName == sceneName);

        Assert.IsNotNull(info, $"room data for {sceneName} not found");
        return info;
    }

    /// <summary>Builds the placed room and the one door under test, from the real room data.</summary>
    private static void Placed(string sceneName, int localX, int localY, Direction direction,
        out RoomAbstract room, out ExitAbstract door)
    {
        var info = Load(sceneName);
        room = new RoomAbstract(info, new Int2D(10, 10));

        var local = new Int2D(localX, localY);
        var limits = info.possibleExits.FirstOrDefault(
            e => e.localGridPosition == local && e.direction == direction);
        Assert.IsNotNull(limits, $"{sceneName} has no {direction} exit at {local}");

        door = new ExitAbstract(room.GetGridPosition(local), local, direction, limits.toExit == null
            ? null
            : new TraversalRequirements { minEffectiveJumpHeight = limits.toExit.requiredJumpHeight });
        room.exits.Add(door);
    }

    /// <summary>A one-room fixture with a single door, so the flag is the only thing that varies.</summary>
    private static void Synthetic(bool unsafeEntry, Direction direction,
        out RoomAbstract room, out ExitAbstract door)
    {
        var info = new RoomInfo { sceneName = "Synthetic", size = new Int2D(1, 1) };
        info.possibleExits.Add(new ExitLimitations
        {
            localGridPosition = Int2D.zero,
            direction = direction,
            unsafeEntry = unsafeEntry,
        });

        room = new RoomAbstract(info, new Int2D(4, 4));
        door = new ExitAbstract(room.GetGridPosition(Int2D.zero), Int2D.zero, direction);
        room.exits.Add(door);
    }

    // ---- the lookup ------------------------------------------------------------------------------

    [TestCase(Direction.Up)]
    [TestCase(Direction.Down)]
    [TestCase(Direction.Left)]
    [TestCase(Direction.Right)]
    public void TheFlagDecides_WhicheverWayTheDoorFaces(Direction direction)
    {
        Synthetic(false, direction, out var safeRoom, out var safeDoor);
        Assert.IsTrue(safeRoom.IsSafeToTurnBack(safeDoor));

        Synthetic(true, direction, out var trapRoom, out var trapDoor);
        Assert.IsFalse(trapRoom.IsSafeToTurnBack(trapDoor),
            "direction is no longer part of the answer - only the flag is");
    }

    /// <summary>
    /// Safe is the default, so anything the room data does not recognise gets the safe answer rather than
    /// silently becoming a trap.
    /// </summary>
    [Test]
    public void ADoorTheRoomDataDoesNotKnowAbout_IsTreatedAsSafe()
    {
        Synthetic(true, Direction.Up, out var room, out _);

        var unknown = new ExitAbstract(room.GetGridPosition(Int2D.zero), Int2D.zero, Direction.Down);

        Assert.IsNull(room.assignedRoomInfo.LimitationsFor(unknown));
        Assert.IsTrue(room.IsSafeToTurnBack(unknown));
    }

    /// <summary>The flag is matched per door, not per room: one trap does not condemn its neighbours.</summary>
    [Test]
    public void OnlyTheFlaggedDoorIsATrap()
    {
        var info = new RoomInfo { sceneName = "Synthetic", size = new Int2D(1, 2) };
        info.possibleExits.Add(new ExitLimitations
        {
            localGridPosition = new Int2D(0, 1), direction = Direction.Left, unsafeEntry = true,
        });
        info.possibleExits.Add(new ExitLimitations
        {
            localGridPosition = new Int2D(0, 0), direction = Direction.Left, unsafeEntry = false,
        });

        var room = new RoomAbstract(info, new Int2D(4, 4));
        var upper = new ExitAbstract(room.GetGridPosition(new Int2D(0, 1)), new Int2D(0, 1), Direction.Left);
        var lower = new ExitAbstract(room.GetGridPosition(Int2D.zero), Int2D.zero, Direction.Left);

        Assert.IsFalse(room.IsSafeToTurnBack(upper));
        Assert.IsTrue(room.IsSafeToTurnBack(lower));
    }

    // ---- the room data, against doors the author labelled by hand --------------------------------

    [TestCase("Cave1x1JumpRight", 0, 0, Direction.Right)]
    [TestCase("Cave1x1JumpDownRight", 0, 0, Direction.Down)]
    [TestCase("Cave1x1JumpDownRight", 0, 0, Direction.Right)]
    [TestCase("Cave1x1JumpDownLeft", 0, 0, Direction.Down)]
    [TestCase("Cave1x1JumpDownLeft", 0, 0, Direction.Left)]
    [TestCase("BuriedCity1x2VeryHighDownLeft01", 0, 0, Direction.Left)]
    [TestCase("BuriedCity1x2VeryHighDownLeft01", 0, 0, Direction.Down)]
    [TestCase("BuriedCity1x2VeryHighDownRight01", 0, 0, Direction.Right)]
    [TestCase("BuriedCity1x2VeryHighDownRight01", 0, 0, Direction.Down)]
    [TestCase("BuriedCity1x1WaterJumpVertical01", 0, 0, Direction.Up)]
    [TestCase("BuriedCity1x1WaterJumpVertical01", 0, 0, Direction.Down)]
    public void SafeDoors(string sceneName, int x, int y, Direction direction)
    {
        Placed(sceneName, x, y, direction, out var room, out var door);

        Assert.IsTrue(room.IsSafeToTurnBack(door),
            $"{sceneName} {direction} at ({x},{y}) should be safe to turn back out of");
    }

    [TestCase("Cave1x1JumpUp", 0, 0, Direction.Up)]
    [TestCase("Cave1x2VeryHighLeft01", 0, 1, Direction.Left)]
    [TestCase("Cave1x2VeryHighLeft02", 0, 1, Direction.Left)]
    [TestCase("Cave1x2VeryHighUp01", 0, 1, Direction.Up)]
    [TestCase("BuriedCity1x1JumpUp01", 0, 0, Direction.Up)]
    [TestCase("BuriedCity1x2VeryHighUp01", 0, 1, Direction.Up)]
    [TestCase("Factory1x1JumpUp01", 0, 0, Direction.Up)]
    [TestCase("Factory1x2VeryHighLeft02", 0, 1, Direction.Left)]
    [TestCase("Factory1x2VeryHighRight01", 0, 1, Direction.Right)]
    [TestCase("Factory1x2VeryHighRight02", 0, 1, Direction.Right)]
    public void DropInDoors(string sceneName, int x, int y, Direction direction)
    {
        Placed(sceneName, x, y, direction, out var room, out var door);

        Assert.IsFalse(room.IsSafeToTurnBack(door),
            $"{sceneName} {direction} at ({x},{y}) drops the player and should be flagged unsafeEntry");
    }
}
