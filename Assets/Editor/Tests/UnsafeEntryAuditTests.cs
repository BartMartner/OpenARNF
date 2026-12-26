using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// Tests for the authoring audit. It decides nothing at runtime, so what matters is that it stays quiet on
/// good data and still speaks up on the shapes that were actually missed.
///
/// The last case runs it over the real room data and expects silence. That one is a canary: it fails when a
/// door is added that looks like a trap and carries no flag, which is exactly the edit this exists to catch.
/// </summary>
[TestFixture]
public class UnsafeEntryAuditTests
{
    private static ExitLimitations Exit(Direction direction, int y = 0, float requiredJump = 0f,
        bool unsafeEntry = false)
    {
        return new ExitLimitations
        {
            localGridPosition = new Int2D(0, y),
            direction = direction,
            unsafeEntry = unsafeEntry,
            toExit = new TraversalLimitations { requiredJumpHeight = requiredJump },
        };
    }

    private static RoomInfo Room(string sceneName, EnvironmentType environment, params ExitLimitations[] exits)
    {
        var info = new RoomInfo
        {
            sceneName = sceneName, environmentType = environment, size = new Int2D(1, 2),
        };
        info.possibleExits.AddRange(exits);
        return info;
    }

    // ---- the predicate ---------------------------------------------------------------------------

    /// <summary>
    /// Both halves are load-bearing. A floor-level door can demand any jump at all and still be safe: that
    /// cost is for reaching it from inside the room, and a player coming in through it is already there.
    /// </summary>
    [Test]
    public void AFloorLevelDoor_IsNeverASuspect_HoweverHighItsJump()
    {
        Assert.IsFalse(UnsafeEntryAudit.IsDropIn(Exit(Direction.Left, requiredJump: 17.5f)));
        Assert.IsFalse(UnsafeEntryAudit.LooksUnsafe(Exit(Direction.Left, requiredJump: 17.5f)));
    }

    [Test]
    public void ADropInDoor_IsASuspectOnlyWhenTheClimbBackIsOutOfReach()
    {
        var reachable = Exit(Direction.Left, y: 1, requiredJump: Constants.startingMaxJumpHeight);
        var outOfReach = Exit(Direction.Left, y: 1, requiredJump: 17.5f);

        Assert.IsTrue(UnsafeEntryAudit.IsDropIn(reachable));
        Assert.IsFalse(UnsafeEntryAudit.LooksUnsafe(reachable), "the player can jump back up to it");
        Assert.IsTrue(UnsafeEntryAudit.LooksUnsafe(outOfReach));
    }

    [Test]
    public void AnUpDoorIsADropIn_EvenAtFloorLevel()
    {
        Assert.IsTrue(UnsafeEntryAudit.IsDropIn(Exit(Direction.Up)));
        Assert.IsTrue(UnsafeEntryAudit.LooksUnsafe(Exit(Direction.Up, requiredJump: 11f)));
    }

    [Test]
    public void AlreadyFlaggedDoors_AreNotReported()
    {
        var rooms = new[] { Room("Cave1x2X01", EnvironmentType.Cave,
            Exit(Direction.Left, y: 1, requiredJump: 17.5f, unsafeEntry: true)) };

        CollectionAssert.IsEmpty(UnsafeEntryAudit.UnflaggedSuspects(rooms));
    }

    /// <summary>
    /// The reciprocal jump rooms: a gate between the two doors, opened by a pressure plate that costs the
    /// jump to reach from either side. Both doors quote that cost, so the predicate sees a drop-in door
    /// with an out-of-reach climb back and is wrong about what the number means - a cost every exit shares
    /// belongs to the room, not to the doorway.
    /// </summary>
    [Test]
    public void ACostEveryExitShares_IsNotADropIn_ItIsAnObstacleInTheRoom()
    {
        var ceiling = Exit(Direction.Up, requiredJump: 9f);
        var floor = Exit(Direction.Down, requiredJump: 9f);
        var rooms = new[] { Room("Surface1x1JumpUpDownReciprocal", EnvironmentType.Surface, ceiling, floor) };

        Assert.IsTrue(UnsafeEntryAudit.LooksUnsafe(ceiling), "the door on its own still looks like a drop");
        CollectionAssert.IsEmpty(UnsafeEntryAudit.UnflaggedSuspects(rooms), "but the far door asks the same");
    }

    /// <summary>The trap shape, and the one that has to survive: dear to climb back to, cheap to leave any
    /// other way. Surface1x1JumpUpDown is this, and is flagged.</summary>
    [Test]
    public void ADearDoorAmongCheapOnes_IsStillReported()
    {
        var rooms = new[] { Room("Surface1x1JumpUpDown", EnvironmentType.Surface,
            Exit(Direction.Up, requiredJump: 11f), Exit(Direction.Down)) };

        CollectionAssert.AreEqual(new[] { "Surface1x1JumpUpDown" },
            UnsafeEntryAudit.UnflaggedSuspects(rooms).Select(f => f.room.sceneName).ToList());
    }

    /// <summary>Nothing to agree with is not agreement - a room whose only door is a drop is the worst
    /// trap there is, so the shared-cost exemption must not swallow it.</summary>
    [Test]
    public void ALoneDropInDoor_IsNotExemptedForAgreeingWithItself()
    {
        var rooms = new[] { Room("Cave1x1Pocket01", EnvironmentType.Cave, Exit(Direction.Up, requiredJump: 9f)) };

        CollectionAssert.IsNotEmpty(UnsafeEntryAudit.UnflaggedSuspects(rooms));
    }

