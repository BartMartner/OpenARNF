using NUnit.Framework;
using UnityEngine;


/// <summary>
/// Tests for LayoutExtensions.GetClosestGridPositionInBounds.
///
/// Conventions these tests rely on:
///  - A Rect used as a grid region has an EXCLUSIVE max: RoomAbstract.gridBounds builds
///    yMax = gridPosition.y + 1, and RoomLayout.ContainsPosition treats a position as inside when
///    min.x &lt;= x &lt; max.x and min.y &lt;= y &lt; max.y. So the region's cells are
///    xMin..xMax-1 and yMin..yMax-1, and the TOP row is yMax - 1, not yMax.
///  - Grid y increases upwards; a room's gridPosition is its top-most, left-most space
///    (see RoomAbstractPositionTests).
///
/// The method's contract, per its doc comment: project the bounds' center onto the room to get the
/// room's nearest space, then clamp that space into the bounds. So the result must always be a space
/// inside the bounds, and must equal the room's nearest space whenever that space is already inside.
/// </summary>
public class LayoutExtensionsClosestGridPositionTests
{
    private static RoomAbstract MakeRoom(int gridX, int gridY, int width, int height)
    {
        return new RoomAbstract
        {
            gridPosition = new Int2D(gridX, gridY),
            width = width,
            height = height,
        };
    }

    /// <summary>
    /// A grid region covering cells xMin..xMin+width-1 and yMin..yMin+height-1, built the way
    /// LayoutGenerator builds environmentLimits: new Rect(0, 0, layout.width, layout.height).
    /// </summary>
    private static Rect Bounds(int xMin, int yMin, int width, int height)
    {
        return new Rect(xMin, yMin, width, height);
    }

    /// <summary>Mirrors RoomLayout.ContainsPosition(Int2D, EnvironmentType) - exclusive max.</summary>
    private static bool ContainsPosition(Rect bounds, Int2D position)
    {
        return position.x >= (int)bounds.min.x && position.x < (int)bounds.max.x &&
               position.y >= (int)bounds.min.y && position.y < (int)bounds.max.y;
    }

    /// <summary>
    /// Independent reference implementation of the documented contract, built from the already-tested
    /// RoomAbstract conversions: the room space nearest the bounds' center, clamped into the bounds.
    /// </summary>
    private static Int2D ExpectedClosest(RoomAbstract room, Rect bounds)
    {
        var local = room.GetLocalPosition(bounds.center.Int2D());
        local.x = Mathf.Clamp(local.x, 0, room.width - 1);
        local.y = Mathf.Clamp(local.y, 0, room.height - 1);
        var roomSpace = room.GetGridPosition(local);

        return new Int2D(
            Mathf.Clamp(roomSpace.x, (int)bounds.min.x, (int)bounds.max.x - 1),
            Mathf.Clamp(roomSpace.y, (int)bounds.min.y, (int)bounds.max.y - 1));
    }

    #region X axis

    // Bounds cover x 0..9. A room outside them horizontally should land on the nearest column.
    [TestCase(-5, 0, TestName = "ClosestGridPosition_X_RoomLeftOfBounds_ClampsToLeftColumn")]
    [TestCase(15, 9, TestName = "ClosestGridPosition_X_RoomRightOfBounds_ClampsToRightColumn")]
    [TestCase(4, 4, TestName = "ClosestGridPosition_X_RoomInsideBounds_KeepsItsColumn")]
    [TestCase(0, 0, TestName = "ClosestGridPosition_X_RoomOnLeftColumn_KeepsIt")]
    [TestCase(9, 9, TestName = "ClosestGridPosition_X_RoomOnRightColumn_KeepsIt")]
    public void GetClosestGridPositionInBounds_ClampsXIntoBounds(int roomGridX, int expectedX)
    {
        var room = MakeRoom(roomGridX, 3, 1, 1);

        var result = room.GetClosestGridPositionInBounds(Bounds(0, 0, 10, 8));

        Assert.That(result.x, Is.EqualTo(expectedX));
    }

