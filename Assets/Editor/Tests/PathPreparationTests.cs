using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// Unit tests for the path preparation that runs before AddRoomsToPath starts placing rooms: walking the
/// start forward past a lock, and cropping the end back onto the existing network.
///
/// This is where the "deleted all the nodes" failures come from, and until now the only way to reach the
/// logic was to generate a whole layout and hope a seed hit it.
///
/// The two halves depend on each other: GetNewPathStart only stays inside the path because the path's last
/// node lies inside end, and CropPathToEnd is what has to keep that true after it moves end backwards.
/// </summary>
[TestFixture]
public class PathPreparationTests
{
    private static RoomAbstract Room(int x, int y, int expectedCapabilitiesIndex = 0)
    {
        var info = new RoomInfo { sceneName = $"Room{x}_{y}", size = new Int2D(1, 1) };
        return new RoomAbstract(info, new Int2D(x, y))
        {
            expectedCapabilitiesIndex = expectedCapabilitiesIndex,
        };
    }

    /// <summary>A layout wide enough for the test grid, holding the given rooms.</summary>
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

    /// <summary>A room of an arbitrary size, whose gridPosition is its top-left cell.</summary>
    private static RoomAbstract Room(int x, int y, int width, int height)
    {
        var info = new RoomInfo { sceneName = $"Room{x}_{y}_{width}x{height}", size = new Int2D(width, height) };
        return new RoomAbstract(info, new Int2D(x, y));
    }

    private static List<Int2D> PathAcross(int y, params int[] xs) =>
        xs.Select(x => new Int2D(x, y)).ToList();

    private static List<Int2D> Path(params (int x, int y)[] points) =>
        points.Select(p => new Int2D(p.x, p.y)).ToList();

    /// <summary>
    /// Puts a door in from opening onto to. Only from's side is written: GetConnectedRooms reads the exits
    /// of the room it is asked about and looks up whatever sits on the other side, so one door is a
    /// connection as far as these tests are concerned.
    /// </summary>
    private static void Connect(RoomAbstract from, RoomAbstract to)
    {
        var directions = new[] { Direction.Up, Direction.Right, Direction.Down, Direction.Left };
        foreach (var cell in from.GetPositionsInRoom())
        {
            foreach (var direction in directions)
            {
                if (!to.ContainsGridPosition(cell + direction.ToInt2D())) continue;
                from.exits.Add(new ExitAbstract(cell, from.GetLocalPosition(cell), direction));
                return;
            }
        }

        throw new ArgumentException($"{from.gridPosition} does not touch {to.gridPosition}, so it cannot " +
                                    "be connected to it");
    }

    // ---- FindLockStartRoom -----------------------------------------------------------------------

    /// <summary>
    /// The lock cannot sit at the very start of the path, because the rooms before it are already
    /// reachable. The walk should land on the *furthest* room still at the starting capability index.
    /// </summary>
    [Test]
    public void FindLockStartRoom_ReturnsTheFurthestRoomAtTheStartingIndex()
    {
        var a = Room(1, 5);
        var b = Room(2, 5);
        var gated = Room(3, 5, expectedCapabilitiesIndex: 2);
        var layout = LayoutWith(a, b, gated);

        var start = layout.grid.FindLockStartRoom(PathAcross(5, 1, 2, 3), 0, out var furthestPoint);

        Assert.AreSame(b, start, "room at index 1 is the last one still at capability index 0");
        Assert.AreEqual(1, furthestPoint);
    }

    [Test]
    public void FindLockStartRoom_IgnoresEmptyPathNodes()
    {
        var a = Room(1, 5);
        var layout = LayoutWith(a);

        var start = layout.grid.FindLockStartRoom(PathAcross(5, 1, 2, 3), 0, out var furthestPoint);

        Assert.AreSame(a, start);
        Assert.AreEqual(0, furthestPoint, "nodes 2 and 3 hold no room");
    }

