using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// Unit tests for the movement rules a layout validator rests on: surviving a room's environment, and
/// getting across a room that a traversal path splits in two.
///
/// All synthetic - no generation, no Resources - so a failure points at the rule rather than at a seed.
/// </summary>
[TestFixture]
public class LayoutTraversalTests
{
    private static TraversalCapabilities Caps(EnvironmentalEffect resistance = EnvironmentalEffect.None,
        bool phaseThroughWalls = false)
    {
        return new TraversalCapabilities
        {
            damageTypes = DamageType.Generic,
            baseJumpHeight = Constants.startingMaxJumpHeight,
            jumps = 1,
            environmentalResistance = resistance,
            canPhaseThroughWalls = phaseThroughWalls,
            lastGainedAffordance = new TraversalRequirements(),
        };
    }

    private static TraversalPathPoint Cells(int minX, int minY, int maxX, int maxY) =>
        new TraversalPathPoint
        {
            minGridPosition = new Int2D(minX, minY),
            maxGridPosition = new Int2D(maxX, maxY),
        };

    /// <summary>A 1x2 room split by a traversal path: cell (0,0) below, (0,1) above.</summary>
    private static RoomAbstract SplitRoom(bool reciprocal, TraversalRequirements chosenRequirements,
        EnvironmentalEffect effect = EnvironmentalEffect.None)
    {
        var info = new RoomInfo { sceneName = "Split", size = new Int2D(1, 2) };
        info.traversalPaths.Add(new TraversalPath
        {
            from = Cells(0, 0, 0, 0),
            to = Cells(0, 1, 0, 1),
            reciprocal = reciprocal,
            limitations = new TraversalLimitations(),
        });

        var room = new RoomAbstract(info, new Int2D(0, 1)) { environmentalEffect = effect };
        if (chosenRequirements != null)
        {
            room.traversalPathRequirements.Add(chosenRequirements);
        }

        return room;
    }

    private static RoomAbstract PlainRoom(EnvironmentalEffect effect = EnvironmentalEffect.None)
    {
        var info = new RoomInfo { sceneName = "Plain", size = new Int2D(2, 2) };
        return new RoomAbstract(info, new Int2D(0, 1)) { environmentalEffect = effect };
    }

    private static readonly Int2D Below = new Int2D(0, 0);
    private static readonly Int2D Above = new Int2D(0, 1);

    // ---- RegionOf --------------------------------------------------------------------------------

    [Test]
    public void RegionOf_RoomWithoutATraversalPath_IsAllOneRegion()
    {
        var room = PlainRoom();

        Assert.AreEqual(TraversalRegion.Whole, room.TraversalRegionAt(new Int2D(0, 0)));
        Assert.AreEqual(TraversalRegion.Whole, room.TraversalRegionAt(new Int2D(1, 1)));
    }

    [Test]
    public void RegionOf_SplitsTheRoomAcrossTheTraversalPath()
    {
        var room = SplitRoom(reciprocal: true, chosenRequirements: null);

        Assert.AreEqual(TraversalRegion.From, room.TraversalRegionAt(Below));
        Assert.AreEqual(TraversalRegion.To, room.TraversalRegionAt(Above));
    }

    /// <summary>
    /// Surface1x2IgnoreTerrain02 lists the same cell as both sides, leaving the room's other cell in
    /// neither. Rather than guess, that cell reports Unassigned and moves freely - and
    /// HasPartitioningTraversalPath is what flags the data.
    /// </summary>
    [Test]
    public void RegionOf_CellInNeitherSide_IsUnassigned()
    {
        var info = new RoomInfo { sceneName = "Malformed", size = new Int2D(1, 2) };
        info.traversalPaths.Add(new TraversalPath
        {
            from = Cells(0, 0, 0, 0),
            to = Cells(0, 0, 0, 0),
            reciprocal = true,
            limitations = new TraversalLimitations(),
        });
        var room = new RoomAbstract(info, new Int2D(0, 1));

        Assert.AreEqual(TraversalRegion.From, room.TraversalRegionAt(Below),
            "a cell listed on both sides counts as the near side");
        Assert.AreEqual(TraversalRegion.Unassigned, room.TraversalRegionAt(Above));
    }