    [Test]
    public void GetClosestGridPositionInBounds_X_UsesTheRoomSpaceNearestTheBoundsCenter()
    {
        // Bounds x 0..9, center x 5. The room spans x 7..9, so its nearest column is 7.
        var room = MakeRoom(7, 3, 3, 1);

        var result = room.GetClosestGridPositionInBounds(Bounds(0, 0, 10, 8));

        Assert.That(result.x, Is.EqualTo(7));
    }

    [Test]
    public void GetClosestGridPositionInBounds_X_RespectsOffsetBounds()
    {
        var bounds = Bounds(5, 5, 4, 4); // x 5..8

        Assert.That(MakeRoom(0, 6, 1, 1).GetClosestGridPositionInBounds(bounds).x, Is.EqualTo(5));
        Assert.That(MakeRoom(20, 6, 1, 1).GetClosestGridPositionInBounds(bounds).x, Is.EqualTo(8));
        Assert.That(MakeRoom(7, 6, 1, 1).GetClosestGridPositionInBounds(bounds).x, Is.EqualTo(7));
    }

    #endregion

    #region Y axis

    // Bounds cover y 0..7 (yMax of 8 is one past the top row).
    [TestCase(20, 7, TestName = "ClosestGridPosition_Y_RoomAboveBounds_ClampsToTopRow")]
    [TestCase(-6, 0, TestName = "ClosestGridPosition_Y_RoomBelowBounds_ClampsToBottomRow")]
    [TestCase(3, 3, TestName = "ClosestGridPosition_Y_RoomInsideBounds_KeepsItsRow")]
    [TestCase(7, 7, TestName = "ClosestGridPosition_Y_RoomOnTopRow_KeepsIt")]
    [TestCase(0, 0, TestName = "ClosestGridPosition_Y_RoomOnBottomRow_KeepsIt")]
    public void GetClosestGridPositionInBounds_ClampsYIntoBounds(int roomGridY, int expectedY)
    {
        var room = MakeRoom(4, roomGridY, 1, 1);

        var result = room.GetClosestGridPositionInBounds(Bounds(0, 0, 10, 8));

        Assert.That(result.y, Is.EqualTo(expectedY));
    }

    [Test]
    public void GetClosestGridPositionInBounds_Y_UsesTheRoomSpaceNearestTheBoundsCenter()
    {
        // Bounds y 0..7, center y 4. The room spans y 4..9 (top-left space at y 9, 6 tall),
        // so its nearest row is 4.
        var room = MakeRoom(4, 9, 1, 6);

        var result = room.GetClosestGridPositionInBounds(Bounds(0, 0, 10, 8));

        Assert.That(result.y, Is.EqualTo(4));
    }

    [Test]
    public void GetClosestGridPositionInBounds_Y_RespectsOffsetBounds()
    {
        var bounds = Bounds(5, 5, 4, 4); // y 5..8

        Assert.That(MakeRoom(6, 0, 1, 1).GetClosestGridPositionInBounds(bounds).y, Is.EqualTo(5));
        Assert.That(MakeRoom(6, 20, 1, 1).GetClosestGridPositionInBounds(bounds).y, Is.EqualTo(8));
        Assert.That(MakeRoom(6, 7, 1, 1).GetClosestGridPositionInBounds(bounds).y, Is.EqualTo(7));
    }

    #endregion

    #region Whole-result behaviour

    [TestCase(4, 3, 1, 1, 4, 3, TestName = "ClosestGridPosition_SingleSpaceRoomInsideBounds")]
    [TestCase(4, 3, 3, 2, 5, 3, TestName = "ClosestGridPosition_MultiSpaceRoomInsideBounds")]
    [TestCase(-5, 20, 1, 1, 0, 7, TestName = "ClosestGridPosition_RoomAboveAndLeft_ClampsToTopLeftCorner")]
    [TestCase(15, -6, 1, 1, 9, 0, TestName = "ClosestGridPosition_RoomBelowAndRight_ClampsToBottomRightCorner")]
    public void GetClosestGridPositionInBounds_ReturnsClosestSpace(int gridX, int gridY, int width, int height,
        int expectedX, int expectedY)
    {
        var room = MakeRoom(gridX, gridY, width, height);

        var result = room.GetClosestGridPositionInBounds(Bounds(0, 0, 10, 8));

        Assert.That(result, Is.EqualTo(new Int2D(expectedX, expectedY)));
    }

