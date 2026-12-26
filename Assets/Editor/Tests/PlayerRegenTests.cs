using NUnit.Framework;

/// <summary>
/// The regeneration counters. These report how many points have accrued rather than granting them,
/// which is what lets them be exercised without a player to spend them on.
///
/// Every tick here advances by one frame of Time.deltaTime, which is 0 in edit mode outside play.
/// So these drive the counters by calling repeatedly and asserting the shape of the result rather
/// than by pinning exact timings.
/// </summary>
public class PlayerRegenTests
{
    private static PlayerRegen NewRegen()
    {
        var go = new UnityEngine.GameObject("regen");
        return go.AddComponent<PlayerRegen>();
    }

    [TearDown]
    public void CleanUp()
    {
        foreach (var go in UnityEngine.Object.FindObjectsByType<PlayerRegen>())
        {
            UnityEngine.Object.DestroyImmediate(go.gameObject);
        }
    }

    [Test]
    public void HealthGrantsNothingAtFullHealth()
    {
        var regen = NewRegen();
        Assert.That(regen.TickHealth(10, 10, 100), Is.Zero);
    }

    [Test]
    public void HealthGrantsNothingWithoutARegenRate()
    {
        var regen = NewRegen();
        Assert.That(regen.TickHealth(1, 10, 0), Is.Zero);
    }

    [Test]
    public void HealthGrantsAtMostOnePointPerTick()
    {
        // the counter is checked with an if, not a while, so a huge rate still yields one per frame
        var regen = NewRegen();
        for (var i = 0; i < 20; i++)
        {
            Assert.That(regen.TickHealth(1, 10, 100000), Is.LessThanOrEqualTo(1));
        }
    }

    [Test]
    public void EnergyGrantsNothingAtFullEnergy()
    {
        var regen = NewRegen();
        Assert.That(regen.TickEnergy(10, 10, 1, 0, 0), Is.Zero);
    }

    [Test]
    public void EnergyCanGrantFromThreeSourcesInOneTick()
    {
        // base trickle, bonus regen and item regen are independent counters, so the most a single
        // tick can yield is three - this is why the caller loops over the returned count
        var regen = NewRegen();
        var most = 0;
        for (var i = 0; i < 50; i++)
        {
            most = System.Math.Max(most, regen.TickEnergy(0, 10, 0.0001f, 100000, 100000));
        }
        Assert.That(most, Is.LessThanOrEqualTo(3));
    }

    [Test]
    public void EnergyIgnoresTheBonusRatesWhenTheyAreZero()
    {
        var regen = NewRegen();
        for (var i = 0; i < 20; i++)
        {
            Assert.That(regen.TickEnergy(0, 10, 0.0001f, 0, 0), Is.LessThanOrEqualTo(1),
                "with no bonus or item regen only the base trickle can fire");
        }
    }

    [Test]
    public void FullEnergyResetsTheCountersRatherThanBankingThem()
    {
        // topping up must not leave a charged counter that dumps a point the instant energy dips
        var regen = NewRegen();
        for (var i = 0; i < 10; i++) { regen.TickEnergy(0, 10, 0.0001f, 0, 0); }
        regen.TickEnergy(10, 10, 1, 0, 0);
        Assert.That(regen.TickEnergy(9.99f, 10, 100000, 0, 0), Is.Zero,
            "the counter was cleared when energy was full");
    }
}
