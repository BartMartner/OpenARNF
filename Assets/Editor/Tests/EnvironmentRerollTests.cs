using System.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

/// <summary>
/// Clearing and re-rolling one environment's region of a generated map: the rest of the map is untouched, the
/// new region is cut off from it, and undo brings the old one back.
/// </summary>
[TestFixture]
public class EnvironmentRerollTests
{
    private static readonly int[] ForestSewersFactory = { EnvironmentSlots.Second, EnvironmentSlots.Second, EnvironmentSlots.First };

    private static MapMakerSession Generated(GameMode mode, string patternName, int[] choices, int seed)
    {
        LogAssert.ignoreFailingMessages = true;
        var session = MapMakerSession.FromResources();
        var patterns = MapMakerSession.Patterns(mode);
        var pattern = patternName == null ? patterns[0] : patterns.First(p => p.name == patternName);
        var order = session.RollItemOrder(pattern, seed);
        Assert.IsTrue(session.Generate(mode, pattern, order, choices, seed, out var error), error?.ToString());
        return session;
    }

    private static string Key(RoomAbstract room) => room.assignedRoomInfo.sceneName + " " + room.gridPosition;

    [Test]
    public void GeneratedMapsRememberTheirPatternAndChoices()
    {
        var session = Generated(GameMode.Normal, "Pattern2", ForestSewersFactory, 11);
        var pattern = EnvironmentReroll.FindPattern(session.layout);
        Assert.AreEqual("Pattern2", pattern.name);
        CollectionAssert.AreEqual(ForestSewersFactory, EnvironmentReroll.DetectChoices(session.layout, pattern));
    }

    [Test]
    public void MegaMapSwapsAreDetectedFromWhereTheRoomsAre()
    {
        var swapped = new[] { EnvironmentSlots.Second, EnvironmentSlots.First, EnvironmentSlots.Second };
        var session = Generated(GameMode.MegaMap, null, swapped, 12);
        CollectionAssert.AreEqual(swapped, EnvironmentReroll.DetectChoices(session.layout, EnvironmentReroll.FindPattern(session.layout)));
    }

    [Test]
    public void BlankMapsCannotReRoll()
    {
        var session = MapMakerSession.FromResources();
        session.NewLayout(52, 40);
        Assert.IsFalse(session.CanReRollEnvironment(EnvironmentType.Cave, out var reason));
        Assert.IsNotNull(reason);
    }

    [Test]
    public void ReRollReplacesOnlyThatRegionAndCutsItOff()
    {
        var session = Generated(GameMode.Normal, "Pattern2", ForestSewersFactory, 13);
        const EnvironmentType target = EnvironmentType.CoolantSewers;
        var pattern = EnvironmentReroll.FindPattern(session.layout);
        var region = EnvironmentReroll.Region(pattern, ForestSewersFactory, target).Value;
        bool Inside(RoomAbstract room) => region.Contains(room.nonDiscreteCenter);

        var keptBefore = session.layout.roomAbstracts.Where(r => !Inside(r)).Select(Key).OrderBy(k => k).ToList();
        var regionBefore = session.layout.roomAbstracts.Where(Inside).Select(Key).OrderBy(k => k).ToList();

        Assert.IsTrue(session.ReRollEnvironment(target, target, 5, out var message), message);

        var layout = session.layout;
        var keptAfter = layout.roomAbstracts.Where(r => !Inside(r)).Select(Key).OrderBy(k => k).ToList();
        var regionAfter = layout.roomAbstracts.Where(Inside).Select(Key).OrderBy(k => k).ToList();
        CollectionAssert.IsSubsetOf(keptAfter, keptBefore);
        if (!message.Contains("at its edge")) CollectionAssert.AreEqual(keptBefore, keptAfter);
        Assert.IsTrue(regionAfter.Any(k => layout.roomAbstracts.First(r => Key(r) == k).assignedRoomInfo.environmentType == target));
        CollectionAssert.AreNotEqual(regionBefore, regionAfter);

        foreach (var room in layout.roomAbstracts)
        {
            foreach (var exit in room.exits)
            {
                var other = layout.GetRoomAtPositon(exit.TargetPosition());
                if (other == null) continue;
                Assert.AreEqual(Inside(room), Inside(other), $"{Key(room)} keeps a door into {Key(other)} across the region's edge");
            }
        }
    }

    [Test]
    public void UndoBringsTheOldEnvironmentBack()
    {
        var session = Generated(GameMode.Normal, "Pattern2", ForestSewersFactory, 14);
        var before = MapMakerSession.Serialize(session.layout);

        Assert.IsTrue(session.ReRollEnvironment(EnvironmentType.Factory, EnvironmentType.Factory, 6, out var message), message);
        session.Undo();

        Assert.AreEqual(before, MapMakerSession.Serialize(session.layout));
    }

    [Test]
    public void ReRolledRoomsGetTheirOwnPermanentObjectIds()
    {
        var session = Generated(GameMode.Normal, "Pattern2", ForestSewersFactory, 15);
        Assert.IsTrue(session.ReRollEnvironment(EnvironmentType.CoolantSewers, EnvironmentType.CoolantSewers, 7, out var message), message);

        var ids = session.layout.roomAbstracts.SelectMany(r => r.permanentStateObjectGlobalIds).ToList();
        Assert.AreEqual(ids.Count, ids.Distinct().Count());
    }

    [Test]
    public void ARegionCanBeReRolledAsItsAlternative()
    {
        var session = Generated(GameMode.Normal, "Pattern2", ForestSewersFactory, 16);
        CollectionAssert.AreEqual(new[] { EnvironmentType.Factory, EnvironmentType.CrystalMines },
            session.ReRollReplacements(EnvironmentType.Factory));

        Assert.IsTrue(session.ReRollEnvironment(EnvironmentType.Factory, EnvironmentType.CrystalMines, 8, out var message), message);

        var layout = session.layout;
        var pattern = EnvironmentReroll.FindPattern(layout);
        var region = pattern.environmentLimits.First(l => l.type == EnvironmentType.Factory).bounds;
        var inRegion = layout.roomAbstracts.Where(r => region.Contains(r.nonDiscreteCenter)).ToList();
        Assert.IsTrue(inRegion.Any(r => r.assignedRoomInfo.environmentType == EnvironmentType.CrystalMines));
        Assert.IsFalse(inRegion.Any(r => r.assignedRoomInfo.environmentType == EnvironmentType.Factory));
        Assert.IsTrue(layout.environmentLimits.ContainsKey(EnvironmentType.CrystalMines));
        Assert.IsFalse(layout.environmentLimits.ContainsKey(EnvironmentType.Factory));
        Assert.AreEqual(EnvironmentSlots.Second, EnvironmentReroll.DetectChoices(layout, pattern)[2]);
    }

    [Test]
    public void APatternHoldingBothOfAPairOffersNoAlternative()
    {
        var session = Generated(GameMode.MegaMap, null, null, 17);
        CollectionAssert.AreEqual(new[] { EnvironmentType.Surface }, session.ReRollReplacements(EnvironmentType.Surface));
    }
}
