using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;

/// <summary>
/// The hand-built layout operations and the validator that judges what they produce.
/// </summary>
[TestFixture]
public class LayoutAuthoringTests
{
    private static TraversalCapabilities Caps(float jump = Constants.startingMaxJumpHeight) => new TraversalCapabilities
    {
        damageTypes = DamageType.Generic,
        baseJumpHeight = jump,
        jumps = 1,
        lastGainedAffordance = new TraversalRequirements(),
    };

    /// <summary>A 1x1 room with doors on the given sides, every door open to any damage type.</summary>
    private static RoomInfo Info(string name, RoomType type, params Direction[] doors)
    {
        var info = new RoomInfo
        {
            sceneName = name,
            size = new Int2D(1, 1),
            roomType = type,
            traversalLimitations = new TraversalLimitations(),
        };

        foreach (var direction in doors)
        {
            info.possibleExits.Add(new ExitLimitations { localGridPosition = Int2D.zero, direction = direction });
        }

        return info;
    }

    private static RoomLayout SmallLayout() => LayoutAuthoring.NewLayout(8, 8);

    private static ExitLimitations DoorOf(RoomAbstract room, Direction direction) =>
        room.assignedRoomInfo.possibleExits.First(d => d.direction == direction);

    /// <summary>
    /// A start room with an item room to its right, joined, holding the only item in the order.
    /// </summary>
    private static RoomLayout Playable(out RoomAbstract start, out RoomAbstract itemRoom)
    {
        var layout = SmallLayout();
        start = LayoutAuthoring.Place(layout, Info("Start", RoomType.StartingRoom, Direction.Right), new Int2D(2, 4), 1);
        itemRoom = LayoutAuthoring.Place(layout, Info("Item", RoomType.ItemRoom, Direction.Left), new Int2D(3, 4), 2);
        LayoutAuthoring.SetStartingRoom(layout, start);
        Assert.IsTrue(LayoutAuthoring.TryConnect(layout, start, DoorOf(start, Direction.Right), out var reason), reason);

        itemRoom.majorItem = MajorItem.DoubleJump;
        layout.itemOrder = new List<MajorItem> { MajorItem.DoubleJump };
        layout.traversalCapabilities = new List<TraversalCapabilities> { Caps(), Caps(20) };
        return layout;
    }

    private static List<LayoutIssue> Errors(RoomLayout layout) =>
        LayoutAuthoringValidation.Validate(layout, out _).Where(i => i.severity == LayoutIssueSeverity.Error).ToList();

    [Test]
    public void PlaceRefusesOverlapsAndTheGridEdge()
    {
        var layout = SmallLayout();
        var info = Info("A", RoomType.None, Direction.Right);

        Assert.IsNotNull(LayoutAuthoring.Place(layout, info, new Int2D(0, 0), 1));
        Assert.IsNull(LayoutAuthoring.Place(layout, info, new Int2D(0, 0), 1), "overlapping an existing room");
        Assert.IsNull(LayoutAuthoring.Place(layout, info, new Int2D(8, 0), 1), "off the right edge");

        var tall = new RoomInfo { sceneName = "Tall", size = new Int2D(1, 2) };
        Assert.IsNull(LayoutAuthoring.Place(layout, tall, new Int2D(3, 0), 1),
            "gridPosition is the top cell, so a 2-high room at y=0 hangs below the grid");
        Assert.IsNotNull(LayoutAuthoring.Place(layout, tall, new Int2D(3, 1), 1));
    }

    [Test]
    public void ConnectAddsBothHalvesOfTheDoor()
    {
        var layout = Playable(out var start, out var itemRoom);

        Assert.AreEqual(1, start.exits.Count);
        Assert.AreEqual(1, itemRoom.exits.Count);
        Assert.AreSame(itemRoom.exits[0], layout.GetConnectedExit(start.exits[0]));
    }

    [Test]
    public void ConnectSaysWhyWhenNothingFacesTheDoor()
    {
        var layout = SmallLayout();
        var a = LayoutAuthoring.Place(layout, Info("A", RoomType.None, Direction.Right), new Int2D(0, 0), 1);
        LayoutAuthoring.Place(layout, Info("Wall", RoomType.None, Direction.Up), new Int2D(1, 0), 2);

        Assert.IsFalse(LayoutAuthoring.TryConnect(layout, a, DoorOf(a, Direction.Right), out var reason));
        StringAssert.Contains("Wall has no Left door", reason);
        Assert.IsEmpty(a.exits, "a refused connection leaves nothing behind");
    }

