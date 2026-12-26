using NUnit.Framework;

/// <summary>
/// Tests for RoomAbstract.GetLocalPosition / GetGridPosition.
///
/// Coordinate conventions these tests pin down:
///  - gridPosition is the room's top-most, left-most grid space (global coords), so global y decreases going down.
///  - local coords put (0, 0) at the room's BOTTOM-left space, and (width - 1, height - 1) at the top-right.
///  - width is irrelevant to both conversions; only height participates (via the y flip).
/// </summary>
public class RoomAbstractPositionTests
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

    #region GetGridPosition

    [TestCase(0, 0, 1, 1)]
    [TestCase(5, 7, 1, 1)]
    [TestCase(-3, -5, 1, 1)]
    [TestCase(10, 5, 3, 2)]
    [TestCase(-4, 6, 2, 4)]
    public void GetGridPosition_LocalTopLeft_ReturnsRoomGridPosition(int gridX, int gridY, int width, int height)
    {
        var room = MakeRoom(gridX, gridY, width, height);

        var result = room.GetGridPosition(new Int2D(0, height - 1));

        Assert.That(result, Is.EqualTo(room.gridPosition));
    }

    [TestCase(0, 0)]
    [TestCase(5, 7)]
    [TestCase(-3, -5)]
    public void GetGridPosition_SingleSpaceRoom_LocalZeroIsGridPosition(int gridX, int gridY)
    {
        var room = MakeRoom(gridX, gridY, 1, 1);

        Assert.That(room.GetGridPosition(Int2D.zero), Is.EqualTo(room.gridPosition));
    }

    // 3 wide x 2 tall room whose top-left space is global (10, 5):
    // global x spans 10..12, global y spans 5 (top row) down to 4 (bottom row).
    [TestCase(0, 1, 10, 5, TestName = "GetGridPosition_Corners_TopLeft")]
    [TestCase(2, 1, 12, 5, TestName = "GetGridPosition_Corners_TopRight")]
    [TestCase(0, 0, 10, 4, TestName = "GetGridPosition_Corners_BottomLeft")]
    [TestCase(2, 0, 12, 4, TestName = "GetGridPosition_Corners_BottomRight")]
    public void GetGridPosition_MapsCornersOfMultiSpaceRoom(int localX, int localY, int expectedX, int expectedY)
    {
        var room = MakeRoom(10, 5, 3, 2);

        var result = room.GetGridPosition(new Int2D(localX, localY));

        Assert.That(result, Is.EqualTo(new Int2D(expectedX, expectedY)));
    }

    [Test]
    public void GetGridPosition_IncreasingLocalY_MovesUpInGrid()
    {
        var room = MakeRoom(0, 0, 1, 4);

        // local y 0 is the bottom row, so it is 3 spaces below gridPosition.y
        Assert.That(room.GetGridPosition(new Int2D(0, 0)), Is.EqualTo(new Int2D(0, -3)));
        Assert.That(room.GetGridPosition(new Int2D(0, 1)), Is.EqualTo(new Int2D(0, -2)));
        Assert.That(room.GetGridPosition(new Int2D(0, 2)), Is.EqualTo(new Int2D(0, -1)));
        Assert.That(room.GetGridPosition(new Int2D(0, 3)), Is.EqualTo(new Int2D(0, 0)));
    }

    [Test]
    public void GetGridPosition_IncreasingLocalX_MovesRightInGrid()
    {
        var room = MakeRoom(7, 2, 4, 1);

        Assert.That(room.GetGridPosition(new Int2D(0, 0)), Is.EqualTo(new Int2D(7, 2)));
        Assert.That(room.GetGridPosition(new Int2D(1, 0)), Is.EqualTo(new Int2D(8, 2)));
        Assert.That(room.GetGridPosition(new Int2D(2, 0)), Is.EqualTo(new Int2D(9, 2)));
        Assert.That(room.GetGridPosition(new Int2D(3, 0)), Is.EqualTo(new Int2D(10, 2)));
    }

    [Test]
    public void GetGridPosition_IsUnaffectedByWidth()
    {
        var narrow = MakeRoom(4, 9, 1, 3);
        var wide = MakeRoom(4, 9, 8, 3);
        var local = new Int2D(0, 1);

        Assert.That(wide.GetGridPosition(local), Is.EqualTo(narrow.GetGridPosition(local)));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(5)]
    public void GetGridPosition_HeightShiftsResultDownByOnePerAddedRow(int height)
    {
        var room = MakeRoom(0, 0, 1, height);

        // local (0, 0) is always the bottom row, which sits (height - 1) below gridPosition.y
        Assert.That(room.GetGridPosition(Int2D.zero), Is.EqualTo(new Int2D(0, -(height - 1))));
    }

    [Test]
    public void GetGridPosition_LocalOutsideRoomBounds_IsNotClamped()
    {
        var room = MakeRoom(10, 5, 3, 2);

        // One space left of and one space below the room's own spaces.
        Assert.That(room.GetGridPosition(new Int2D(-1, -1)), Is.EqualTo(new Int2D(9, 3)));
        // One space right of and one space above.
        Assert.That(room.GetGridPosition(new Int2D(3, 2)), Is.EqualTo(new Int2D(13, 6)));
    }

    [TestCase(10, 5, 3, 2)]
    [TestCase(0, 0, 1, 1)]
    [TestCase(-7, -2, 4, 3)]
    public void GetGridPosition_EveryLocalSpace_StaysWithinRoomFootprint(int gridX, int gridY, int width, int height)
    {
        var room = MakeRoom(gridX, gridY, width, height);

        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                var global = room.GetGridPosition(new Int2D(x, y));

                Assert.That(global.x, Is.InRange(gridX, gridX + width - 1), "local x " + x + " left the footprint");
                Assert.That(global.y, Is.InRange(gridY - (height - 1), gridY), "local y " + y + " left the footprint");
            }
        }
    }

    #endregion

    #region GetLocalPosition

    [TestCase(0, 0, 1, 1)]
    [TestCase(5, 7, 1, 1)]
    [TestCase(-3, -5, 1, 1)]
    [TestCase(10, 5, 3, 2)]
    [TestCase(-4, 6, 2, 4)]
    public void GetLocalPosition_RoomGridPosition_ReturnsTopLeftLocal(int gridX, int gridY, int width, int height)
    {
        var room = MakeRoom(gridX, gridY, width, height);

        var result = room.GetLocalPosition(room.gridPosition);

        Assert.That(result, Is.EqualTo(new Int2D(0, height - 1)));
    }

    [TestCase(0, 0)]
    [TestCase(5, 7)]
    [TestCase(-3, -5)]
    public void GetLocalPosition_SingleSpaceRoom_GridPositionIsLocalZero(int gridX, int gridY)
    {
        var room = MakeRoom(gridX, gridY, 1, 1);

        Assert.That(room.GetLocalPosition(room.gridPosition), Is.EqualTo(Int2D.zero));
    }

    // Same 3x2 room at (10, 5), read in the other direction.
    [TestCase(10, 5, 0, 1, TestName = "GetLocalPosition_Corners_TopLeft")]
    [TestCase(12, 5, 2, 1, TestName = "GetLocalPosition_Corners_TopRight")]
    [TestCase(10, 4, 0, 0, TestName = "GetLocalPosition_Corners_BottomLeft")]
    [TestCase(12, 4, 2, 0, TestName = "GetLocalPosition_Corners_BottomRight")]
    public void GetLocalPosition_MapsCornersOfMultiSpaceRoom(int globalX, int globalY, int expectedX, int expectedY)
    {
        var room = MakeRoom(10, 5, 3, 2);

        var result = room.GetLocalPosition(new Int2D(globalX, globalY));

        Assert.That(result, Is.EqualTo(new Int2D(expectedX, expectedY)));
    }

    [Test]
    public void GetLocalPosition_NegativeGridPosition_MapsCorners()
    {
        // 2x2 room with top-left space at global (-3, -5): x spans -3..-2, y spans -5 (top) and -6 (bottom).
        var room = MakeRoom(-3, -5, 2, 2);

        Assert.That(room.GetLocalPosition(new Int2D(-3, -5)), Is.EqualTo(new Int2D(0, 1)));
        Assert.That(room.GetLocalPosition(new Int2D(-2, -5)), Is.EqualTo(new Int2D(1, 1)));
        Assert.That(room.GetLocalPosition(new Int2D(-3, -6)), Is.EqualTo(new Int2D(0, 0)));
        Assert.That(room.GetLocalPosition(new Int2D(-2, -6)), Is.EqualTo(new Int2D(1, 0)));
    }

    [Test]
    public void GetLocalPosition_DescendingGlobalY_DescendsLocalY()
    {
        var room = MakeRoom(0, 0, 1, 4);

        Assert.That(room.GetLocalPosition(new Int2D(0, 0)), Is.EqualTo(new Int2D(0, 3)));
        Assert.That(room.GetLocalPosition(new Int2D(0, -1)), Is.EqualTo(new Int2D(0, 2)));
        Assert.That(room.GetLocalPosition(new Int2D(0, -2)), Is.EqualTo(new Int2D(0, 1)));
        Assert.That(room.GetLocalPosition(new Int2D(0, -3)), Is.EqualTo(new Int2D(0, 0)));
    }

    [Test]
    public void GetLocalPosition_IsUnaffectedByWidth()
    {
        var narrow = MakeRoom(4, 9, 1, 3);
        var wide = MakeRoom(4, 9, 8, 3);
        var global = new Int2D(6, 8);

        Assert.That(wide.GetLocalPosition(global), Is.EqualTo(narrow.GetLocalPosition(global)));
    }

    [Test]
    public void GetLocalPosition_GlobalOutsideRoomBounds_IsNotClamped()
    {
        var room = MakeRoom(10, 5, 3, 2);

        // One space left of / below the room.
        Assert.That(room.GetLocalPosition(new Int2D(9, 3)), Is.EqualTo(new Int2D(-1, -1)));
        // One space right of / above the room. This is what CanConnectToExit relies on: exit targets
        // outside the room must map to out-of-range local positions rather than being clamped inside.
        Assert.That(room.GetLocalPosition(new Int2D(13, 6)), Is.EqualTo(new Int2D(3, 2)));
    }

    #endregion

    #region Round trips

    [TestCase(0, 0, 1, 1)]
    [TestCase(10, 5, 3, 2)]
    [TestCase(-7, -2, 4, 3)]
    [TestCase(3, -8, 2, 5)]
    public void GetLocalPosition_IsInverseOfGetGridPosition(int gridX, int gridY, int width, int height)
    {
        var room = MakeRoom(gridX, gridY, width, height);

        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                var local = new Int2D(x, y);

                Assert.That(room.GetLocalPosition(room.GetGridPosition(local)), Is.EqualTo(local));
            }
        }
    }

    [TestCase(0, 0, 1, 1)]
    [TestCase(10, 5, 3, 2)]
    [TestCase(-7, -2, 4, 3)]
    [TestCase(3, -8, 2, 5)]
    public void GetGridPosition_IsInverseOfGetLocalPosition(int gridX, int gridY, int width, int height)
    {
        var room = MakeRoom(gridX, gridY, width, height);

        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                // Walk the room's actual global spaces: x rightwards from gridPosition, y downwards.
                var global = new Int2D(gridX + x, gridY - y);

                Assert.That(room.GetGridPosition(room.GetLocalPosition(global)), Is.EqualTo(global));
            }
        }
    }

    [Test]
    public void RoundTrip_HoldsForPositionsOutsideTheRoom()
    {
        var room = MakeRoom(10, 5, 3, 2);

        for (var x = -2; x < 6; x++)
        {
            for (var y = -2; y < 4; y++)
            {
                var local = new Int2D(x, y);

                Assert.That(room.GetLocalPosition(room.GetGridPosition(local)), Is.EqualTo(local));
            }
        }
    }

    [Test]
    public void RoundTrip_SurvivesExpand()
    {
        var room = MakeRoom(10, 5, 1, 1);
        var space = room.gridPosition;

        room.Expand(Direction.Up);
        room.Expand(Direction.Left);

        // The original space is now the bottom-right of a 2x2 room.
        Assert.That(room.GetLocalPosition(space), Is.EqualTo(new Int2D(1, 0)));
        Assert.That(room.GetGridPosition(new Int2D(1, 0)), Is.EqualTo(space));
        Assert.That(room.GetGridPosition(new Int2D(0, 1)), Is.EqualTo(room.gridPosition));
    }

    #endregion
}