    // ---- families --------------------------------------------------------------------------------

    [Test]
    public void FamilyOf_StripsTheEnvironmentAndTheTrailingNumber()
    {
        Assert.AreEqual("1x2VeryHighLeft",
            UnsafeEntryAudit.FamilyOf(Room("Cave1x2VeryHighLeft02", EnvironmentType.Cave)));
        Assert.AreEqual("1x2VeryHighLeft",
            UnsafeEntryAudit.FamilyOf(Room("Factory1x2VeryHighLeft03", EnvironmentType.Factory)));
    }

    /// <summary>
    /// The check that found the real misses, and the one that sees traps made of terrain rather than of a
    /// jump requirement - note the flagged door here costs nothing to climb back to, so the predicate above
    /// cannot see it at all.
    /// </summary>
    [Test]
    public void ASingleUnflaggedSibling_IsTheOneReported()
    {
        var rooms = new List<RoomInfo>
        {
            Room("Cave1x2X01", EnvironmentType.Cave, Exit(Direction.Left, y: 1, unsafeEntry: true)),
            Room("Factory1x2X01", EnvironmentType.Factory, Exit(Direction.Left, y: 1, unsafeEntry: true)),
            Room("BuriedCity1x2X01", EnvironmentType.BuriedCity, Exit(Direction.Left, y: 1)),
        };

        var findings = UnsafeEntryAudit.SiblingDisagreements(rooms);

        CollectionAssert.IsEmpty(UnsafeEntryAudit.UnflaggedSuspects(rooms), "no jump cost to go on");
        CollectionAssert.AreEqual(new[] { "BuriedCity1x2X01" },
            findings.Select(f => f.room.sceneName).ToList());
        StringAssert.Contains("alone in not flagging", findings[0].note);
    }

    /// <summary>
    /// The same check the other way round, which is the case that came up in practice: one room flagged a
    /// door its five siblings left alone, and the lone flag was the mistake. Reporting the majority there
    /// would have pointed at five correct rooms and left the wrong one unmentioned.
    /// </summary>
    [Test]
    public void ASingleFlaggedSibling_IsTheOneReported()
    {
        var rooms = new List<RoomInfo>
        {
            Room("Cave1x2X01", EnvironmentType.Cave, Exit(Direction.Left, y: 1, unsafeEntry: true)),
            Room("Factory1x2X01", EnvironmentType.Factory, Exit(Direction.Left, y: 1)),
            Room("BuriedCity1x2X01", EnvironmentType.BuriedCity, Exit(Direction.Left, y: 1)),
        };

        var findings = UnsafeEntryAudit.SiblingDisagreements(rooms);

        CollectionAssert.AreEqual(new[] { "Cave1x2X01" }, findings.Select(f => f.room.sceneName).ToList());
        StringAssert.Contains("alone in flagging", findings[0].note);
    }

    /// <summary>An even split has no minority to point at, so it says nothing rather than guessing.</summary>
    [Test]
    public void AnEvenSplit_IsNotReported()
    {
        var rooms = new List<RoomInfo>
        {
            Room("Cave1x2X01", EnvironmentType.Cave, Exit(Direction.Left, y: 1, unsafeEntry: true)),
            Room("Factory1x2X01", EnvironmentType.Factory, Exit(Direction.Left, y: 1, unsafeEntry: true)),
            Room("BuriedCity1x2X01", EnvironmentType.BuriedCity, Exit(Direction.Left, y: 1)),
            Room("Glitch1x2X01", EnvironmentType.Glitch, Exit(Direction.Left, y: 1)),
        };

        CollectionAssert.IsEmpty(UnsafeEntryAudit.SiblingDisagreements(rooms));
    }

    [Test]
    public void AFamilyThatAgrees_IsNotReported()
    {
        var rooms = new List<RoomInfo>
        {
            Room("Cave1x2X01", EnvironmentType.Cave, Exit(Direction.Left, y: 1, unsafeEntry: true)),
            Room("Factory1x2X01", EnvironmentType.Factory, Exit(Direction.Left, y: 1, unsafeEntry: true)),
            Room("BuriedCity1x2X01", EnvironmentType.BuriedCity, Exit(Direction.Left, y: 1, unsafeEntry: true)),
        };

        CollectionAssert.IsEmpty(UnsafeEntryAudit.SiblingDisagreements(rooms));
    }

    /// <summary>
    /// Two rooms disagreeing is a coin toss - there is no majority to appeal to - so the check needs three
    /// before it says anything.
    /// </summary>
    [Test]
    public void TwoSiblingsAreNotEnoughToCallOneWrong()
    {
        var rooms = new List<RoomInfo>
        {
            Room("Cave1x2X01", EnvironmentType.Cave, Exit(Direction.Left, y: 1, unsafeEntry: true)),
            Room("Factory1x2X01", EnvironmentType.Factory, Exit(Direction.Left, y: 1)),
        };

        CollectionAssert.IsEmpty(UnsafeEntryAudit.SiblingDisagreements(rooms));
    }

    // ---- the real data ---------------------------------------------------------------------------

    [Test]
    public void NoRoomInTheProjectLooksLikeAnUnflaggedTrap()
    {
        var rooms = RoomCatalog.Load(null).Values.SelectMany(lists => lists.AllRoomInfos()).ToList();

        var findings = UnsafeEntryAudit.UnflaggedSuspects(rooms);

        Assert.IsEmpty(findings, "unflagged drop-in doors:\n    " +
                                 string.Join("\n    ", findings.Select(f => f.ToString())));
    }
}