    [Test]
    public void RemovingARoomRenumbersTheGrid()
    {
        var layout = SmallLayout();
        var info = Info("A", RoomType.None);
        var first = LayoutAuthoring.Place(layout, info, new Int2D(0, 0), 1);
        LayoutAuthoring.Place(layout, info, new Int2D(1, 0), 2);
        var third = LayoutAuthoring.Place(layout, info, new Int2D(2, 0), 3);

        LayoutAuthoring.Remove(layout, first);

        Assert.IsNull(layout.GetRoomAtPositon(new Int2D(0, 0)));
        Assert.AreSame(third, layout.GetRoomAtPositon(new Int2D(2, 0)));
        Assert.AreEqual(1, third.index);
        Assert.AreEqual(2, layout.roomCounts["A"]);
    }

    [Test]
    public void RemovingARoomTakesTheOtherHalfOfItsDoors()
    {
        var layout = Playable(out var start, out var itemRoom);

        LayoutAuthoring.Remove(layout, itemRoom);

        Assert.IsEmpty(start.exits);
    }

    [Test]
    public void MovingKeepsDoorsThatStillLineUpAndDropsTheRest()
    {
        var layout = SmallLayout();

        //a 1x2 with a left door on each row
        var tall = new RoomInfo { sceneName = "Tall", size = new Int2D(1, 2), traversalLimitations = new TraversalLimitations() };
        tall.possibleExits.Add(new ExitLimitations { localGridPosition = new Int2D(0, 0), direction = Direction.Left });
        tall.possibleExits.Add(new ExitLimitations { localGridPosition = new Int2D(0, 1), direction = Direction.Left });

        var column = LayoutAuthoring.Place(layout, tall, new Int2D(4, 4), 1);
        var hub = LayoutAuthoring.Place(layout, Info("Hub", RoomType.None, Direction.Right), new Int2D(3, 3), 2);
        Assert.IsTrue(LayoutAuthoring.TryConnect(layout, hub, DoorOf(hub, Direction.Right), out _));

        var gate = new TraversalRequirements(hub.exits[0].toExit) { requiredDamageType = DamageType.Explosive };
        hub.exits[0].toExit = gate;

        Assert.IsFalse(LayoutAuthoring.Move(layout, hub, new Int2D(4, 3)), "onto another room");

        Assert.IsTrue(LayoutAuthoring.Move(layout, hub, new Int2D(3, 4)));
        Assert.AreEqual(1, hub.exits.Count, "still meets the column, one row up");
        Assert.AreSame(gate, hub.exits[0].toExit, "and keeps the gate it had");
        Assert.AreEqual(new Int2D(0, 1), column.exits.Single().localGridPosition, "the column's old door went with it");

        Assert.IsTrue(LayoutAuthoring.Move(layout, hub, new Int2D(2, 4)));
        Assert.IsEmpty(hub.exits);
        Assert.IsEmpty(column.exits);
    }

    [Test]
    public void MinimalRequirementsAreAlwaysCarriableByTheDoorTheyCameFrom()
    {
        var limitations = new[]
        {
            new TraversalLimitations { supportedDamageTypes = ~(DamageType)0 },
            new TraversalLimitations { supportedDamageTypes = DamageType.Explosive, requiredJumpHeight = 9 },
            new TraversalLimitations { supportedDamageTypes = DamageType.Generic, requiresGroundedSmallGaps = true },
            new TraversalLimitations { supportedDamageTypes = 0, requiresShotIgnoresTerrain = true },
            new TraversalLimitations { supportedDamageTypes = DamageType.Generic, supportsPhaseThroughWalls = true },
        };

        foreach (var limitation in limitations)
        {
            var requirements = LayoutAuthoring.MinimalRequirements(limitation);
            Assert.IsTrue(limitation.CanSatisfyRequirements(requirements), limitation.ToString());
        }

        Assert.AreEqual(DamageType.Generic, LayoutAuthoring.MinimalRequirements(limitations[0]).requiredDamageType);
        Assert.AreEqual(DamageType.Explosive, LayoutAuthoring.MinimalRequirements(limitations[1]).requiredDamageType,
            "a door that only opens to explosives has to demand them");
        Assert.IsFalse(LayoutAuthoring.MinimalRequirements(limitations[4]).requiresPhaseThroughWalls,
            "merely supported is left off");
    }

