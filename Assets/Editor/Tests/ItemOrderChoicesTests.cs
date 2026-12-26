using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// The per-slot item order rule the generator rolls with and the map maker's item order offers: rolled orders
/// always satisfy it, and it refuses items an earlier pick already grants.
/// </summary>
[TestFixture]
public class ItemOrderChoicesTests
{
    private MapMakerSession _session;

    [OneTimeSetUp]
    public void SetUp() => _session = MapMakerSession.FromResources();

    private static LayoutPattern Pattern(GameMode mode) => MapMakerSession.Patterns(mode)[0];

    [TestCase(GameMode.Normal)]
    [TestCase(GameMode.MegaMap)]
    public void RolledOrdersSatisfyTheRuleSlotBySlot(GameMode mode)
    {
        var pattern = Pattern(mode);
        for (var seed = 1; seed <= 40; seed++)
        {
            var order = _session.RollItemOrder(pattern, seed);
            Assert.AreEqual(pattern.traversalItemCount, order.Count);
            for (var slot = 0; slot < order.Count; slot++)
            {
                CollectionAssert.Contains(_session.ItemOrderChoices(pattern, slot, order.Take(slot).ToList()), order[slot],
                    $"seed {seed} slot {slot}");
            }
        }
    }

    [Test]
    public void BuzzsawShellFirstRulesOutWhatItAlreadyGrants()
    {
        var pattern = Pattern(GameMode.Normal);
        var choices = _session.ItemOrderChoices(pattern, 2, new List<MajorItem> { MajorItem.BuzzsawShell, MajorItem.UpDog });
        CollectionAssert.DoesNotContain(choices, MajorItem.Dash);
        CollectionAssert.DoesNotContain(choices, MajorItem.Arachnomorph);
        CollectionAssert.DoesNotContain(choices, MajorItem.Slide);
    }

    [Test]
    public void DashWithSlideRulesOutBuzzsawShell()
    {
        var pattern = Pattern(GameMode.Normal);
        var choices = _session.ItemOrderChoices(pattern, 3, new List<MajorItem> { MajorItem.UpDog, MajorItem.Dash, MajorItem.Slide });
        CollectionAssert.DoesNotContain(choices, MajorItem.BuzzsawShell);
    }

    [Test]
    public void OnlyTheLastSlotTakesAFinalItem()
    {
        var pattern = Pattern(GameMode.Normal);
        var last = pattern.traversalItemCount - 1;
        var finals = _session.traversalItems.Values.Where(i => i.finalItem).Select(i => i.type).ToList();
        Assert.IsNotEmpty(finals);

        var lastChoices = _session.ItemOrderChoices(pattern, last, new List<MajorItem>());
        Assert.IsTrue(lastChoices.All(finals.Contains));
        CollectionAssert.IsEmpty(_session.ItemOrderChoices(pattern, 0, new List<MajorItem>()).Intersect(finals));
    }

    [Test]
    public void APickIsNotOfferedAgain()
    {
        var pattern = Pattern(GameMode.Normal);
        var first = _session.ItemOrderChoices(pattern, 0, new List<MajorItem>())[0];
        CollectionAssert.DoesNotContain(_session.ItemOrderChoices(pattern, 1, new List<MajorItem> { first }), first);
    }
}
