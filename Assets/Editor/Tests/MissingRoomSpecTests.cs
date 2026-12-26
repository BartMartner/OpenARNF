using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// Tests for the missing-room report's geometry, and in particular for the size it quotes.
///
/// The report's job is to be read by someone about to author a room, so a row that states an impossible
/// room is worse than no row: "at most 4+ wide x 2 tall" printed above "enters and leaves the same cell"
/// asks for a room that cannot be built, and sends the reader off to build it.
/// </summary>
[TestFixture]
public class MissingRoomSpecTests
{
    /// <summary>
    /// The shape that produced the contradiction: dropped in through the ceiling, continuing straight
    /// down, with a cell of free space below and plenty either side.
    /// </summary>
    private static MissingRoomSpec StraightDown(float gateJump = 0f, int freeDown = 1)
    {
        return new MissingRoomSpec
        {
            environment = EnvironmentType.BuriedCity,
            freeLeft = 3, freeRight = 3, freeUp = 0, freeDown = freeDown,
            entranceFacing = Direction.Up,
            exitsWanted = new List<Direction> { Direction.Down },
            needsGate = gateJump > 0f,
            gate = gateJump > 0f
                ? new TraversalRequirements { minEffectiveJumpHeight = gateJump, maxEffectiveJumpHeight = 66600f }
                : null,
        };
    }

    // ---- the pin ---------------------------------------------------------------------------------

    /// <summary>
    /// The free space is still measured and still reported - it is the room's usable size that the door
    /// pair overrides, not the measurement it is drawn from.
    /// </summary>
    [Test]
    public void AVerticalPassThrough_IsOneCellTall_HoweverMuchSpaceIsBelow()
    {
        var spec = StraightDown();

        Assert.IsTrue(spec.OppositeDoorsPinAnAxis);
        Assert.AreEqual(2, spec.MaxHeight, "the space itself is unchanged");
        Assert.AreEqual(1, spec.UsableHeight, "an Up door and a Down door on one cell force a 1-tall room");
        Assert.AreEqual(7, spec.UsableWidth, "width is not the axis being passed through");
    }

    [Test]
    public void AHorizontalPassThrough_IsOneCellWide()
    {
        var spec = new MissingRoomSpec
        {
            freeLeft = 0, freeRight = 2, freeUp = 4, freeDown = 4,
            entranceFacing = Direction.Left,
            exitsWanted = new List<Direction> { Direction.Right },
        };

        Assert.AreEqual(1, spec.UsableWidth);
        Assert.AreEqual(9, spec.UsableHeight, "height is not the axis being passed through");
    }

    /// <summary>
    /// A turn puts the two doors on different edges, which any rectangle can hold on one cell or across
    /// several - so nothing is pinned and the free space stands as measured.
    /// </summary>
    [Test]
    public void ATurn_PinsNeitherAxis()
    {
        var spec = new MissingRoomSpec
        {
            freeLeft = 0, freeRight = 2, freeUp = 0, freeDown = 1,
            entranceFacing = Direction.Up,
            exitsWanted = new List<Direction> { Direction.Right },
        };

        Assert.IsFalse(spec.OppositeDoorsPinAnAxis);
        Assert.AreEqual(3, spec.UsableWidth);
        Assert.AreEqual(2, spec.UsableHeight);
    }

    /// <summary>A room that could leave either straight on or by turning is not pinned by the straight option.</summary>
    [Test]
    public void AChoiceOfExits_PinsNothing_BecauseOnlyOneOfThemIsAPassThrough()
    {
        var spec = StraightDown();
        spec.exitsWanted.Add(Direction.Right);

        Assert.IsFalse(spec.OppositeDoorsPinAnAxis);
        Assert.AreEqual(2, spec.UsableHeight);
    }

    // ---- the two doors on one cell ---------------------------------------------------------------