    // ---- CanEnterRoom ----------------------------------------------------------------------------

    [Test]
    public void CanEnterRoom_NoEffect_IsAlwaysEnterable()
    {
        Assert.IsTrue(PlainRoom().CanBeEnteredWith(Caps()));
    }

    [TestCase(EnvironmentalEffect.Heat)]
    [TestCase(EnvironmentalEffect.Darkness)]
    [TestCase(EnvironmentalEffect.Confusion)]
    public void CanEnterRoom_HazardousEffects_NeedTheMatchingResistance(EnvironmentalEffect effect)
    {
        var room = PlainRoom(effect);

        Assert.IsFalse(room.CanBeEnteredWith(Caps()), $"{effect} should gate the room");
        Assert.IsTrue(room.CanBeEnteredWith(Caps(resistance: effect)));
    }

    /// <summary>
    /// The player swims into a water room without the resistance; what holds them back is a jump above their
    /// water jump height, which the room's door and path requirements carry.
    /// </summary>
    [Test]
    public void CanEnterRoom_Underwater_IsEnterableWithoutTheResistance()
    {
        Assert.IsTrue(PlainRoom(EnvironmentalEffect.Underwater).CanBeEnteredWith(Caps()));
    }

    /// <summary>
    /// Darkness is the reason this reads environmentalEffect rather than the exit flags: there is no
    /// toDarkRoom flag, so a flag-based gate would walk straight into dark rooms.
    /// </summary>
    [Test]
    public void CanEnterRoom_Darkness_IsGatedDespiteHavingNoExitFlag()
    {
        Assert.IsFalse(PlainRoom(EnvironmentalEffect.Darkness).CanBeEnteredWith(Caps()));
    }

    [Test]
    public void CanEnterRoom_CosmeticEffects_DoNotGate()
    {
        //Fog, Strobe and Pulse are not in Constants.traversalEnvEffects
        Assert.IsTrue(PlainRoom(EnvironmentalEffect.Fog).CanBeEnteredWith(Caps()));
        Assert.IsTrue(PlainRoom(EnvironmentalEffect.Strobe).CanBeEnteredWith(Caps()));
    }

    [Test]
    public void CanEnterRoom_MultipleEffects_NeedAllOfTheirResistances()
    {
        var room = PlainRoom(EnvironmentalEffect.Heat | EnvironmentalEffect.Darkness);

        Assert.IsFalse(room.CanBeEnteredWith(Caps(EnvironmentalEffect.Heat)));
        Assert.IsTrue(room.CanBeEnteredWith(
            Caps(EnvironmentalEffect.Heat | EnvironmentalEffect.Darkness)));
    }

    // ---- CanMoveWithinRoom -----------------------------------------------------------------------

    [Test]
    public void CanMoveWithinRoom_WithinOneRegion_IsFree()
    {
        var room = SplitRoom(reciprocal: false,
            chosenRequirements: new TraversalRequirements { requiresPhaseThroughWalls = true });

        Assert.IsTrue(room.CanMoveWithin(Below, Below, Caps()));
    }

    [Test]
    public void CanMoveWithinRoom_RoomWithNoTraversalPath_IsFree()
    {
        var room = PlainRoom();

        Assert.IsTrue(room.CanMoveWithin(new Int2D(0, 0), new Int2D(1, 1), Caps()));
    }

    [Test]
    public void CanMoveWithinRoom_AcrossThePath_NeedsTheChosenRequirement()
    {
        var room = SplitRoom(reciprocal: true,
            chosenRequirements: new TraversalRequirements { requiresPhaseThroughWalls = true });

        Assert.IsFalse(room.CanMoveWithin(Below, Above, Caps()));
        Assert.IsTrue(room.CanMoveWithin(Below, Above, Caps(phaseThroughWalls: true)));
    }

