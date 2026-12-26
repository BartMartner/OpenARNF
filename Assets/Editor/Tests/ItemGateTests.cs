using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Item rooms with a gate in front of the item: how they are filed, saved and validated, and that the
/// generator only uses them for bonus items the player can see before they can take.
/// </summary>
[TestFixture]
public class ItemGateTests
{
    private const DamageType AnyShot = DamageType.Explosive | DamageType.Fire | DamageType.Electric;

    private static TraversalCapabilities Caps(float jump = Constants.startingMaxJumpHeight,
        DamageType damage = DamageType.Generic, bool gaps = false) => new TraversalCapabilities
    {
        damageTypes = damage,
        baseJumpHeight = jump,
        jumps = 1,
        canTraverseGroundedSmallGaps = gaps,
        lastGainedAffordance = new TraversalRequirements(),
    };

    private static RoomInfo ItemRoom(TraversalLimitations gate) => new RoomInfo
    {
        sceneName = "Gated",
        environmentType = EnvironmentType.Cave,
        size = new Int2D(1, 1),
        roomType = RoomType.ItemRoom,
        traversalLimitations = new TraversalLimitations(),
        itemGate = gate,
    };

    [Test]
    public void OnlyWhatANewPlayerCannotDoIsAGate()
    {
        Assert.IsFalse(ItemGates.IsGate(null));
        Assert.IsFalse(ItemGates.IsGate(new TraversalLimitations()));
        Assert.IsFalse(ItemGates.IsGate(new TraversalLimitations { requiredJumpHeight = 6 }));
        Assert.IsTrue(ItemGates.IsGate(new TraversalLimitations { requiredJumpHeight = 9 }));
        Assert.IsTrue(ItemGates.IsGate(new TraversalLimitations { requiresGroundedSmallGaps = true }));
        Assert.IsTrue(ItemGates.IsGate(new TraversalLimitations { supportedDamageTypes = AnyShot }));
    }

    [Test]
    public void AGatedRoomIsFiledOnItsOwn()
    {
        var gated = ItemRoom(new TraversalLimitations { requiresGroundedSmallGaps = true });
        gated.minorItemLocations.Add(new MinorItemSpawnInfo());

        var lists = RoomCatalog.Sort(new[] { gated }, null)[EnvironmentType.Cave];

        CollectionAssert.Contains(lists.gatedItemRoomInfos, gated);
        CollectionAssert.IsEmpty(lists.majorItemRoomInfos);
        CollectionAssert.IsEmpty(lists.minorItemRoomInfos);
        CollectionAssert.Contains(lists.AllRoomInfos(), gated);
    }

    [Test]
    public void TheGateIsWrittenOnlyForGatedRooms()
    {
        var gate = new TraversalLimitations { requiredJumpHeight = 9 };
        var gated = JsonConvert.SerializeObject(ItemRoom(gate), JsonSettings.write);
        var open = JsonConvert.SerializeObject(ItemRoom(new TraversalLimitations()), JsonSettings.write);

        Assert.AreEqual(9, JsonConvert.DeserializeObject<RoomInfo>(gated, JsonSettings.read).itemGate.requiredJumpHeight);
        StringAssert.DoesNotContain("itmGt", open);
        StringAssert.DoesNotContain("hasItemGate", gated);
    }

    [Test]
    public void ARolledGateSurvivesASave()
    {
        var room = new RoomAbstract(ItemRoom(new TraversalLimitations { supportedDamageTypes = AnyShot }), Int2D.zero)
        {
            itemGateRequirements = new TraversalRequirements { requiredDamageType = DamageType.Fire },
        };

        var json = JsonConvert.SerializeObject(room, JsonSettings.write);
        var loaded = JsonConvert.DeserializeObject<RoomAbstract>(json, JsonSettings.read);

        Assert.AreEqual(DamageType.Fire, loaded.itemGateRequirements.requiredDamageType);
        Assert.AreEqual(DamageType.Fire, new RoomAbstract(room).itemGateRequirements.requiredDamageType);
    }

    [Test]
    public void LocksAreShutOnArrivalAndOpenLater()
    {
        var capabilities = new List<TraversalCapabilities>
        {
            Caps(),
            Caps(damage: DamageType.Generic | DamageType.Explosive),
            Caps(damage: DamageType.Generic | DamageType.Explosive | DamageType.Fire),
            Caps(damage: DamageType.Generic | AnyShot),
        };
        var gate = new TraversalLimitations { supportedDamageTypes = AnyShot };

        DamageType[] Rolls(int arrival, int max) =>
            ItemGates.Locks(gate, capabilities, arrival, max).Select(l => l.requiredDamageType).ToArray();

        CollectionAssert.AreEquivalent(new[] { DamageType.Explosive, DamageType.Fire, DamageType.Electric }, Rolls(0, 3));
        CollectionAssert.AreEquivalent(new[] { DamageType.Fire, DamageType.Electric }, Rolls(1, 3));
        CollectionAssert.AreEquivalent(new[] { DamageType.Fire }, Rolls(1, 2));
        CollectionAssert.IsEmpty(Rolls(3, 3));
    }