    /// <summary>
    /// The fact the pin was being read off, separated from it. A turn's doors share a cell just as a
    /// pass-through's do - the corner cell is the room's bottom row and its rightmost column at once - so
    /// the reader has to be told a traversal path has nowhere to sit here either.
    /// </summary>
    [Test]
    public void ATurn_EntersAndLeavesTheSameCell_EvenThoughItPinsNothing()
    {
        var spec = new MissingRoomSpec
        {
            freeLeft = 2, freeRight = 0, freeUp = 3, freeDown = 0,
            entranceFacing = Direction.Down,
            exitsWanted = new List<Direction> { Direction.Right },
        };

        Assert.IsTrue(spec.EntersAndLeavesSameCell);
        Assert.IsFalse(spec.OppositeDoorsPinAnAxis);
        Assert.AreEqual(3, spec.UsableWidth, "a corner cell carries both doors in a room of any size");
    }

    /// <summary>Nothing to enter and leave through when the path has nowhere left to go.</summary>
    [Test]
    public void NoWantedExit_DoesNotEnterAndLeaveTheSameCell()
    {
        var spec = StraightDown();
        spec.exitsWanted.Clear();

        Assert.IsFalse(spec.EntersAndLeavesSameCell);
    }

    // ---- the way out of it ------------------------------------------------------------------------

    /// <summary>
    /// The shortfall this came from: space on the left, none on the right, path leaving Right. A bigger
    /// room can only grow away from the exit, so it can never cover the next cell and gate behind it.
    /// </summary>
    [Test]
    public void SpaceOnTheWrongSide_LeavesNoRoomToStraddleTheNextCell()
    {
        var spec = new MissingRoomSpec
        {
            freeLeft = 2, freeRight = 0, freeUp = 3, freeDown = 0,
            entranceFacing = Direction.Down,
            exitsWanted = new List<Direction> { Direction.Right },
        };

        Assert.AreEqual(0, spec.LargerRoomCouldStraddle);
        StringAssert.Contains("no free space Right", spec.GateCarrier());
        StringAssert.Contains("nothing gating on a traversal path can help", spec.GateCarrier());
    }

    /// <summary>The same shape with the space on the other side is a different authoring job.</summary>
    [Test]
    public void SpaceBeyondTheExit_MeansATraversalPathCanStillGateIt()
    {
        var spec = new MissingRoomSpec
        {
            freeLeft = 0, freeRight = 2, freeUp = 3, freeDown = 0,
            entranceFacing = Direction.Down,
            exitsWanted = new List<Direction> { Direction.Right },
        };

        Assert.AreEqual(2, spec.LargerRoomCouldStraddle);
        StringAssert.Contains("2+ wide", spec.GateCarrier());
        StringAssert.Contains("traversal path can still gate it", spec.GateCarrier());
    }

    // ---- where the space is ------------------------------------------------------------------------

    /// <summary>
    /// "3 wide" reads as room to grow either way, which is what sent one reading of this report looking for
    /// a 2x1 that could never have been placed. Naming the side is the whole difference.
    /// </summary>
    [Test]
    public void SizeConstraint_NamesTheSideTheSpaceIsOn_WhenAsked()
    {
        var spec = new MissingRoomSpec
        {
            freeLeft = 2, freeRight = 0, freeUp = 3, freeDown = 0,
            entranceFacing = Direction.Down,
            exitsWanted = new List<Direction> { Direction.Right },
        };

        Assert.AreEqual("at most 3 wide x 4+ tall", spec.SizeConstraint());
        Assert.AreEqual("at most 3 wide (all of it left) x 4+ tall (all of it above)",
            spec.SizeConstraint(withSides: true));
    }

