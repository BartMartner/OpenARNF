using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Unit tests for the parallel-path selection that drives linking paths. Both methods under test are pure
/// over their arguments, so these build small synthetic layouts rather than generating a real one.
/// </summary>
[TestFixture]
public class LayoutLinkingPathTests
{
    private static RoomAbstract Room(int x, int y, int parentPath = 0, BossName boss = BossName.None,
        MajorItem majorItem = MajorItem.None, bool traversalPath = false)
    {
        var info = new RoomInfo { sceneName = $"Room{x}_{y}", size = new Int2D(1, 1), boss = boss };
        if (traversalPath)
        {
            info.traversalPaths.Add(new TraversalPath());
        }

        return new RoomAbstract(info, new Int2D(x, y)) { parentPath = parentPath, majorItem = majorItem };
    }

    private static LayoutPathInfo Path(int index, Direction direction,
        EnvironmentType environment = EnvironmentType.Cave) =>
        new LayoutPathInfo { index = index, primaryDirection = direction, environment = environment };

    // ---- OrderLinkCandidates ---------------------------------------------------------------------

    /// <summary>
    /// Links are made at the paths' facing ends, so an Up group takes the highest room of each path and a
    /// Down group takes the lowest.
    /// </summary>
    [Test]
    public void OrderLinkCandidates_Up_TakesTheHighestRoomOfEachPath()
    {
        var paths = new List<RoomAbstract[]>
        {
            new[] { Room(0, 1), Room(0, 5), Room(0, 3) },
            new[] { Room(4, 2), Room(4, 8) },
        };

        var picked = LayoutPathingExtensions.OrderLinkCandidates(paths, Direction.Up);

        CollectionAssert.AreEqual(new[] { 5, 8 }, picked.Select(r => r.gridCenter.y).ToArray());
    }

    [Test]
    public void OrderLinkCandidates_Down_TakesTheLowestRoomOfEachPath()
    {
        var paths = new List<RoomAbstract[]>
        {
            new[] { Room(0, 1), Room(0, 5), Room(0, 3) },
            new[] { Room(4, 2), Room(4, 8) },
        };

        var picked = LayoutPathingExtensions.OrderLinkCandidates(paths, Direction.Down);

        CollectionAssert.AreEqual(new[] { 1, 2 }, picked.Select(r => r.gridCenter.y).ToArray());
    }

    /// <summary>
    /// Vertical groups order their picks by x so consecutive pairs are neighbours - linking them in path
    /// order could otherwise span the whole environment.
    /// </summary>
    [Test]
    public void OrderLinkCandidates_VerticalGroup_OrdersPicksAcrossX()
    {
        var paths = new List<RoomAbstract[]>
        {
            new[] { Room(9, 5) },
            new[] { Room(1, 5) },
            new[] { Room(5, 5) },
        };

        var picked = LayoutPathingExtensions.OrderLinkCandidates(paths, Direction.Up);

        CollectionAssert.AreEqual(new[] { 1, 5, 9 }, picked.Select(r => r.gridCenter.x).ToArray());
    }

    [Test]
    public void OrderLinkCandidates_HorizontalGroup_OrdersPicksAcrossY()
    {
        var paths = new List<RoomAbstract[]>
        {
            new[] { Room(5, 9) },
            new[] { Room(5, 1) },
            new[] { Room(5, 5) },
        };

        var picked = LayoutPathingExtensions.OrderLinkCandidates(paths, Direction.Right);

        CollectionAssert.AreEqual(new[] { 1, 5, 9 }, picked.Select(r => r.gridCenter.y).ToArray());
    }

    [Test]
    public void OrderLinkCandidates_SkipsEmptyPaths()
    {
        var paths = new List<RoomAbstract[]>
        {
            new RoomAbstract[0],
            new[] { Room(3, 4) },
        };

        var picked = LayoutPathingExtensions.OrderLinkCandidates(paths, Direction.Up);

        Assert.AreEqual(1, picked.Count);
    }

    // ---- GetParallelPathGroups -------------------------------------------------------------------

    /// <summary>
    /// Paths running the same way as the hub are skipped - linking those would just double the hub.
    /// </summary>
    [Test]
    public void GetParallelPathGroups_SkipsPathsRunningWithTheHub()
    {
        // Hub runs horizontally, so the horizontal paths are parallel to it and must be ignored.
        var groups = LayoutPathingExtensions.GetParallelPathGroups(
            new[] { Path(0, Direction.Right), Path(1, Direction.Right) },
            new[] { Room(0, 0, parentPath: 0), Room(1, 0, parentPath: 1) },
            EnvironmentType.Cave, new Vector2(1, 0));

        Assert.AreEqual(0, groups.Count);
    }

    [Test]
    public void GetParallelPathGroups_GroupsPerpendicularPathsByDirection()
    {
        var groups = LayoutPathingExtensions.GetParallelPathGroups(
            new[] { Path(0, Direction.Up), Path(1, Direction.Up) },
            new[] { Room(0, 0, parentPath: 0), Room(1, 0, parentPath: 1) },
            EnvironmentType.Cave, new Vector2(1, 0));

        Assert.AreEqual(1, groups.Count);
        Assert.IsTrue(groups.ContainsKey(Direction.Up));
        Assert.AreEqual(2, groups[Direction.Up].Count, "one room array per parallel path");
    }

    /// <summary>A direction with only one path has nothing to link across, so it is dropped.</summary>
    [Test]
    public void GetParallelPathGroups_DropsDirectionsWithASinglePath()
    {
        var groups = LayoutPathingExtensions.GetParallelPathGroups(
            new[] { Path(0, Direction.Up), Path(1, Direction.Down), Path(2, Direction.Down) },
            new[] { Room(0, 0, parentPath: 0), Room(1, 0, parentPath: 1), Room(2, 0, parentPath: 2) },
            EnvironmentType.Cave, new Vector2(1, 0));

        CollectionAssert.AreEqual(new[] { Direction.Down }, groups.Keys.ToArray());
    }

    [Test]
    public void GetParallelPathGroups_IgnoresOtherEnvironments()
    {
        var groups = LayoutPathingExtensions.GetParallelPathGroups(
            new[]
            {
                Path(0, Direction.Up),
                Path(1, Direction.Up, EnvironmentType.Factory),
            },
            new[] { Room(0, 0, parentPath: 0), Room(1, 0, parentPath: 1) },
            EnvironmentType.Cave, new Vector2(1, 0));

        Assert.AreEqual(0, groups.Count, "only one path belongs to Cave, so nothing to link");
    }

    /// <summary>
    /// A link must not attach to a boss room, an item room, or a traversal-path room - those carry gating
    /// the link would bypass.
    /// </summary>
    [Test]
    public void GetParallelPathGroups_ExcludesGatedRoomsFromTheCandidates()
    {
        var groups = LayoutPathingExtensions.GetParallelPathGroups(
            new[] { Path(0, Direction.Up), Path(1, Direction.Up) },
            new[]
            {
                Room(0, 0, parentPath: 0),
                Room(0, 1, parentPath: 0, boss: BossName.WallCreep),
                Room(0, 2, parentPath: 0, majorItem: MajorItem.DoubleJump),
                Room(0, 3, parentPath: 0, traversalPath: true),
                Room(1, 0, parentPath: 1),
            },
            EnvironmentType.Cave, new Vector2(1, 0));

        var firstPath = groups[Direction.Up][0];
        Assert.AreEqual(1, firstPath.Length, "only the plain room is a valid link target");
        Assert.AreEqual(new Int2D(0, 0), firstPath[0].gridPosition);
    }
}