    [Test]
    public void TheSmallestFinishableLayoutHasNoErrors()
    {
        var layout = Playable(out _, out _);

        var errors = Errors(layout);

        Assert.IsEmpty(errors, string.Join("\n", errors));
    }

    [Test]
    public void AMissingStartRoomIsAnError()
    {
        var layout = Playable(out var start, out _);
        start.isStartingRoom = false;
        layout.startingPosition = Int2D.negOne;

        StringAssert.Contains("No starting room", string.Join("\n", Errors(layout)));
    }

    [Test]
    public void AGateTheDoorWasNeverAuthoredForIsAnError()
    {
        var layout = Playable(out var start, out _);
        start.exits[0].toExit = new TraversalRequirements { minEffectiveJumpHeight = 100, maxEffectiveJumpHeight = 100 };

        var errors = string.Join("\n", Errors(layout));

        StringAssert.Contains("not authored to carry", errors);
        StringAssert.Contains("cannot be reached", errors, "and the jump nobody has cuts off the item room");
    }

    [Test]
    public void AOneSidedDoorIsAnError()
    {
        var layout = Playable(out _, out var itemRoom);
        itemRoom.exits.Clear();

        StringAssert.Contains("one-sided", string.Join("\n", Errors(layout)));
    }

    [Test]
    public void AnItemNoRoomHoldsIsAnError()
    {
        var layout = Playable(out _, out _);
        layout.itemOrder.Add(MajorItem.Dash);
        layout.traversalCapabilities.Add(Caps(20));

        StringAssert.Contains("Dash is in the item order but no room holds it", string.Join("\n", Errors(layout)));
    }

    [Test]
    public void StampingMakesExpectationsMatchTheWalk()
    {
        var layout = Playable(out _, out var itemRoom);
        itemRoom.expectedCapabilitiesIndex = 1;

        LayoutAuthoringValidation.Validate(layout, out var reachability);
        var changed = LayoutAuthoring.StampExpectedCapabilities(layout, reachability);

        Assert.AreEqual(1, changed);
        Assert.AreEqual(0, itemRoom.expectedCapabilitiesIndex);
    }

    /// <summary>
    /// A json round trip in the save format keeps the grid, the doors and the item order.
    /// </summary>
    [Test]
    public void ALayoutSurvivesTheSaveFormat()
    {
        var layout = Playable(out _, out _);
        LayoutAuthoring.Finish(layout);

        var json = JsonConvert.SerializeObject(layout, Formatting.None, JsonSettings.write);
        var loaded = JsonConvert.DeserializeObject<RoomLayout>(json, JsonSettings.write);

        Assert.AreEqual(2, loaded.roomAbstracts.Count);
        Assert.AreSame(loaded.roomAbstracts[1], loaded.GetRoomAtPositon(new Int2D(3, 4)));
        Assert.IsEmpty(Errors(loaded), string.Join("\n", Errors(loaded)));
        Assert.AreEqual(1, loaded.Explore().finalCapabilityIndex);
    }

    /// <summary>
    /// Generated layouts, round-tripped through json, have no validator errors.
    /// </summary>
    [Test]
    public void GeneratedLayoutsPassTheBuilderValidator([Values(1, 2, 3, 4, 5)] int seed)
    {
        RoomLayout layout;
        List<LayoutIssue> issues;
        var previous = UnityEngine.Debug.unityLogger.logEnabled;
        try
        {
            UnityEngine.Debug.unityLogger.logEnabled = false;
            var generated = new LayoutGenerator().GenerateStandardLayout(seed);
            var json = JsonConvert.SerializeObject(generated, Formatting.None, JsonSettings.write);
            layout = JsonConvert.DeserializeObject<RoomLayout>(json, JsonSettings.write);
            issues = LayoutAuthoringValidation.Validate(layout, out _);
        }
        finally
        {
            UnityEngine.Debug.unityLogger.logEnabled = previous;
        }

        var errors = issues.Where(i => i.severity == LayoutIssueSeverity.Error).ToList();
        Assert.IsEmpty(errors, $"seed {seed} [{layout.password}]:\n" + string.Join("\n", errors.Take(15)));
    }

