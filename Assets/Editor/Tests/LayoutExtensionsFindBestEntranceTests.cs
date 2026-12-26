using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;


/// <summary>
/// Tests for LayoutExtensions.FindBestEntrance.
///
/// Contract, per the method's doc comment: given the direction an entrance must face to connect back to
/// the previous room, and the direction the path this room is being added to is heading, return the
/// matching exit furthest away from that heading - the corner of the room the path travels away from.
///
/// Conventions these tests rely on:
///  - ExitLimitations.localGridPosition is a room-local grid space. RoomAbstract.GetGridPosition maps
///    local y 0 to the room's BOTTOM row and local y height-1 to its TOP row, so local y increases
///    upwards. Local x 0 is the left column. Local positions are therefore never negative.
///  - "Furthest away from towardsDirection" resolves to:
///        horizontal entrance (Left/Right), path heading up    -> lowest  local y (bottom-most)
///        horizontal entrance (Left/Right), path heading down  -> highest local y (top-most)
///        vertical   entrance (Up/Down),    path heading right -> lowest  local x (left-most)
///        vertical   entrance (Up/Down),    path heading left  -> highest local x (right-most)
///    which is exactly the doc comment's worked example: a room placed on a path going up off of a
///    right exit gets its bottom-most left exit as the entrance.
///  - requiredExits are searched before possibleExits and, per the comment at the bottom of the loop,
///    "if an exit was found among the required exits, it must be used".
///  - The heading is only ever consulted on the axis the entrance slides along, so a heading component
///    of exactly 0 on that axis falls into the "highest" branch. The tests below never rely on that
///    degenerate case for their expected value, only for "something matching must come back".
/// </summary>
public class LayoutExtensionsFindBestEntranceTests
{
    private static readonly Vector2 HeadingUp = new Vector2(0, 1);
    private static readonly Vector2 HeadingDown = new Vector2(0, -1);
    private static readonly Vector2 HeadingRight = new Vector2(1, 0);
    private static readonly Vector2 HeadingLeft = new Vector2(-1, 0);

    private static ExitLimitations Exit(Direction direction, int localX, int localY)
    {
        return new ExitLimitations
        {
            direction = direction,
            localGridPosition = new Int2D(localX, localY),
        };
    }

    private static RoomInfo Room(ExitLimitations[] requiredExits, ExitLimitations[] possibleExits)
    {
        return new RoomInfo
        {
            requiredExits = requiredExits == null
                ? new List<ExitLimitations>()
                : requiredExits.ToList(),
            possibleExits = possibleExits == null
                ? new List<ExitLimitations>()
                : possibleExits.ToList(),
        };
    }

    /// <summary>A room whose exits are all optional - the common case at the FindBestEntrance call site.</summary>
    private static RoomInfo RoomWithPossibleExits(params ExitLimitations[] possibleExits)
    {
        return Room(null, possibleExits);
    }

    /// <summary>
    /// Independent reference implementation of the documented contract: filter to exits facing
    /// entranceDirection, prefer required over possible, then take the one furthest "behind" the heading.
    /// </summary>
    private static ExitLimitations ExpectedBestEntrance(RoomInfo roomInfo, Direction entranceDirection,
        Vector2 towardsDirection)
    {
        var required = roomInfo.requiredExits.Where(e => e.direction == entranceDirection).ToList();
        var candidates = required.Count > 0
            ? required
            : roomInfo.possibleExits.Where(e => e.direction == entranceDirection).ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        if (entranceDirection.isHorizontal())
        {
            return towardsDirection.y > 0
                ? candidates.OrderBy(e => e.localGridPosition.y).First()
                : candidates.OrderByDescending(e => e.localGridPosition.y).First();
        }

        return towardsDirection.x > 0
            ? candidates.OrderBy(e => e.localGridPosition.x).First()
            : candidates.OrderByDescending(e => e.localGridPosition.x).First();
    }

    private static string Describe(ExitLimitations exit)
    {
        return exit == null ? "null" : exit.direction + "@" + exit.localGridPosition;
    }

    #region Vertical entrances (Up / Down) - the entrance slides along x