    [Test]
    public void TheValidatorChecksTheGate()
    {
        var layout = LayoutAuthoring.NewLayout(8, 8);
        var room = LayoutAuthoring.Place(layout, ItemRoom(new TraversalLimitations { requiredJumpHeight = 9 }), new Int2D(2, 4), 1);
        room.majorItem = MajorItem.BounceBolt;
        layout.itemOrder = new List<MajorItem> { MajorItem.DoubleJump };

        List<LayoutIssue> GateIssues() => LayoutAuthoringValidation.Validate(layout, out _)
            .Where(i => i.message.Contains("item gate")).ToList();

        layout.traversalCapabilities = new List<TraversalCapabilities> { Caps(), Caps(13) };
        CollectionAssert.IsEmpty(GateIssues());

        layout.traversalCapabilities = new List<TraversalCapabilities> { Caps(), Caps(gaps: true) };
        Assert.AreEqual(LayoutIssueSeverity.Error, GateIssues().Single().severity);

        layout.traversalCapabilities = new List<TraversalCapabilities> { Caps(13), Caps(13) };
        Assert.AreEqual(LayoutIssueSeverity.Warning, GateIssues().Single().severity);

        layout.traversalCapabilities = new List<TraversalCapabilities> { Caps(), Caps(13) };
        room.majorItem = MajorItem.DoubleJump;
        Assert.AreEqual(LayoutIssueSeverity.Error, GateIssues().Single().severity);
    }

    /// <summary>Adds a jump, a small gap and a damage type version of an ordinary item room to every environment.</summary>
    private static LayoutGenerator GeneratorWithGatedRooms()
    {
        var generator = new LayoutGenerator();
        generator.Initialize(null);

        var gates = new[]
        {
            new TraversalLimitations { requiredJumpHeight = 9 },
            new TraversalLimitations { requiresGroundedSmallGaps = true },
            new TraversalLimitations { supportedDamageTypes = AnyShot },
        };

        foreach (var lists in generator.roomInfos.Values)
        {
            var source = lists.majorItemRoomInfos.FirstOrDefault();
            if (source == null) continue;

            for (var i = 0; i < gates.Length; i++)
            {
                var copy = JsonConvert.DeserializeObject<RoomInfo>(JsonConvert.SerializeObject(source, JsonSettings.write), JsonSettings.read);
                copy.sceneName += "Gated" + i;
                copy.itemGate = gates[i];
                lists.gatedItemRoomInfos.Add(copy);
            }
        }

        return generator;
    }

    [Test]
    public void GeneratedGatedRoomsHoldBonusItemsLockedOnArrival()
    {
        var previous = Debug.unityLogger.logEnabled;
        var layouts = new List<RoomLayout>();
        try
        {
            Debug.unityLogger.logEnabled = false;
            var generator = GeneratorWithGatedRooms();
            for (var seed = 1; seed <= 40; seed++) layouts.Add(generator.GenerateStandardLayout(seed));
        }
        finally
        {
            Debug.unityLogger.logEnabled = previous;
        }

        var bonusRooms = 0;
        var gatedRooms = 0;
        var passThroughs = 0;
        var problems = new List<string>();

        foreach (var layout in layouts)
        {
            LayoutReachabilityTests.AssertPlayable(layout, $"seed {layout.seed}");
            var reachability = layout.Explore();
            bonusRooms += layout.bonusItemsAdded.Count;

            foreach (var room in layout.roomAbstracts.Where(r => r.assignedRoomInfo.hasItemGate))
            {
                gatedRooms++;
                if (room.exits.Count > 1) passThroughs++;
                var label = $"seed {layout.seed} {room.assignedRoomInfo.sceneName} {room.gridPosition}";
                if (!layout.bonusItemsAdded.Contains(room.majorItem)) problems.Add($"{label} holds {room.majorItem}");

                foreach (var door in room.exits)
                {
                    var next = layout.GetRoomAtPositon(door.TargetPosition());
                    var index = next.GetExpectedCapabilitiesIndex(next.GetLocalPosition(door.TargetPosition()));
                    if (index == room.expectedCapabilitiesIndex) continue;

                    //SmartConnectRooms may join another stretch of the run, but only behind a lock
                    var earlier = layout.traversalCapabilities[Mathf.Min(index, room.expectedCapabilitiesIndex)];
                    if (door.toExit.CapabilitiesSufficient(earlier) &&
                        layout.grid.ConnectedExit(door).toExit.CapabilitiesSufficient(earlier))
                        problems.Add($"{label} opens at {room.expectedCapabilitiesIndex}, joined with no lock to {next.assignedRoomInfo.sceneName} at {index}");
                }

                var reachedAt = reachability.FirstReachedAt(room);
                var opensAt = ItemGates.OpensAt(room.assignedRoomInfo.itemGate, room.itemGateRequirements, layout.traversalCapabilities);
                if (opensAt <= reachedAt) problems.Add($"{label} reached at {reachedAt}, gate opens at {opensAt}");
            }
        }

        Assert.IsEmpty(problems, string.Join("\n", problems));
        var byEnvironment = layouts
            .SelectMany(l => l.roomAbstracts.Where(r => l.bonusItemsAdded.Contains(r.majorItem)))
            .GroupBy(r => r.assignedRoomInfo.environmentType)
            .Select(g => $"{g.Key} {g.Count(r => r.assignedRoomInfo.hasItemGate)}/{g.Count()}");
        Debug.Log($"[item gates] {gatedRooms} of {bonusRooms} bonus items are in gated rooms, {passThroughs} of them pass-throughs: {string.Join(", ", byEnvironment)}");
        Assert.That(passThroughs, Is.GreaterThan(gatedRooms / 3), $"{passThroughs} of {gatedRooms} are pass-throughs");
        Assert.That((float)gatedRooms / bonusRooms, Is.InRange(0.3f, 0.7f), $"{gatedRooms} of {bonusRooms}");
    }
}