    [Test]
    public void ReRollOffersOnlyScenesThatKeepEveryJoinedDoor()
    {
        var layout = Playable(out var start, out _);
        var both = Info("Both", RoomType.StartingRoom, Direction.Right, Direction.Up);
        var wrongSide = Info("WrongSide", RoomType.StartingRoom, Direction.Left);
        var otherType = Info("OtherType", RoomType.None, Direction.Right);
        var demanding = Info("Demanding", RoomType.StartingRoom, Direction.Right, Direction.Up);
        demanding.requiredExits.Add(demanding.possibleExits[1]);

        var alternatives = LayoutAuthoring.Alternatives(layout, start,
            new[] { start.assignedRoomInfo, both, wrongSide, otherType, demanding });

        CollectionAssert.AreEqual(new[] { both }, alternatives,
            "not itself, not one without the joined door, not another room type, not one needing an unjoined door");
    }

    [Test]
    public void ReRollKeepsTheRoomsPlaceAndDoors()
    {
        var layout = Playable(out var start, out var itemRoom);
        var both = Info("Both", RoomType.StartingRoom, Direction.Right, Direction.Up);

        LayoutAuthoring.Reassign(layout, start, both);

        Assert.AreSame(both, start.assignedRoomInfo);
        Assert.AreSame(start, layout.GetRoomAtPositon(new Int2D(2, 4)));
        Assert.AreSame(itemRoom.exits[0], layout.GetConnectedExit(start.exits[0]));
        Assert.IsFalse(layout.roomCounts.ContainsKey("Start"));
        Assert.AreEqual(1, layout.roomCounts["Both"]);
        Assert.IsEmpty(Errors(layout), string.Join("\n", Errors(layout)));
    }

    /// <summary>Two open 1x1s from the real catalogue, far apart, joined only by what ConnectRooms places.</summary>
    [Test]
    public void ConnectFillsTheGapWithAWalkableRoute([Values(1, 2, 3)] int seed)
    {
        var open = RoomCatalog.Load(null)[EnvironmentType.Cave].generalRoomInfos
            .First(i => i.size == new Int2D(1, 1) && i.HasAllPossibleExitsForSize() && i.requiredExits.Count == 0 &&
                        i.traversalPaths.Count == 0);

        var layout = LayoutAuthoring.NewLayout(24, 12);
        layout.traversalCapabilities = new List<TraversalCapabilities> { Caps() };
        var from = LayoutAuthoring.Place(layout, open, new Int2D(3, 6), 1);
        var to = LayoutAuthoring.Place(layout, open, new Int2D(15, 6), 2);
        LayoutAuthoring.SetStartingRoom(layout, from);

        LayoutPathFilling.ConnectResult result;
        var previous = UnityEngine.Debug.unityLogger.logEnabled;
        try
        {
            UnityEngine.Debug.unityLogger.logEnabled = false;
            result = LayoutPathFilling.ConnectRooms(layout, RoomCatalog.Load(null), from, to, new MicrosoftRandom(seed));
        }
        finally
        {
            UnityEngine.Debug.unityLogger.logEnabled = previous;
        }

        Assert.AreEqual(LayoutPathFilling.ConnectResult.Connected, result);
        Assert.Greater(layout.roomAbstracts.Count, 2, "rooms were placed between them");
        Assert.GreaterOrEqual(layout.Explore().FirstReachedAt(to), 0, "and the far room can be walked to");

        var broken = Errors(layout).Where(i => i.message.Contains("one-sided") || i.message.Contains("onto nothing") ||
                                               i.message.Contains("not authored")).ToList();
        Assert.IsEmpty(broken, string.Join("\n", broken));
    }

    [Test]
    public void FinishFlagsDoorsIntoHeat()
    {
        var layout = Playable(out var start, out var itemRoom);
        itemRoom.environmentalEffect = EnvironmentalEffect.Heat;

        LayoutAuthoring.Finish(layout);

        Assert.IsTrue(start.exits[0].toHeatRoom);
        Assert.IsFalse(itemRoom.exits[0].toHeatRoom);
        CollectionAssert.AreEqual(
            new[] { EnvironmentType.Surface, EnvironmentType.BeastGuts, EnvironmentType.Glitch },
            layout.environmentOrder);
    }
}