    /// <summary>
    /// No room on the path matches, so there is nothing to walk to. The caller must keep its original start
    /// rather than adopting null - that is what the null return is for.
    /// </summary>
    [Test]
    public void FindLockStartRoom_ReturnsNullWhenNothingMatches()
    {
        var gated = Room(1, 5, expectedCapabilitiesIndex: 3);
        var layout = LayoutWith(gated);

        var start = layout.grid.FindLockStartRoom(PathAcross(5, 1, 2), 0, out var furthestPoint);

        Assert.IsNull(start);
        Assert.AreEqual(0, furthestPoint);
    }

    // ---- CropPathToEnd ---------------------------------------------------------------------------

    /// <summary>
    /// Nothing on the path is connected to end, so end stays put and the path is untouched. One iteration,
    /// because the walk always runs once to discover there is nothing to do.
    /// </summary>
    [Test]
    public void CropPathToEnd_NoConnectedRooms_LeavesEndAlone()
    {
        var end = Room(4, 5);
        var layout = LayoutWith(Room(1, 5), end);
        var path = PathAcross(5, 1, 2, 3, 4);

        var endRoom = end;
        var iterations = layout.CropPathToEnd(ref endRoom, path, out var endPoint);

        Assert.AreSame(end, endRoom);
        Assert.AreEqual(new Int2D(4, 5), endPoint, "the node inside end");
        Assert.AreEqual(1, iterations);
    }

    /// <summary>
    /// endPoint is the first path node lying inside the end room, which is what the caller re-adds so the
    /// path always keeps a target inside end.
    /// </summary>
    [Test]
    public void CropPathToEnd_ReportsTheFirstNodeInsideEnd()
    {
        var wide = new RoomInfo { sceneName = "Wide", size = new Int2D(3, 1) };
        var end = new RoomAbstract(wide, new Int2D(3, 5));
        var layout = LayoutWith(end);
        var path = PathAcross(5, 1, 2, 3, 4, 5);

        var endRoom = end;
        layout.CropPathToEnd(ref endRoom, path, out var endPoint);

        Assert.AreEqual(new Int2D(3, 5), endPoint, "leftmost node covered by the 3-wide end room");
    }

    [Test]
    public void CropPathToEnd_IsStableWhenTheWholePathIsOneRoom()
    {
        var wide = new RoomInfo { sceneName = "Wide", size = new Int2D(4, 1) };
        var end = new RoomAbstract(wide, new Int2D(1, 5));
        var layout = LayoutWith(end);
        var path = PathAcross(5, 1, 2, 3, 4);

        var endRoom = end;
        var iterations = layout.CropPathToEnd(ref endRoom, path, out var endPoint);

        Assert.AreSame(end, endRoom);
        Assert.AreEqual(new Int2D(1, 5), endPoint);
        Assert.AreEqual(1, iterations, "must not loop when end already covers the path");
    }

    [Test]
    public void CropPathToEnd_LeavesThePathAloneWhenEndDoesNotMove()
    {
        var end = Room(4, 5);
        var layout = LayoutWith(Room(1, 5), Room(2, 5), end);
        var path = PathAcross(5, 1, 2, 3, 4);

        var endRoom = end;
        layout.CropPathToEnd(ref endRoom, path, out _);

        CollectionAssert.AreEqual(PathAcross(5, 1, 2, 3, 4), path, "nothing was connected, so nothing moved");
    }