    /// <summary>
    /// A one-way path costs the ability going From -> To and nothing coming back: you need the jump to get
    /// to the top of the room, but you can always drop back down. Modelling the reverse as blocked strands
    /// the search two rooms in - which is exactly what it did before this was pinned down.
    /// </summary>
    [Test]
    public void CanMoveWithinRoom_NonReciprocalPath_IsFreeInReverse()
    {
        var room = SplitRoom(reciprocal: false,
            chosenRequirements: new TraversalRequirements { requiresPhaseThroughWalls = true });

        Assert.IsFalse(room.CanMoveWithin(Below, Above, Caps()), "from -> to still costs the ability");
        Assert.IsTrue(room.CanMoveWithin(Above, Below, Caps()), "to -> from is free");
    }

    [Test]
    public void CanMoveWithinRoom_ReciprocalPath_CrossesBothWays()
    {
        var room = SplitRoom(reciprocal: true, chosenRequirements: new TraversalRequirements());

        Assert.IsTrue(room.CanMoveWithin(Below, Above, Caps()));
        Assert.IsTrue(room.CanMoveWithin(Above, Below, Caps()));
    }

    // ---- CanCrossTraversalPath ------------------------------------------------------------------
    // Called directly, because these branches are not reachable through CanMoveWithin with a
    // well-formed room.

    [Test]
    public void CanCrossTraversalPath_SameRegion_IsAlwaysFree()
    {
        var room = SplitRoom(reciprocal: false,
            chosenRequirements: new TraversalRequirements { requiresPhaseThroughWalls = true });

        Assert.IsTrue(room.CanCrossTraversalPath(TraversalRegion.To, TraversalRegion.To, Caps()));
    }

    /// <summary>
    /// A cell the path does not account for costs nothing to move across, in either direction - the room
    /// data does not say what gating would apply, so the validator does not invent one.
    /// </summary>
    [Test]
    public void CanCrossTraversalPath_UnassignedRegion_IsUngated()
    {
        var room = SplitRoom(reciprocal: false,
            chosenRequirements: new TraversalRequirements { requiresPhaseThroughWalls = true });

        Assert.IsTrue(room.CanCrossTraversalPath(TraversalRegion.Unassigned, TraversalRegion.To, Caps()));
        Assert.IsTrue(room.CanCrossTraversalPath(TraversalRegion.To, TraversalRegion.Unassigned, Caps()));
    }

    [Test]
    public void CanCrossTraversalPath_WholeRegion_IsUngated()
    {
        var room = SplitRoom(reciprocal: false,
            chosenRequirements: new TraversalRequirements { requiresPhaseThroughWalls = true });

        Assert.IsTrue(room.CanCrossTraversalPath(TraversalRegion.Whole, TraversalRegion.To, Caps()));
        Assert.IsTrue(room.CanCrossTraversalPath(TraversalRegion.From, TraversalRegion.Whole, Caps()));
    }

    /// <summary>
    /// A room whose requirements were never assigned falls back to what the room supports at all. Reached
    /// when validating a layout mid-generation, before AddTraversalPathIfNeeded has run for that room.
    /// </summary>
    [Test]
    public void CanCrossTraversalPath_NoChosenRequirement_FallsBackToTheRoomsLimitations()
    {
        var info = new RoomInfo { sceneName = "Unassigned", size = new Int2D(1, 2) };
        info.traversalPaths.Add(new TraversalPath
        {
            from = Cells(0, 0, 0, 0),
            to = Cells(0, 1, 0, 1),
            reciprocal = true,
            limitations = new TraversalLimitations { requiresPhaseThroughWalls = true },
        });
        var room = new RoomAbstract(info, new Int2D(0, 1));

        Assert.IsEmpty(room.traversalPathRequirements, "precondition: generation never assigned one");
        Assert.IsFalse(room.CanCrossTraversalPath(TraversalRegion.From, TraversalRegion.To, Caps()));
        Assert.IsTrue(room.CanCrossTraversalPath(TraversalRegion.From, TraversalRegion.To,
            Caps(phaseThroughWalls: true)));
    }

