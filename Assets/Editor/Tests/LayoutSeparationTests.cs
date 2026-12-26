using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// <see cref="LayoutSeparationExtensions"/> only reads the layout, so these need no generator and no seed -
/// just a grid with some rooms on it and an expectation.
/// </summary>
public class LayoutSeparationTests
{
    #region Helpers

    private static Rect R(float x, float y, float w, float h) =>
        new Rect { xMin = x, yMin = y, xMax = x + w, yMax = y + h };

    private static RoomLayout NewLayout(int width = 20, int height = 20)
    {
        var layout = new RoomLayout();
        layout.Initialize(width, height, 0, 0);
        return layout;
    }

    /// <summary>
    /// Adds a room covering exactly <paramref name="bounds"/>. RoomAbstract.gridPosition is the room's
    /// <em>top-left</em> cell, so the y here is yMax - 1 rather than yMin.
    /// </summary>
    private static RoomAbstract AddRoom(RoomLayout layout, Rect bounds)
    {
        var size = new Int2D((int)bounds.width, (int)bounds.height);
        var roomInfo = new RoomInfo { sceneName = "TestRoom" + bounds, size = size };
        var topLeft = new Int2D((int)bounds.xMin, (int)bounds.yMax - 1);
        var room = layout.Add(new RoomAbstract(roomInfo, topLeft), 0);
        Assert.AreEqual(bounds, room.gridBounds, "test helper built the wrong room bounds");
        return room;
    }

    private static Rect FullLimit(RoomLayout layout) =>
        new Rect { xMin = 0, yMin = 0, xMax = layout.width, yMax = layout.height };

    /// <summary>Everything a successful search promises, asserted in one place.</summary>
    private static void AssertPlaced(RoomLayout layout, SeparationResult result, Buffer2D buffer, Rect limit)
    {
        Assert.IsTrue(result.success, "expected a position to be found");
        var buffered = LayoutSeparationExtensions.Expand(result.rect, buffer);
        Assert.IsTrue(layout.grid.FindOverlaps(buffered, limit, out var overlaps),
            "result still overlaps " + overlaps.Count + " rect(s) at " + result.rect);
        Assert.IsTrue(LayoutSeparationExtensions.RectContainRect(limit, buffered),
            "result " + buffered + " is outside the limit " + limit);
    }

    #endregion

    [Test]
    public void AlreadyClearRectIsNotMoved()
    {
        var layout = NewLayout();
        var rect = R(5, 5, 2, 2);

        var result = layout.grid.MoveAwayFromRooms(rect, Buffer2D.one, Vector2.right, FullLimit(layout));

        Assert.IsTrue(result.success);
        Assert.AreEqual(0, result.attempts, "a clear rect should cost no moves");
        Assert.AreEqual(rect, result.rect);
    }

    [Test]
    public void OverlappingRectIsPushedClear()
    {
        var layout = NewLayout();
        AddRoom(layout, R(5, 5, 3, 3));
        var rect = R(6, 6, 2, 2);

        var result = layout.grid.MoveAwayFromRooms(rect, Buffer2D.zero, Vector2.right, FullLimit(layout));

        AssertPlaced(layout, result, Buffer2D.zero, FullLimit(layout));
        Assert.AreNotEqual(rect, result.rect);
    }

    [Test]
    public void BufferIsHonouredInTheResult()
    {
        var layout = NewLayout();
        AddRoom(layout, R(5, 5, 3, 3));

        var result = layout.grid.MoveAwayFromRooms(R(6, 6, 1, 1), Buffer2D.one, Vector2.right, FullLimit(layout));

        AssertPlaced(layout, result, Buffer2D.one, FullLimit(layout));
    }

    [Test]
    public void AsymmetricBufferIsHonouredInTheResult()
    {
        var layout = NewLayout();
        AddRoom(layout, R(5, 5, 3, 3));
        AddRoom(layout, R(5, 10, 3, 1));
        var buffer = new Buffer2D(0, 2, 1, 1);

        var result = layout.grid.MoveAwayFromRooms(R(6, 6, 1, 1), buffer, Vector2.up, FullLimit(layout));

        AssertPlaced(layout, result, buffer, FullLimit(layout));
    }