    [Test]
    public void GetClosestGridPositionInBounds_RoomInsideBounds_ReturnsOneOfTheRoomsOwnSpaces()
    {
        // 3x2 room at x 4..6, y 2..3 - entirely inside the bounds, so nothing needs clamping and the
        // result has to be a space the room actually occupies.
        var room = MakeRoom(4, 3, 3, 2);
        var bounds = Bounds(0, 0, 10, 8);

        var result = room.GetClosestGridPositionInBounds(bounds);

        Assert.That(result.x, Is.InRange(4, 6), "result left the room's columns");
        Assert.That(result.y, Is.InRange(2, 3), "result left the room's rows");
    }

    [Test]
    public void GetClosestGridPositionInBounds_SingleSpaceBounds_ReturnsThatSpace()
    {
        var room = MakeRoom(0, 0, 1, 1);

        // Bounds with exactly one grid space in them: (3, 3).
        var result = room.GetClosestGridPositionInBounds(Bounds(3, 3, 1, 1));

        Assert.That(result, Is.EqualTo(new Int2D(3, 3)));
    }

    [Test]
    public void GetClosestGridPositionInBounds_ResultIsAlwaysInsideBounds()
    {
        var bounds = Bounds(0, 0, 10, 8);

        // Sweep 1x1 rooms across and well past the bounds in every direction.
        for (var gridX = -4; gridX <= 14; gridX++)
        {
            for (var gridY = -4; gridY <= 12; gridY++)
            {
                var room = MakeRoom(gridX, gridY, 1, 1);

                var result = room.GetClosestGridPositionInBounds(bounds);

                Assert.That(ContainsPosition(bounds, result), Is.True,
                    "room at (" + gridX + ", " + gridY + ") produced " + result + ", which is outside " + bounds);
            }
        }
    }

    [Test]
    public void GetClosestGridPositionInBounds_MultiSpaceRooms_ResultIsAlwaysInsideBounds()
    {
        var bounds = Bounds(5, 5, 6, 6); // x 5..10, y 5..10

        for (var gridX = 0; gridX <= 14; gridX++)
        {
            for (var gridY = 0; gridY <= 14; gridY++)
            {
                var room = MakeRoom(gridX, gridY, 3, 2);

                var result = room.GetClosestGridPositionInBounds(bounds);

                Assert.That(ContainsPosition(bounds, result), Is.True,
                    "room at (" + gridX + ", " + gridY + ") produced " + result + ", which is outside " + bounds);
            }
        }
    }

    [Test]
    public void GetClosestGridPositionInBounds_MatchesReferenceImplementation()
    {
        var bounds = Bounds(0, 0, 10, 8);

        for (var gridX = -4; gridX <= 14; gridX++)
        {
            for (var gridY = -4; gridY <= 12; gridY++)
            {
                var room = MakeRoom(gridX, gridY, 1, 1);

                Assert.That(room.GetClosestGridPositionInBounds(bounds), Is.EqualTo(ExpectedClosest(room, bounds)),
                    "room at (" + gridX + ", " + gridY + ")");
            }
        }
    }

    [Test]
    public void GetClosestGridPositionInBounds_BoundsCoveringWholeMap_ReturnsARoomSpace()
    {
        // The real call site: currentPathStart.GetClosestGridPositionInBounds(environmentLimits[env]),
        // where an environment's limits can be the whole map: new Rect(0, 0, layout.width, layout.height).
        var bounds = Bounds(0, 0, 40, 30);
        var room = MakeRoom(3, 5, 2, 2); // x 3..4, y 4..5, nowhere near an edge

        var result = room.GetClosestGridPositionInBounds(bounds);

        Assert.That(result.x, Is.InRange(3, 4));
        Assert.That(result.y, Is.InRange(4, 5));
    }

    #endregion
}