    /// <summary>A null entry in the requirements list means no gate, not an impassable room.</summary>
    [Test]
    public void CanCrossTraversalPath_NullChosenRequirement_IsUngated()
    {
        var room = SplitRoom(reciprocal: true, chosenRequirements: null);
        room.traversalPathRequirements.Add(null);

        Assert.IsTrue(room.CanCrossTraversalPath(TraversalRegion.From, TraversalRegion.To, Caps()));
    }

    /// <summary>
    /// A reciprocal path costs the ability in both directions; a one-way path only going From -> To.
    /// </summary>
    [Test]
    public void CanCrossTraversalPath_ReciprocalCostsTheAbilityBothWays_OneWayDoesNot()
    {
        var gate = new TraversalRequirements { requiresPhaseThroughWalls = true };

        var reciprocal = SplitRoom(reciprocal: true, chosenRequirements: gate);
        Assert.IsFalse(reciprocal.CanCrossTraversalPath(TraversalRegion.To, TraversalRegion.From, Caps()),
            "reciprocal: coming back costs the same");

        var oneWay = SplitRoom(reciprocal: false, chosenRequirements: gate);
        Assert.IsTrue(oneWay.CanCrossTraversalPath(TraversalRegion.To, TraversalRegion.From, Caps()),
            "one-way: coming back is free");
        Assert.IsFalse(oneWay.CanCrossTraversalPath(TraversalRegion.From, TraversalRegion.To, Caps()),
            "one-way: going the gated way still costs the ability");
    }

    // ---- HasPartitioningTraversalPath ------------------------------------------------------------

    [Test]
    public void HasPartitioningTraversalPath_SidesCoveringEveryCellExactlyOnce_IsWellFormed()
    {
        var info = new RoomInfo { sceneName = "Good", size = new Int2D(1, 2) };
        info.traversalPaths.Add(new TraversalPath { from = Cells(0, 0, 0, 0), to = Cells(0, 1, 0, 1) });

        Assert.IsTrue(info.HasPartitioningTraversalPath());
    }

    [Test]
    public void HasPartitioningTraversalPath_OverlappingSides_IsNot()
    {
        var info = new RoomInfo { sceneName = "Overlap", size = new Int2D(1, 2) };
        info.traversalPaths.Add(new TraversalPath { from = Cells(0, 0, 0, 0), to = Cells(0, 0, 0, 0) });

        Assert.IsFalse(info.HasPartitioningTraversalPath());
    }

    [Test]
    public void HasPartitioningTraversalPath_CellsInNeitherSide_IsNot()
    {
        var info = new RoomInfo { sceneName = "Gap", size = new Int2D(1, 3) };
        info.traversalPaths.Add(new TraversalPath { from = Cells(0, 0, 0, 0), to = Cells(0, 1, 0, 1) });

        Assert.IsFalse(info.HasPartitioningTraversalPath(), "(0,2) is on neither side");
    }

    [Test]
    public void HasPartitioningTraversalPath_RoomWithoutAPath_IsNot()
    {
        Assert.IsFalse(new RoomInfo { sceneName = "Plain", size = new Int2D(2, 2) }.HasPartitioningTraversalPath());
    }

    /// <summary>
    /// The real room data should be well formed. This is the check that caught
    /// Surface1x2IgnoreTerrain02 listing the same cell as both sides of its path.
    /// </summary>
    [Test]
    public void HasPartitioningTraversalPath_EveryShippedRoomWithAPath_IsWellFormed()
    {
        var catalog = RoomCatalog.Load(null);
        var malformed = new List<string>();

        foreach (var lists in catalog.Values)
        {
            foreach (var info in lists.AllRoomInfos())
            {
                if (info.traversalPaths is not { Count: > 0 }) continue;
                if (!info.HasPartitioningTraversalPath())
                {
                    malformed.Add(info.sceneName);
                }
            }
        }

        CollectionAssert.IsEmpty(malformed,
            "these rooms have a traversal path that does not split the room in two: " +
            string.Join(", ", malformed));
    }
}