    /// <summary>
    /// The point of the whole exercise: once end has moved back onto the existing network, the nodes past it
    /// lead somewhere this path no longer goes and have to come off. Leaving them on is what feeds
    /// GetNewPathStart a path it can walk off the end of.
    /// </summary>
    [Test]
    public void CropPathToEnd_DropsTheNodesPastTheNewEnd()
    {
        //the path loops back over itself, so end ends up next to a room it passed three nodes ago
        var middle = Room(2, 5);
        var end = Room(2, 6);
        var layout = LayoutWith(Room(1, 5), middle, Room(3, 5), Room(3, 6), end);
        Connect(end, middle);
        var path = Path((1, 5), (2, 5), (3, 5), (3, 6), (2, 6));

        var endRoom = end;
        layout.CropPathToEnd(ref endRoom, path, out var endPoint);

        Assert.AreSame(middle, endRoom, "end walked back to the room it was already connected to");
        Assert.AreEqual(new Int2D(2, 5), endPoint);
        CollectionAssert.AreEqual(PathAcross(5, 1, 2), path, "the loop back round to {2,6} is past the new end");
    }

    /// <summary>
    /// The path always keeps a node inside end - that node is the target the caller aims at, and it is what
    /// stops GetNewPathStart cropping the path away to nothing.
    /// </summary>
    [Test]
    public void CropPathToEnd_AlwaysLeavesTheNodeInsideEnd()
    {
        var wide = Room(1, 5, 4, 1);
        var layout = LayoutWith(wide);
        var path = PathAcross(5, 1, 2, 3, 4);

        var endRoom = wide;
        layout.CropPathToEnd(ref endRoom, path, out var endPoint);

        CollectionAssert.AreEqual(PathAcross(5, 1), path);
        Assert.AreEqual(endPoint, path.Last(), "endPoint is the path's last node once cropping is done");
    }

    // ---- GetCropPathNodesIndices -----------------------------------------------------------------

    [Test]
    public void GetCropPathNodesIndices_ReportsFalseWhenTheRoomIsNotOnThePath()
    {
        var room = Room(9, 9);

        var needsCrop = room.GetCropPathNodesIndices(PathAcross(5, 1, 2, 3), out var min, out var max);

        Assert.IsFalse(needsCrop);
        Assert.AreEqual(2, min, "min defaults to the last index, which CropPathToEnd relies on");
        Assert.AreEqual(0, max);
    }

    [Test]
    public void GetCropPathNodesIndices_ReportsTheSingleCoveredNode()
    {
        var room = Room(2, 5);

        var needsCrop = room.GetCropPathNodesIndices(PathAcross(5, 1, 2, 3), out var min, out var max);

        Assert.IsTrue(needsCrop);
        Assert.AreEqual(1, min);
        Assert.AreEqual(1, max);
    }

    /// <summary>
    /// A multi-cell room covers a run of nodes, and min/max bracket that run. This is how the two callers
    /// split the path: GetNewPathStart drops everything through max, CropPathToEnd keeps everything to min.
    /// </summary>
    [Test]
    public void GetCropPathNodesIndices_BracketsEveryNodeAMultiCellRoomCovers()
    {
        var wide = Room(2, 5, 3, 1);

        var needsCrop = wide.GetCropPathNodesIndices(PathAcross(5, 1, 2, 3, 4, 5), out var min, out var max);

        Assert.IsTrue(needsCrop);
        Assert.AreEqual(1, min, "{2,5}");
        Assert.AreEqual(3, max, "{4,5}");
    }

    /// <summary>
    /// A path that leaves the room and comes back is bracketed as one run, gap included. Both callers cut on
    /// the outer index, so a convoluted path through a big room is treated as covered end to end.
    /// </summary>
    [Test]
    public void GetCropPathNodesIndices_BracketsAcrossAGapInThePath()
    {
        var room = Room(1, 6, 2, 2);
        var path = Path((1, 6), (1, 4), (2, 5));

        var needsCrop = room.GetCropPathNodesIndices(path, out var min, out var max);

        Assert.IsTrue(needsCrop);
        Assert.AreEqual(0, min);
        Assert.AreEqual(2, max, "{1,4} sits outside the room but between two nodes inside it");
    }

    // ---- GetNewPathStart -------------------------------------------------------------------------

