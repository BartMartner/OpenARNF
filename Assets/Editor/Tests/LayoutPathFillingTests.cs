using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// AddRoomsToPath on its own, outside a generation pass: two real rooms far apart on an empty grid, and
/// whatever it places between them.
/// </summary>
[TestFixture]
public class LayoutPathFillingTests
{
    private static TraversalCapabilities Caps() => new TraversalCapabilities
    {
        damageTypes = DamageType.Generic,
        baseJumpHeight = Constants.startingMaxJumpHeight,
        waterJumpMod = Constants.startingWaterJumpMod,
        jumps = 1,
        lastGainedAffordance = new TraversalRequirements(),
    };

    private static Dictionary<EnvironmentType, RoomLists> _catalog;
    private static Dictionary<EnvironmentType, RoomLists> Catalog => _catalog ??= RoomCatalog.Load(null);

    /// <summary>An open 1x1 Cave room: doors on every side, none of them required, nothing inside to cross.</summary>
    private static RoomInfo OpenRoom() => Catalog[EnvironmentType.Cave].generalRoomInfos.First(i =>
        i.size == new Int2D(1, 1) && i.HasAllPossibleExitsForSize() && i.requiredExits.Count == 0 &&
        i.traversalPaths.Count == 0);

    /// <summary>Fills the gap between two rooms twelve cells apart, returning the layout and the far room.</summary>
    private static RoomLayout Fill(int seed, out RoomAbstract far, out PathStep last)
    {
        var layout = new RoomLayout();
        layout.Initialize(24, 12, 0, 0);
        layout.traversalCapabilities = new List<TraversalCapabilities> { Caps() };

        var near = layout.Add(new RoomAbstract(OpenRoom(), new Int2D(3, 6)) { isStartingRoom = true }, 1);
        far = layout.Add(new RoomAbstract(OpenRoom(), new Int2D(15, 6)), 2);

        var path = layout.GetPath(near, far);
        last = PathStep.Failed;

        var previous = UnityEngine.Debug.unityLogger.logEnabled;
        try
        {
            UnityEngine.Debug.unityLogger.logEnabled = false;
            foreach (var step in LayoutPathFilling.AddRoomsToPath(layout, new MicrosoftRandom(seed), Catalog,
                         NullLayoutObserver.instance, path, EnvironmentType.Cave, layout.traversalCapabilities[0], false))
            {
                last = step;
                if (step != PathStep.Continue) break;
            }
        }
        finally
        {
            UnityEngine.Debug.unityLogger.logEnabled = previous;
        }

        return layout;
    }

    [Test]
    public void FillsTheGapWithAWalkableRoute([Values(1, 2, 3)] int seed)
    {
        var layout = Fill(seed, out var far, out var last);

        Assert.AreEqual(PathStep.Continue, last, "a finished walk leaves Continue behind");
        Assert.Greater(layout.roomAbstracts.Count, 2, "rooms were placed between the two");
        Assert.GreaterOrEqual(layout.Explore().FirstReachedAt(far), 0, "and the far room can be walked to");
    }

    /// <summary>The same seed on the same layout builds the same rooms.</summary>
    [Test]
    public void TheSameSeedBuildsTheSameRooms()
    {
        string Describe(RoomLayout layout) => string.Join(" | ", layout.roomAbstracts.Select(r =>
            $"{r.assignedRoomInfo.sceneName} {r.gridPosition} [{string.Join(",", r.exits.Select(e => $"{e.direction}{e.localGridPosition}"))}]"));

        var first = Describe(Fill(7, out _, out _));
        var second = Describe(Fill(7, out _, out _));

        Assert.AreEqual(first, second);
    }
}