    [TestCase(Direction.Up, TestName = "BestEntrance_UpEntrance_PathHeadingRight_PicksLeftMostExit")]
    [TestCase(Direction.Down, TestName = "BestEntrance_DownEntrance_PathHeadingRight_PicksLeftMostExit")]
    public void FindBestEntrance_VerticalEntrance_PathHeadingRight_ReturnsLeftMostExit(Direction entranceDirection)
    {
        var room = RoomWithPossibleExits(
            Exit(entranceDirection, 4, 0),
            Exit(entranceDirection, 1, 0),
            Exit(entranceDirection, 6, 0));

        var result = room.FindBestEntrance(entranceDirection, HeadingRight);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.localGridPosition.x, Is.EqualTo(1), "expected the left-most exit, got " + Describe(result));
    }

    [TestCase(Direction.Up, TestName = "BestEntrance_UpEntrance_PathHeadingLeft_PicksRightMostExit")]
    [TestCase(Direction.Down, TestName = "BestEntrance_DownEntrance_PathHeadingLeft_PicksRightMostExit")]
    public void FindBestEntrance_VerticalEntrance_PathHeadingLeft_ReturnsRightMostExit(Direction entranceDirection)
    {
        var room = RoomWithPossibleExits(
            Exit(entranceDirection, 4, 0),
            Exit(entranceDirection, 1, 0),
            Exit(entranceDirection, 6, 0));

        var result = room.FindBestEntrance(entranceDirection, HeadingLeft);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.localGridPosition.x, Is.EqualTo(6), "expected the right-most exit, got " + Describe(result));
    }

    [Test]
    public void FindBestEntrance_VerticalEntrance_IgnoresExitsFacingOtherDirections()
    {
        // Only the two Down exits are candidates; the Up exit sits further left but faces the wrong way.
        var room = RoomWithPossibleExits(
            Exit(Direction.Up, 0, 3),
            Exit(Direction.Down, 5, 0),
            Exit(Direction.Down, 2, 0));

        var result = room.FindBestEntrance(Direction.Down, HeadingRight);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.direction, Is.EqualTo(Direction.Down));
        Assert.That(result.localGridPosition.x, Is.EqualTo(2),
            "expected the left-most Down exit, got " + Describe(result));
    }

    [Test]
    public void FindBestEntrance_VerticalEntrance_DoesNotDependOnExitListOrder()
    {
        // The room's exit list order is authoring order - it must not change which entrance is chosen.
        var columns = new[] { 0, 3, 7 };

        foreach (var order in Permutations(columns))
        {
            var room = RoomWithPossibleExits(order.Select(x => Exit(Direction.Up, x, 0)).ToArray());
            var listing = string.Join(",", order.Select(x => x.ToString()).ToArray());

            Assert.That(room.FindBestEntrance(Direction.Up, HeadingRight).localGridPosition.x, Is.EqualTo(0),
                "heading right, exits listed " + listing);
            Assert.That(room.FindBestEntrance(Direction.Up, HeadingLeft).localGridPosition.x, Is.EqualTo(7),
                "heading left, exits listed " + listing);
        }
    }

    [Test]
    public void FindBestEntrance_VerticalEntrance_SingleCandidate_ReturnsItWhicheverWayThePathHeads()
    {
        var only = Exit(Direction.Up, 5, 0);
        var room = RoomWithPossibleExits(only);

        Assert.That(room.FindBestEntrance(Direction.Up, HeadingRight), Is.SameAs(only));
        Assert.That(room.FindBestEntrance(Direction.Up, HeadingLeft), Is.SameAs(only));
        Assert.That(room.FindBestEntrance(Direction.Up, HeadingUp), Is.SameAs(only));
        Assert.That(room.FindBestEntrance(Direction.Up, HeadingDown), Is.SameAs(only));
    }

    #endregion

    #region Horizontal entrances (Left / Right) - the entrance slides along y

    [TestCase(Direction.Left, TestName = "BestEntrance_LeftEntrance_PathHeadingUp_PicksBottomMostExit")]
    [TestCase(Direction.Right, TestName = "BestEntrance_RightEntrance_PathHeadingUp_PicksBottomMostExit")]
    public void FindBestEntrance_HorizontalEntrance_PathHeadingUp_ReturnsBottomMostExit(Direction entranceDirection)
    {
        var room = RoomWithPossibleExits(
            Exit(entranceDirection, 0, 4),
            Exit(entranceDirection, 0, 1),
            Exit(entranceDirection, 0, 6));

        var result = room.FindBestEntrance(entranceDirection, HeadingUp);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.localGridPosition.y, Is.EqualTo(1),
            "expected the bottom-most exit, got " + Describe(result));
    }

    [TestCase(Direction.Left, TestName = "BestEntrance_LeftEntrance_PathHeadingDown_PicksTopMostExit")]
    [TestCase(Direction.Right, TestName = "BestEntrance_RightEntrance_PathHeadingDown_PicksTopMostExit")]
    public void FindBestEntrance_HorizontalEntrance_PathHeadingDown_ReturnsTopMostExit(Direction entranceDirection)
    {
        var room = RoomWithPossibleExits(
            Exit(entranceDirection, 0, 4),
            Exit(entranceDirection, 0, 1),
            Exit(entranceDirection, 0, 6));

        var result = room.FindBestEntrance(entranceDirection, HeadingDown);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.localGridPosition.y, Is.EqualTo(6), "expected the top-most exit, got " + Describe(result));
    }

    [Test]
    public void FindBestEntrance_PathGoingUpOffARightExit_PicksBottomMostLeftExit()
    {
        // "if this room is to be placed on a path going up off of a right exit, this method will find the
        //  bottom-most, left exit to serve as an entrance into the room."
        var bottomLeft = Exit(Direction.Left, 0, 0);
        var room = RoomWithPossibleExits(
            Exit(Direction.Left, 0, 2),
            bottomLeft,
            Exit(Direction.Right, 3, 0));

        var result = room.FindBestEntrance(Direction.Left, HeadingUp);

        Assert.That(result, Is.SameAs(bottomLeft), "expected the bottom-most left exit, got " + Describe(result));
    }

    [Test]
    public void FindBestEntrance_HorizontalEntrance_IgnoresExitsFacingOtherDirections()
    {
        var room = RoomWithPossibleExits(
            Exit(Direction.Down, 0, 0),
            Exit(Direction.Left, 0, 5),
            Exit(Direction.Left, 0, 2));

        var result = room.FindBestEntrance(Direction.Left, HeadingDown);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.direction, Is.EqualTo(Direction.Left));
        Assert.That(result.localGridPosition.y, Is.EqualTo(5),
            "expected the top-most Left exit, got " + Describe(result));
    }

    [Test]
    public void FindBestEntrance_HorizontalEntrance_DoesNotDependOnExitListOrder()
    {
        var rows = new[] { 0, 3, 7 };

        foreach (var order in Permutations(rows))
        {
            var room = RoomWithPossibleExits(order.Select(y => Exit(Direction.Left, 0, y)).ToArray());
            var listing = string.Join(",", order.Select(y => y.ToString()).ToArray());

            Assert.That(room.FindBestEntrance(Direction.Left, HeadingUp).localGridPosition.y, Is.EqualTo(0),
                "heading up, exits listed " + listing);
            Assert.That(room.FindBestEntrance(Direction.Left, HeadingDown).localGridPosition.y, Is.EqualTo(7),
                "heading down, exits listed " + listing);
        }
    }

    [Test]
    public void FindBestEntrance_HorizontalEntrance_SingleCandidate_ReturnsItWhicheverWayThePathHeads()
    {
        // A one-space-tall room's only left exit necessarily sits at local y 0.
        var only = Exit(Direction.Left, 0, 0);
        var room = RoomWithPossibleExits(only);

        Assert.That(room.FindBestEntrance(Direction.Left, HeadingUp), Is.SameAs(only), "heading up");
        Assert.That(room.FindBestEntrance(Direction.Left, HeadingDown), Is.SameAs(only), "heading down");
        Assert.That(room.FindBestEntrance(Direction.Left, HeadingLeft), Is.SameAs(only), "heading left");
        Assert.That(room.FindBestEntrance(Direction.Left, HeadingRight), Is.SameAs(only), "heading right");
    }

    #endregion

    #region Required exits win over possible exits

    [Test]
    public void FindBestEntrance_VerticalEntrance_PrefersARequiredExitOverABetterPlacedPossibleOne()
    {
        // The possible exit is further left - the direction the heading wants - but a required exit exists,
        // and required exits must be used.
        var required = Exit(Direction.Up, 9, 0);
        var room = Room(new[] { required }, new[] { Exit(Direction.Up, 0, 0) });

        var result = room.FindBestEntrance(Direction.Up, HeadingRight);

        Assert.That(result, Is.SameAs(required),
            "a required exit must beat any possible exit, got " + Describe(result));
    }

    [Test]
    public void FindBestEntrance_HorizontalEntrance_PrefersARequiredExitOverABetterPlacedPossibleOne()
    {
        var required = Exit(Direction.Left, 0, 0);
        var room = Room(new[] { required }, new[] { Exit(Direction.Left, 0, 5) });

        var result = room.FindBestEntrance(Direction.Left, HeadingDown);

        Assert.That(result, Is.SameAs(required),
            "a required exit must beat any possible exit, got " + Describe(result));
    }

    [Test]
    public void FindBestEntrance_PicksTheBestAmongRequiredExitsOnly()
    {
        var room = Room(
            new[] { Exit(Direction.Up, 4, 0), Exit(Direction.Up, 1, 0) },
            new[] { Exit(Direction.Up, 0, 0) });

        var result = room.FindBestEntrance(Direction.Up, HeadingRight);

        Assert.That(result.localGridPosition.x, Is.EqualTo(1),
            "expected the left-most REQUIRED exit, got " + Describe(result));
    }

    [Test]
    public void FindBestEntrance_NoRequiredExitFacesTheEntranceDirection_FallsBackToPossibleExits()
    {
        // The room has a required exit, but it faces the wrong way, so the possible exits are searched.
        var room = Room(
            new[] { Exit(Direction.Left, 0, 2) },
            new[] { Exit(Direction.Up, 3, 0), Exit(Direction.Up, 1, 0) });

        var result = room.FindBestEntrance(Direction.Up, HeadingRight);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.localGridPosition.x, Is.EqualTo(1),
            "expected the left-most possible exit, got " + Describe(result));
    }

    #endregion

    #region No candidate

    [Test]
    public void FindBestEntrance_RoomWithNoExits_ReturnsNull()
    {
        var room = Room(null, null);

        Assert.That(room.FindBestEntrance(Direction.Up, HeadingRight), Is.Null);
    }

    [TestCase(Direction.Up, TestName = "BestEntrance_NoExitFacesUp_ReturnsNull")]
    [TestCase(Direction.Down, TestName = "BestEntrance_NoExitFacesDown_ReturnsNull")]
    [TestCase(Direction.Left, TestName = "BestEntrance_NoExitFacesLeft_ReturnsNull")]
    [TestCase(Direction.Right, TestName = "BestEntrance_NoExitFacesRight_ReturnsNull")]
    public void FindBestEntrance_NoExitFacesTheEntranceDirection_ReturnsNull(Direction entranceDirection)
    {
        var wrongWay = new[] { Direction.Up, Direction.Down, Direction.Left, Direction.Right }
            .Where(d => d != entranceDirection)
            .Select(d => Exit(d, 2, 2))
            .ToArray();
        var room = RoomWithPossibleExits(wrongWay);

        Assert.That(room.FindBestEntrance(entranceDirection, HeadingRight), Is.Null);
        Assert.That(room.FindBestEntrance(entranceDirection, HeadingUp), Is.Null);
    }

    #endregion

    #region Whole-contract sweep

    [Test]
    public void FindBestEntrance_WhenCandidatesExist_AlwaysReturnsOneOfThem()
    {
        // The call site (LayoutGenerator.AddRoomToExistingRoom) only reaches FindBestEntrance after
        // checking HasRequiredExitInDirection / HasPossibleExitInDirection, so a null return there means
        // a room that was already known to fit gets thrown away.
        foreach (var entranceDirection in AllDirections())
        {
            foreach (var heading in AllHeadings())
            {
                var candidates = CandidatesAlong(entranceDirection, 0, 2, 4);
                var room = RoomWithPossibleExits(candidates);

                var result = room.FindBestEntrance(entranceDirection, heading);
                var context = "entrance " + entranceDirection + ", heading " + heading;

                Assert.That(result, Is.Not.Null,
                    context + ": no entrance found among " + candidates.Length + " matching exits");
                Assert.That(result.direction, Is.EqualTo(entranceDirection),
                    context + ": returned " + Describe(result));
                Assert.That(candidates, Contains.Item(result), context + ": returned an exit the room does not have");
            }
        }
    }

    [Test]
    public void FindBestEntrance_MatchesReferenceImplementation()
    {
        foreach (var entranceDirection in AllDirections())
        {
            foreach (var heading in AllHeadings())
            {
                var room = RoomWithPossibleExits(CandidatesAlong(entranceDirection, 0, 2, 4));

                var result = room.FindBestEntrance(entranceDirection, heading);
                var expected = ExpectedBestEntrance(room, entranceDirection, heading);

                Assert.That(Describe(result), Is.EqualTo(Describe(expected)),
                    "entrance " + entranceDirection + ", heading " + heading);
            }
        }
    }

    #endregion

    #region Sweep helpers

    private static IEnumerable<Direction> AllDirections()
    {
        yield return Direction.Up;
        yield return Direction.Right;
        yield return Direction.Down;
        yield return Direction.Left;
    }

    private static IEnumerable<Vector2> AllHeadings()
    {
        yield return HeadingUp;
        yield return HeadingRight;
        yield return HeadingDown;
        yield return HeadingLeft;
    }

    /// <summary>
    /// Exits facing <paramref name="direction"/>, spread along the axis the entrance can slide along:
    /// x for Up/Down entrances, y for Left/Right ones.
    /// </summary>
    private static ExitLimitations[] CandidatesAlong(Direction direction, params int[] offsets)
    {
        return direction.isHorizontal()
            ? offsets.Select(offset => Exit(direction, 0, offset)).ToArray()
            : offsets.Select(offset => Exit(direction, offset, 0)).ToArray();
    }

    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length <= 1)
        {
            yield return values;
            yield break;
        }

        for (var i = 0; i < values.Length; i++)
        {
            var head = values[i];
            var rest = values.Where((_, index) => index != i).ToArray();
            foreach (var tail in Permutations(rest))
            {
                yield return new[] { head }.Concat(tail).ToArray();
            }
        }
    }

    #endregion
}

