using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Unit tests for the shop/shrine/teleporter/bonus-item placement policy. These need no room data and no
/// Unity Resources, so unlike the golden test they exercise the rules directly rather than inferring them
/// from a finished layout.
/// </summary>
[TestFixture]
public class SpecialRoomPolicyTests
{
    /// <summary>The standard six-environment order a normal run produces.</summary>
    private static readonly EnvironmentType[] StandardOrder =
    {
        EnvironmentType.Surface,
        EnvironmentType.Cave,
        EnvironmentType.Factory,
        EnvironmentType.BuriedCity,
        EnvironmentType.BeastGuts,
        EnvironmentType.Glitch,
    };

    private static List<AchievementID> NoAchievements => new List<AchievementID>();

    private static MajorItemInfo ItemRestrictedTo(params EnvironmentType[] restricted)
    {
        var info = ScriptableObject.CreateInstance<MajorItemInfo>();
        info.restrictedEnvironments = restricted;
        return info;
    }

    // ---- TeleporterMaxCapabilityIndex ------------------------------------------------------------

    [Test]
    public void Teleporter_SecondEnvironment_CapsBeforeItsBoss()
    {
        Assert.AreEqual(2, SpecialRoomPolicy.TeleporterMaxCapabilityIndex(StandardOrder, EnvironmentType.Cave));
    }

    [Test]
    public void Teleporter_ThirdEnvironment_CapsMidRun()
    {
        Assert.AreEqual(4, SpecialRoomPolicy.TeleporterMaxCapabilityIndex(StandardOrder, EnvironmentType.Factory));
    }

    [Test]
    public void Teleporter_LaterEnvironments_AreEffectivelyUncapped()
    {
        Assert.AreEqual(6,
            SpecialRoomPolicy.TeleporterMaxCapabilityIndex(StandardOrder, EnvironmentType.BuriedCity));
    }

    /// <summary>
    /// The cap follows the environment's *position* in the order, not its identity - swapped runs
    /// (Cave <-> CoolantSewers) have to cap the substitute the same way.
    /// </summary>
    [Test]
    public void Teleporter_CapFollowsPositionNotIdentity()
    {
        var swapped = StandardOrder.ToArray();
        swapped[1] = EnvironmentType.CoolantSewers;

        Assert.AreEqual(2,
            SpecialRoomPolicy.TeleporterMaxCapabilityIndex(swapped, EnvironmentType.CoolantSewers));
        Assert.AreEqual(6,
            SpecialRoomPolicy.TeleporterMaxCapabilityIndex(swapped, EnvironmentType.Cave),
            "Cave is no longer the second environment, so it should not inherit that cap.");
    }

    // ---- BonusItemMaxCapabilityIndex -------------------------------------------------------------

    [Test]
    public void BonusItem_Unrestricted_UsesTheSuppliedMax()
    {
        Assert.AreEqual(6, SpecialRoomPolicy.BonusItemMaxCapabilityIndex(ItemRestrictedTo(), 6));
    }

    [TestCase(EnvironmentType.Cave, 1)]
    [TestCase(EnvironmentType.CoolantSewers, 1)]
    [TestCase(EnvironmentType.Factory, 3)]
    [TestCase(EnvironmentType.CrystalMines, 3)]
    [TestCase(EnvironmentType.BuriedCity, 5)]
    public void BonusItem_RestrictedOutOfAnEnvironment_CapsAtThatEnvironmentsLastIndex(
        EnvironmentType restricted, int expected)
    {
        Assert.AreEqual(expected, SpecialRoomPolicy.BonusItemMaxCapabilityIndex(ItemRestrictedTo(restricted), 6));
    }

    /// <summary>
    /// The checks are ordered, so an item barred from several environments takes the earliest (lowest) cap -
    /// it has to be reachable before the earliest environment it cannot appear in.
    /// </summary>
    [Test]
    public void BonusItem_MultipleRestrictions_TakesTheEarliestCap()
    {
        var item = ItemRestrictedTo(EnvironmentType.BuriedCity, EnvironmentType.Cave, EnvironmentType.Factory);
        Assert.AreEqual(1, SpecialRoomPolicy.BonusItemMaxCapabilityIndex(item, 6));
    }

    [Test]
    public void BonusItem_RestrictionsThatDoNotMatchAnyRule_FallBackToTheSuppliedMax()
    {
        var item = ItemRestrictedTo(EnvironmentType.Surface, EnvironmentType.Glitch);
        Assert.AreEqual(6, SpecialRoomPolicy.BonusItemMaxCapabilityIndex(item, 6));
    }

    // ---- AssignShopsToEnvironments ---------------------------------------------------------------