    /// <summary>Space split across both sides is still worth placing, because neither side is the whole of it.</summary>
    [Test]
    public void SizeConstraint_SplitsTheSpace_WhenItSitsOnBothSides()
    {
        var spec = new MissingRoomSpec
        {
            freeLeft = 1, freeRight = 1, freeUp = 0, freeDown = 0,
            entranceFacing = Direction.Down,
            exitsWanted = new List<Direction> { Direction.Right },
        };

        StringAssert.Contains("(1 left, 1 right)", spec.SizeConstraint(withSides: true));
    }

    /// <summary>
    /// A pinned axis has no usable space to locate, so naming a side there would contradict the "exactly 1"
    /// the same line ends with.
    /// </summary>
    [Test]
    public void SizeConstraint_NamesNoSide_OnThePinnedAxis()
    {
        var line = StraightDown().SizeConstraint(withSides: true);

        StringAssert.Contains("1 tall (both doors on one cell, so exactly 1)", line);
        StringAssert.DoesNotContain("below", line);
        StringAssert.Contains("3 left, 3 right", line);
    }

    /// <summary>Two shortfalls with their slack on opposite sides are not one geometry, and must not print as one.</summary>
    [Test]
    public void SameSidesAs_SeparatesSpaceOnTheLeftFromSpaceOnTheRight()
    {
        var left = new MissingRoomSpec { freeLeft = 2, freeRight = 0 };
        var right = new MissingRoomSpec { freeLeft = 0, freeRight = 2 };

        Assert.IsTrue(left.SameSidesAs(new MissingRoomSpec { freeLeft = 2, freeRight = 0 }));
        Assert.IsFalse(left.SameSidesAs(right));
    }

    // ---- what the reader sees --------------------------------------------------------------------

    [Test]
    public void SizeConstraint_SaysWhichAxisThePinCameFrom()
    {
        StringAssert.Contains("1 tall", StraightDown().SizeConstraint());
        StringAssert.Contains("both doors on one cell", StraightDown().SizeConstraint());
    }

    /// <summary>Nothing to explain when the space was already that tight, so nothing is appended.</summary>
    [Test]
    public void SizeConstraint_SaysNothingExtra_WhenTheSpaceWasAlreadyOneCell()
    {
        Assert.AreEqual("at most 4+ wide x 1 tall", StraightDown(freeDown: 0).SizeConstraint());
    }

    /// <summary>
    /// Two shortfalls that differ only in how much unusable space sat below them want the same room, so
    /// they have to land in the same group rather than splitting the ranking in half.
    /// </summary>
    [Test]
    public void TwoPassThroughs_DifferingOnlyInSpaceTheyCannotUse_AreOneShortfall()
    {
        Assert.AreEqual(StraightDown(freeDown: 1).GroupKey(), StraightDown(freeDown: 5).GroupKey());
    }

    // ---- what it does to the gate ----------------------------------------------------------------

    /// <summary>One cell of height less the player's own three tiles, and the number the report quotes.</summary>
    [Test]
    public void OneCellOfHeight_CanExpressAJumpOf11()
    {
        Assert.AreEqual(11f, StraightDown().MaxExpressibleJump, 0.001f);
    }

    /// <summary>
    /// The regression this was found through. Measured against the free space a 13.3 gate looks authorable
    /// in two cells of height; measured against the room that could actually be built there it is not, and
    /// ranking it as an authoring win sends someone off to build an impossible room.
    /// </summary>
    [Test]
    public void AGateTallerThanOneCell_IsOutOfReach_OnAVerticalPassThrough()
    {
        var spec = StraightDown(gateJump: 13.3f);

        Assert.IsTrue(spec.GateTooTallForSpace);
        StringAssert.Contains("both doors on one cell", spec.HeightVerdict());
    }

    /// <summary>The same gate in the same space is authorable the moment the path turns instead.</summary>
    [Test]
    public void TheSameGate_IsAuthorable_WhenThePathTurns()
    {
        var spec = StraightDown(gateJump: 13.3f);
        spec.exitsWanted = new List<Direction> { Direction.Right };

        Assert.IsFalse(spec.GateTooTallForSpace);
    }
}
