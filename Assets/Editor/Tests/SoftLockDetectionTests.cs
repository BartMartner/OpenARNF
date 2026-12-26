using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// Proves the soft-lock detector can actually fire.
///
/// The 60-seed run reports zero soft locks, which is the right answer but leaves that assertion
/// unfalsifiable - a detector that never fires and a detector that cannot fire look identical from a green
/// suite. These build the trap by hand and check it is caught, and build the safe version of the same
/// shape and check it is not.
/// </summary>
[TestFixture]
public class SoftLockDetectionTests
{
    private static TraversalCapabilities Caps() => new TraversalCapabilities
    {
        damageTypes = DamageType.Generic,
        baseJumpHeight = Constants.startingMaxJumpHeight,
        jumps = 1,
        lastGainedAffordance = new TraversalRequirements(),
    };

    private static RoomInfo Info(string name,
        params (Int2D local, Direction direction, bool unsafeEntry)[] exits)
    {
        var info = new RoomInfo { sceneName = name, size = new Int2D(1, 1) };
        foreach (var (local, direction, unsafeEntry) in exits)
        {
            info.possibleExits.Add(new ExitLimitations
            {
                localGridPosition = local, direction = direction, unsafeEntry = unsafeEntry,
            });
        }

        return info;
    }

    private static ExitAbstract Door(RoomAbstract room, Direction direction, float requiredJump = 0f)
    {
        var door = new ExitAbstract(room.GetGridPosition(Int2D.zero), Int2D.zero, direction,
            new TraversalRequirements { minEffectiveJumpHeight = requiredJump });
        room.exits.Add(door);
        return door;
    }

    /// <summary>
    /// Start room, an item room beside it, and a room below reached by dropping through the floor, whose
    /// only way back demands a jump nobody has.
    ///
    /// <paramref name="unsafeEntry"/> is the whole experiment. The geometry is identical either way; what
    /// changes is whether the room data says the player falls away from the door on the way in. Flagged,
    /// they are stuck with a jump of 100 between them and the exit. Unflagged, they are standing in the
    /// doorway and can walk straight back out, and that 100 never applies.
    /// </summary>
    private static RoomLayout BuildLayout(bool unsafeEntry, out RoomAbstract pit)
    {
        const Direction pitDirection = Direction.Down;

        var layout = new RoomLayout();
        layout.Initialize(RoomLayout.standardWidth, RoomLayout.standardHeight, 0, 0);

        var back = pitDirection.Opposite();
        var pitPosition = new Int2D(5, 5) + pitDirection.ToInt2D();

        var start = new RoomAbstract(
            Info("Start", (Int2D.zero, pitDirection, false), (Int2D.zero, Direction.Right, false)),
            new Int2D(5, 5)) { isStartingRoom = true };
        var item = new RoomAbstract(Info("ItemRoom", (Int2D.zero, Direction.Left, false)), new Int2D(6, 5))
        {
            majorItem = MajorItem.DoubleJump,
        };
        pit = new RoomAbstract(Info("Pit", (Int2D.zero, back, unsafeEntry)), pitPosition);

        layout.Add(start, 0);
        layout.Add(item, 0);
        layout.Add(pit, 0);

        Door(start, pitDirection);
        Door(start, Direction.Right);
        Door(item, Direction.Left);

        //the only way out of the pit demands a jump far beyond anything in the game
        Door(pit, back, requiredJump: 100f);

        layout.itemOrder = new List<MajorItem> { MajorItem.DoubleJump };
        layout.traversalCapabilities = new List<TraversalCapabilities> { Caps(), Caps() };

        return layout;
    }

    /// <summary>
    /// The way back is flagged unsafeEntry, so the player drops in, cannot jump back out, and can no longer
    /// reach the item - a genuine soft lock.
    /// </summary>
    [Test]
    public void DroppingThroughADoorFlaggedUnsafeEntry_IsASoftLock()
    {
        var layout = BuildLayout(unsafeEntry: true, out var pit);

        var reachability = layout.Explore();

        Assert.IsTrue(reachability.IsReached(pit), "the player can get in - that is what makes it a trap");
        Assert.AreEqual(1, reachability.softLocks.Count,
            "expected exactly one soft lock: " + string.Join(" | ", reachability.softLocks));
        Assert.AreSame(pit, reachability.softLocks[0].room);
        Assert.AreEqual(Direction.Up, reachability.softLocks[0].enteredVia.direction);
    }