    [Test]
    public void Shops_PlacesAllThreeSmithsAcrossTheSecondAndThirdEnvironments()
    {
        var shops = SpecialRoomPolicy.AssignShopsToEnvironments(
            new MicrosoftRandom(12345), StandardOrder, NoAchievements);

        CollectionAssert.AreEquivalent(
            new[] { StandardOrder[1], StandardOrder[2] }, shops.Keys,
            "Without The Traitor, only the second and third environments get shops.");

        var placed = shops.Values.SelectMany(v => v).ToList();
        CollectionAssert.AreEquivalent(
            new[] { ShopType.OrbSmith, ShopType.GunSmith, ShopType.Artificer }, placed,
            "All three smiths are placed exactly once.");
    }

    [Test]
    public void Shops_OneEnvironmentGetsTwoAndTheOtherGetsOne()
    {
        // Several seeds, because which side gets the pair is a coin flip.
        for (var seed = 0; seed < 25; seed++)
        {
            var shops = SpecialRoomPolicy.AssignShopsToEnvironments(
                new MicrosoftRandom(seed), StandardOrder, NoAchievements);

            var counts = new[] { shops[StandardOrder[1]].Count, shops[StandardOrder[2]].Count };
            CollectionAssert.AreEquivalent(new[] { 1, 2 }, counts, $"seed {seed}");
        }
    }

    [Test]
    public void Shops_TheTraitorAchievement_AddsTheBuriedCityShop()
    {
        var shops = SpecialRoomPolicy.AssignShopsToEnvironments(
            new MicrosoftRandom(1), StandardOrder,
            new List<AchievementID> { AchievementID.TheTraitor });

        Assert.IsTrue(shops.ContainsKey(EnvironmentType.BuriedCity));
        CollectionAssert.AreEqual(new[] { ShopType.TheTraitor }, shops[EnvironmentType.BuriedCity]);
    }

    [Test]
    public void Shops_AreDeterministicForASeed()
    {
        var a = SpecialRoomPolicy.AssignShopsToEnvironments(new MicrosoftRandom(99), StandardOrder, NoAchievements);
        var b = SpecialRoomPolicy.AssignShopsToEnvironments(new MicrosoftRandom(99), StandardOrder, NoAchievements);

        CollectionAssert.AreEqual(a.Keys, b.Keys);
        foreach (var key in a.Keys)
        {
            CollectionAssert.AreEqual(a[key], b[key], $"environment {key}");
        }
    }

    // ---- AssignShrinesToEnvironments -------------------------------------------------------------

    [Test]
    public void Shrines_SkipBeastGutsAndGlitch()
    {
        var shrines = SpecialRoomPolicy.AssignShrinesToEnvironments(new MicrosoftRandom(7), StandardOrder);

        CollectionAssert.DoesNotContain(shrines.Keys, EnvironmentType.BeastGuts);
        CollectionAssert.DoesNotContain(shrines.Keys, EnvironmentType.Glitch);
    }

    [Test]
    public void Shrines_GiveEachEligibleEnvironmentExactlyOneDistinctShrine()
    {
        var shrines = SpecialRoomPolicy.AssignShrinesToEnvironments(new MicrosoftRandom(7), StandardOrder);

        Assert.AreEqual(4, shrines.Count, "Four of the six standard environments are eligible.");
        Assert.IsTrue(shrines.Values.All(v => v.Count == 1));

        var picked = shrines.Values.SelectMany(v => v).ToList();
        CollectionAssert.AllItemsAreUnique(picked, "Shrines are drawn without replacement.");
        CollectionAssert.DoesNotContain(picked, ShrineType.None);
    }

    /// <summary>
    /// There are only six shrine types, so an order with more eligible environments than that runs dry and
    /// the later environments simply go without rather than repeating or throwing.
    /// </summary>
    [Test]
    public void Shrines_RunningOutOfTypes_StopsRatherThanRepeating()
    {
        var manyEnvironments = new[]
        {
            EnvironmentType.Surface, EnvironmentType.Cave, EnvironmentType.Factory,
            EnvironmentType.BuriedCity, EnvironmentType.ForestSlums, EnvironmentType.CoolantSewers,
            EnvironmentType.CrystalMines, EnvironmentType.GreyBox,
        };

        var shrines = SpecialRoomPolicy.AssignShrinesToEnvironments(new MicrosoftRandom(3), manyEnvironments);

        Assert.LessOrEqual(shrines.Count, 6);
        CollectionAssert.AllItemsAreUnique(shrines.Values.SelectMany(v => v).ToList());
    }

    [Test]
    public void Shrines_AreDeterministicForASeed()
    {
        var a = SpecialRoomPolicy.AssignShrinesToEnvironments(new MicrosoftRandom(42), StandardOrder);
        var b = SpecialRoomPolicy.AssignShrinesToEnvironments(new MicrosoftRandom(42), StandardOrder);

        CollectionAssert.AreEqual(a.Keys, b.Keys);
        foreach (var key in a.Keys)
        {
            CollectionAssert.AreEqual(a[key], b[key], $"environment {key}");
        }
    }
}