    [Test]
    public void GetNewPathStart_DropsTheNodesTheStartRoomAlreadyCovers()
    {
        var start = Room(1, 5, 2, 1);
        var end = Room(4, 5);
        var layout = LayoutWith(start, end);
        var path = PathAcross(5, 1, 2, 3, 4);

        var newStart = start.GetNewPathStart(layout.grid, end, ref path);

        Assert.AreSame(start, newStart, "nothing on the path is connected to start, so it stays put");
        CollectionAssert.AreEqual(PathAcross(5, 3, 4), path);
    }

    [Test]
    public void GetNewPathStart_LeavesThePathAloneWhenTheStartIsNotOnIt()
    {
        var start = Room(1, 9);
        var end = Room(4, 5);
        var layout = LayoutWith(start, end);
        var path = PathAcross(5, 1, 2, 3, 4);

        var newStart = start.GetNewPathStart(layout.grid, end, ref path);

        Assert.AreSame(start, newStart);
        CollectionAssert.AreEqual(PathAcross(5, 1, 2, 3, 4), path);
    }

    /// <summary>
    /// The walk skips over rooms start can already reach - there is no point pathing to those - and crops
    /// again from wherever it lands.
    /// </summary>
    [Test]
    public void GetNewPathStart_AdvancesThroughRoomsAlreadyConnectedToTheStart()
    {
        var start = Room(1, 5);
        var second = Room(2, 5);
        var third = Room(3, 5);
        var end = Room(5, 5);
        var layout = LayoutWith(start, second, third, Room(4, 5), end);
        Connect(start, second);
        Connect(second, third);
        var path = PathAcross(5, 1, 2, 3, 4, 5);

        var newStart = start.GetNewPathStart(layout.grid, end, ref path);

        Assert.AreSame(third, newStart, "walked start -> second -> third, one connection at a time");
        CollectionAssert.AreEqual(PathAcross(5, 4, 5), path);
    }

    [Test]
    public void GetNewPathStart_WillNotAdvanceIntoARoomItIsNotConnectedTo()
    {
        var start = Room(1, 5);
        var end = Room(4, 5);
        var layout = LayoutWith(start, Room(2, 5), end);
        var path = PathAcross(5, 1, 2, 3, 4);

        var newStart = start.GetNewPathStart(layout.grid, end, ref path);

        Assert.AreSame(start, newStart, "the room at {2,5} is on the path but there is no door to it");
        CollectionAssert.AreEqual(PathAcross(5, 2, 3, 4), path);
    }

    /// <summary>
    /// end is the one room the walk refuses to enter. That refusal is what keeps the node inside end on the
    /// path, and so what keeps the path non-empty.
    /// </summary>
    [Test]
    public void GetNewPathStart_StopsAtTheEndRoomEvenWhenConnectedToIt()
    {
        var start = Room(1, 5);
        var end = Room(2, 5);
        var layout = LayoutWith(start, end);
        Connect(start, end);
        var path = PathAcross(5, 1, 2);

        var newStart = start.GetNewPathStart(layout.grid, end, ref path);

        Assert.AreSame(start, newStart);
        CollectionAssert.AreEqual(PathAcross(5, 2), path, "the node inside end survives");
    }

    /// <summary>
    /// The start room covering every node but the last one still leaves that last node alone, because it
    /// belongs to end. This is the invariant AddRoomsToPath's empty-path check is really testing for.
    /// </summary>
    [Test]
    public void GetNewPathStart_NeverEmptiesAPathWhoseLastNodeIsInsideEnd()
    {
        var start = Room(1, 5, 3, 1);
        var end = Room(4, 5);
        var layout = LayoutWith(start, end);
        Connect(start, end);
        var path = PathAcross(5, 1, 2, 3, 4);

        start.GetNewPathStart(layout.grid, end, ref path);

        CollectionAssert.AreEqual(PathAcross(5, 4), path);
    }