    [Test]
    public void ResultNeverLeavesTheLimit()
    {
        //a room filling the left of a narrow limit - the only way out is right, not off the edge
        var layout = NewLayout();
        AddRoom(layout, R(4, 4, 2, 6));
        var limit = R(4, 4, 6, 6);

        var result = layout.grid.MoveAwayFromRooms(R(4, 5, 1, 1), Buffer2D.zero, Vector2.left, limit);

        AssertPlaced(layout, result, Buffer2D.zero, limit);
    }

    [Test]
    public void ReportsFailureWhenNoPositionExists()
    {
        //limit is exactly one cell, and that cell is taken
        var layout = NewLayout();
        AddRoom(layout, R(5, 5, 1, 1));
        var limit = R(5, 5, 1, 1);
        var rect = R(5, 5, 1, 1);

        var result = layout.grid.MoveAwayFromRooms(rect, Buffer2D.zero, Vector2.right, limit);

        Assert.IsFalse(result.success);
        Assert.AreEqual(rect, result.rect, "a failed search must hand back the original rect");
    }

    [Test]
    public void SameInputsProduceTheSameResult()
    {
        var layout = NewLayout(52, 40);
        AddRoom(layout, R(45, 11, 2, 2));
        AddRoom(layout, R(47, 11, 1, 2));
        AddRoom(layout, R(44, 15, 3, 1));
        AddRoom(layout, R(47, 15, 1, 1));
        var limit = R(36, 0, 16, 40);
        var rect = R(46, 13, 1, 1);
        var direction = new Vector2(0.999f, -0.047f);

        var first = layout.grid.MoveAwayFromRooms(rect, Buffer2D.one, direction, limit);
        var second = layout.grid.MoveAwayFromRooms(rect, Buffer2D.one, direction, limit);

        Assert.AreEqual(first.success, second.success);
        Assert.AreEqual(first.rect, second.rect);
        Assert.AreEqual(first.attempts, second.attempts);
    }

    [Test]
    public void SearchDoesNotMutateTheLayout()
    {
        var layout = NewLayout();
        AddRoom(layout, R(5, 5, 3, 3));
        var roomCountBefore = layout.roomAbstracts.Count;
        var occupantBefore = layout.GetRoomAtPositon(new Int2D(6, 6));

        layout.grid.MoveAwayFromRooms(R(6, 6, 1, 1), Buffer2D.one, Vector2.right, FullLimit(layout));

        Assert.AreEqual(roomCountBefore, layout.roomAbstracts.Count);
        Assert.AreSame(occupantBefore, layout.GetRoomAtPositon(new Int2D(6, 6)));
    }

    /// <summary>
    /// The pocket from password AKV2XUE14LG1PP33XU91G111, which cycled between y=13 and y=14 until it ran out
    /// of attempts and restarted the whole Glitch segment. Rows 13-14 are free but a 3x3 buffered rect needs
    /// three, so the only way out is sideways.
    /// </summary>
    [Test]
    public void EscapesTheTwoRowPocketThatUsedToCycle()
    {
        var layout = NewLayout(52, 40);
        AddRoom(layout, R(45, 11, 2, 2));
        AddRoom(layout, R(47, 11, 1, 2));
        AddRoom(layout, R(44, 15, 3, 1));
        AddRoom(layout, R(47, 15, 1, 1));
        var limit = R(36, 0, 16, 40);

        var result = layout.grid.MoveAwayFromRooms(R(46, 13, 1, 1), Buffer2D.one, new Vector2(0.999f, -0.047f), limit);

        AssertPlaced(layout, result, Buffer2D.one, limit);
    }