    /// <summary>
    /// The same room, the same 100 jump, the flag cleared. The player is standing in the doorway and can
    /// walk straight back out, so there is nothing to be caught.
    /// </summary>
    [Test]
    public void TheSameRoomWithoutTheFlag_IsNotASoftLock()
    {
        var layout = BuildLayout(unsafeEntry: false, out var pit);

        var reachability = layout.Explore();

        Assert.IsTrue(reachability.IsReached(pit));
        CollectionAssert.IsEmpty(reachability.softLocks,
            "an unflagged door can always be turned back out of");
    }

    /// <summary>
    /// And the trap really does block progress, rather than merely being noticed: the item beyond it stays
    /// collectable because the player never had to enter the pit.
    /// </summary>
    [Test]
    public void ASoftLockDoesNotStopTheRestOfTheLayoutBeingReachable()
    {
        var layout = BuildLayout(unsafeEntry: true, out _);

        var reachability = layout.Explore();

        Assert.AreEqual(1, reachability.finalCapabilityIndex, "the item is still collectable");
        CollectionAssert.IsEmpty(reachability.unreachableRooms);
    }

    /// <summary>
    /// The same pit with a second door, which another route reaches it by.
    ///
    /// Both ways of standing in the pit are reached, and only one of them is a trap: walk in through the
    /// side door and you are standing in it, drop through the floor and you are not. A search that lets a
    /// state borrow a doorway from whichever other state happens to share the room walks the dropped player
    /// out through a door that is 100 jump above their head. The one-door fixtures above cannot catch that,
    /// because there is no other doorway to borrow.
    /// </summary>
    private static RoomLayout BuildLayoutWithASecondWayIn(out RoomAbstract pit)
    {
        var layout = new RoomLayout();
        layout.Initialize(RoomLayout.standardWidth, RoomLayout.standardHeight, 0, 0);

        var start = new RoomAbstract(
            Info("Start", (Int2D.zero, Direction.Down, false), (Int2D.zero, Direction.Right, false)),
            new Int2D(5, 5)) { isStartingRoom = true };
        var item = new RoomAbstract(
            Info("ItemRoom", (Int2D.zero, Direction.Left, false), (Int2D.zero, Direction.Down, false)),
            new Int2D(6, 5)) { majorItem = MajorItem.DoubleJump };
        var side = new RoomAbstract(
            Info("Side", (Int2D.zero, Direction.Up, false), (Int2D.zero, Direction.Left, false)),
            new Int2D(6, 4));

        //the floor door drops the player; the side door leaves them standing in it
        pit = new RoomAbstract(
            Info("Pit", (Int2D.zero, Direction.Up, true), (Int2D.zero, Direction.Right, false)),
            new Int2D(5, 4));

        layout.Add(start, 0);
        layout.Add(item, 0);
        layout.Add(side, 0);
        layout.Add(pit, 0);

        Door(start, Direction.Down);
        Door(start, Direction.Right);
        Door(item, Direction.Left);
        Door(item, Direction.Down);
        Door(side, Direction.Up);
        Door(side, Direction.Left);

        //neither way out of the pit can be reached from the floor of it
        Door(pit, Direction.Up, requiredJump: 100f);
        Door(pit, Direction.Right, requiredJump: 100f);

        layout.itemOrder = new List<MajorItem> { MajorItem.DoubleJump };
        layout.traversalCapabilities = new List<TraversalCapabilities> { Caps(), Caps() };

        return layout;
    }

    /// <summary>
    /// Dropping in is still a trap even though the pit has a door someone else walked in by, and walking in
    /// by that door is still not one.
    /// </summary>
    [Test]
    public void ASecondDoorIntoTheSamePit_DoesNotFreeThePlayerWhoDroppedIn()
    {
        var layout = BuildLayoutWithASecondWayIn(out var pit);

        var reachability = layout.Explore();

        Assert.IsTrue(reachability.IsReached(pit));
        Assert.AreEqual(1, reachability.softLocks.Count,
            "expected exactly one soft lock: " + string.Join(" | ", reachability.softLocks));
        Assert.AreSame(pit, reachability.softLocks[0].room);
        Assert.AreEqual(Direction.Up, reachability.softLocks[0].enteredVia.direction,
            "the trap is the drop through the floor, not the door the player can turn back out of");
    }

    /// <summary>
    /// And the detour itself is not a trap: out of the side room into the pit and straight back is an
    /// ordinary walk, which is the case a single remembered door gets wrong once the player takes one more
    /// step before turning round.
    /// </summary>
    [Test]
    public void SteppingIntoThePitAndBackOutAgain_IsNotATrap()
    {
        var layout = BuildLayoutWithASecondWayIn(out _);

        var reachability = layout.Explore();

        Assert.AreEqual(1, reachability.finalCapabilityIndex, "the item is still collectable");
        CollectionAssert.IsEmpty(reachability.unreachableRooms);
    }
}
