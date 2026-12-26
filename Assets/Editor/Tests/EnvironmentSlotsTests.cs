using System.Linq;
using NUnit.Framework;
using UnityEngine;

public class EnvironmentSlotsTests
{
    private static readonly int[] ForestRandomFactory = { EnvironmentSlots.Second, EnvironmentSlots.Random, EnvironmentSlots.First };

    [Test]
    public void ChosenEnvironmentsReplaceTheAuthoredOnes()
    {
        Assert.AreEqual(EnvironmentType.ForestSlums, EnvironmentSlots.Shown(EnvironmentType.Surface, ForestRandomFactory, out _));
        Assert.AreEqual(EnvironmentType.Factory, EnvironmentSlots.Shown(EnvironmentType.Factory, ForestRandomFactory, out _));
    }

    [Test]
    public void ARandomChoiceLeavesTheRegionOpen()
    {
        Assert.IsNull(EnvironmentSlots.Shown(EnvironmentType.Cave, ForestRandomFactory, out var pair));
        Assert.AreEqual((EnvironmentType.Cave, EnvironmentType.CoolantSewers), pair);
    }

    [Test]
    public void ChoosingTheSecondTradesRegionsInAPatternHoldingBoth()
    {
        Assert.AreEqual(EnvironmentType.Surface, EnvironmentSlots.Shown(EnvironmentType.ForestSlums, ForestRandomFactory, out _));
    }

    [Test]
    public void EnvironmentsOutsideThePairsAreUnchanged()
    {
        Assert.AreEqual(EnvironmentType.BuriedCity, EnvironmentSlots.Shown(EnvironmentType.BuriedCity, ForestRandomFactory, out _));
    }

    [Test]
    public void ResolveSwapsOnlyWhereChosenOrRolled()
    {
        var swaps = EnvironmentSlots.Resolve(new[] { EnvironmentSlots.Second, EnvironmentSlots.First, EnvironmentSlots.First }, new System.Random(1));
        CollectionAssert.AreEqual(new[] { true, false, false }, swaps);
    }

    [Test]
    public void ApplySwapsACopyAndLeavesThePatternAlone()
    {
        var pattern = Resources.LoadAll<LayoutPattern>("LayoutPatterns/").First(p => p.name == "Pattern0");
        var copy = EnvironmentSlots.Apply(pattern, new[] { true, false, false });
        try
        {
            Assert.IsTrue(copy.environmentLimits.Any(l => l.type == EnvironmentType.ForestSlums));
            Assert.IsFalse(copy.environmentLimits.Any(l => l.type == EnvironmentType.Surface));
            Assert.IsTrue(pattern.environmentLimits.Any(l => l.type == EnvironmentType.Surface));
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }
}