    /// <summary>
    /// The pocket above, distilled. Two rooms below and two above leave a band only two rows tall, so a 3x3
    /// buffered rect cannot fit and has to leave along x. Two rooms on each side is the load-bearing part:
    /// clearing the first also clears the second, and separating from an already-clear rect must not yield a
    /// zero-length vector that wipes the anti-backtrack guard, or the pair below and the pair above push it
    /// back and forth forever.
    /// </summary>
    [Test]
    public void DoesNotCycleBetweenOpposingPairsOfRooms()
    {
        var layout = NewLayout();
        AddRoom(layout, R(1, 0, 2, 2));
        AddRoom(layout, R(3, 0, 1, 2));
        AddRoom(layout, R(0, 4, 3, 1));
        AddRoom(layout, R(3, 4, 1, 1));
        var limit = FullLimit(layout);

        var result = layout.grid.MoveAwayFromRooms(R(2, 2, 1, 1), Buffer2D.one, Vector2.right, limit);

        AssertPlaced(layout, result, Buffer2D.one, limit);
    }

    [Test]
    public void SuccessOnTheFinalAttemptIsNotDiscarded()
    {
        var layout = NewLayout();
        AddRoom(layout, R(5, 5, 3, 3));
        var rect = R(6, 6, 1, 1);
        var limit = FullLimit(layout);

        var unbounded = layout.grid.MoveAwayFromRooms(rect, Buffer2D.zero, Vector2.right, limit);
        Assert.IsTrue(unbounded.success);
        Assert.Greater(unbounded.attempts, 0, "this case needs at least one move to be a useful test");

        //give it exactly the budget it needs - a win found on the last pass has to be kept
        var exact = layout.grid.MoveAwayFromRooms(rect, Buffer2D.zero, Vector2.right, limit, unbounded.attempts);

        Assert.IsTrue(exact.success, "a position found on the final attempt must be kept");
        Assert.AreEqual(unbounded.rect, exact.rect);
    }

    [Test]
    public void RunningOutOfAttemptsReportsFailureRatherThanAPartialMove()
    {
        var layout = NewLayout();
        AddRoom(layout, R(5, 5, 3, 3));
        var rect = R(6, 6, 1, 1);

        var result = layout.grid.MoveAwayFromRooms(rect, Buffer2D.zero, Vector2.right, FullLimit(layout), 0);

        Assert.IsFalse(result.success);
        Assert.AreEqual(rect, result.rect);
    }

    [Test]
    public void FindOverlapsReportsNothingForAClearRect()
    {
        var layout = NewLayout();
        AddRoom(layout, R(10, 10, 2, 2));

        Assert.IsTrue(layout.grid.FindOverlaps(R(2, 2, 3, 3), FullLimit(layout), out var overlaps));
        Assert.AreEqual(0, overlaps.Count);
    }

    [Test]
    public void FindOverlapsReportsEachRoomOnceRegardlessOfCellsCovered()
    {
        var layout = NewLayout();
        var room = AddRoom(layout, R(5, 5, 4, 4));

        Assert.IsFalse(layout.grid.FindOverlaps(R(5, 5, 4, 4), FullLimit(layout), out var overlaps));
        Assert.AreEqual(1, overlaps.Count, "16 covered cells belong to one room");
        Assert.Contains(room.gridBounds, new List<Rect>(overlaps));
    }

    [Test]
    public void FindOverlapsReportsTheLimitSideThatIsCrossed()
    {
        var layout = NewLayout();
        var limit = R(5, 5, 5, 5);

        Assert.IsFalse(layout.grid.FindOverlaps(R(4, 6, 2, 2), limit, out var crossedLeft));
        Assert.AreEqual(1, crossedLeft.Count, "only the left side is crossed");

        Assert.IsFalse(layout.grid.FindOverlaps(R(4, 4, 7, 7), limit, out var crossedAll));
        Assert.AreEqual(4, crossedAll.Count, "all four sides are crossed");
    }

    [Test]
    public void FindOverlapsIgnoresRoomsOutsideTheLimit()
    {
        var layout = NewLayout();
        AddRoom(layout, R(2, 2, 2, 2));
        var limit = R(5, 5, 5, 5);

        //the rect pokes past the left edge into a room that sits outside the limit entirely
        Assert.IsFalse(layout.grid.FindOverlaps(R(3, 6, 4, 2), limit, out var overlaps));
        Assert.AreEqual(1, overlaps.Count, "the crossed limit side, not the room beyond it");
    }
}