    /// <summary>
    /// The failure mode itself, in the abstract: hand GetNewPathStart a path running past end and it walks
    /// the start along those nodes - none of them is end, so nothing stops it - until the room it lands in
    /// covers the last node and the crop takes everything.
    ///
    /// Deliberately pinned rather than defended against: a caller in this state holds a path that no longer
    /// describes a route to end, and the empty path is how it finds out. Keeping the path non-empty here
    /// would only hand that caller a target inside the room it is already standing in.
    /// </summary>
    [Test]
    public void GetNewPathStart_EmptiesThePathWhenThePathRunsPastEnd()
    {
        var end = Room(1, 5);
        var start = Room(2, 5);
        var past = Room(3, 5);
        var layout = LayoutWith(end, start, past);
        Connect(start, past);
        var path = PathAcross(5, 2, 3);

        var newStart = start.GetNewPathStart(layout.grid, end, ref path);

        Assert.AreSame(past, newStart);
        Assert.IsEmpty(path, "no node belonged to end, so nothing stopped the walk");
    }

    // ---- Regression: password AC8Z1M417P5213ZO1U91G111 -------------------------------------------

    /// <summary>
    /// The Glitch geometry from seed 589703488, which logged "GetNewPathStart deleted all the nodes".
    ///
    /// The path ran {47,28} -> {47,29} -> {47,30} -> {48,30} -> {49,30}. CropPathToEnd walked end back from
    /// the room at {49,30}, through the 1x2 at {48,31}, to the 2x2 at {46,31} - but left {48,30} and {49,30}
    /// on the path. AddRoomsToPath then worked along those nodes instead of stopping at end, and
    /// GetNewPathStart - handed the room at {48,31} as the new start - cropped {48,30}, advanced to the room
    /// at {49,30} because it was connected and was not end, and cropped the last node away.
    /// </summary>
    [Test]
    public void Regression_Seed589703488_CropLeavesNoNodesPastEnd()
    {
        var end = Room(46, 31, 2, 2);
        var beyond = Room(48, 31, 1, 2);
        var originalEnd = Room(49, 30);
        var layout = LayoutWith(Room(46, 28, 2, 1), Room(47, 29), end, beyond, originalEnd);

        Connect(originalEnd, beyond);
        Connect(beyond, end);

        var path = Path((47, 28), (47, 29), (47, 30), (48, 30), (49, 30));

        var endRoom = originalEnd;
        layout.CropPathToEnd(ref endRoom, path, out var endPoint);

        Assert.AreSame(end, endRoom, "end walked back to the 2x2 at {46,31}");
        Assert.AreEqual(new Int2D(47, 30), endPoint);
        CollectionAssert.AreEqual(Path((47, 28), (47, 29), (47, 30)), path,
            "the two nodes past end are gone");
    }

    /// <summary>
    /// The second half of the same seed, from the room the generator was standing in when it failed. On the
    /// cropped path the walk keeps its node; on the uncropped path, it does not.
    /// </summary>
    [Test]
    public void Regression_Seed589703488_NewPathStartKeepsTheNodeInsideEnd()
    {
        var end = Room(46, 31, 2, 2);
        var beyond = Room(48, 31, 1, 2);
        var originalEnd = Room(49, 30);
        var layout = LayoutWith(end, beyond, originalEnd);

        Connect(beyond, end);
        Connect(beyond, originalEnd);

        var croppedPath = Path((47, 30));
        var newStart = beyond.GetNewPathStart(layout.grid, end, ref croppedPath);

        Assert.AreSame(beyond, newStart);
        CollectionAssert.AreEqual(Path((47, 30)), croppedPath);

        var uncroppedPath = Path((48, 30), (49, 30));
        beyond.GetNewPathStart(layout.grid, end, ref uncroppedPath);

        Assert.IsEmpty(uncroppedPath, "the state CropPathToEnd now prevents");
    }
}
