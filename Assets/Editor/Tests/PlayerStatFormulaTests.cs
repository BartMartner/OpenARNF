using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The player's derived stats, pinned as arithmetic. These formulas have no Unity dependencies beyond
/// Mathf, so they can be exercised without a scene, a prefab or an input device.
///
/// The integer-division cases pin the formulas exactly, since a change to them gets past both the
/// compiler and the rest of the suite.
/// </summary>
public class PlayerStatFormulaTests
{
    private const float Tol = 0.0001f;

    // ---------- max health / energy ----------

    [Test]
    public void MaxHealth_AddsOneTankPerUpgrade()
    {
        var none = PlayerStats.ComputeMaxHealth(10, 0, 1);
        var one = PlayerStats.ComputeMaxHealth(10, 1, 1);
        Assert.That(one - none, Is.EqualTo(Constants.healthTankAmount).Within(Tol));
    }

    [Test]
    public void MaxHealth_ItemMultiplierAppliesAfterTheClamp()
    {
        // the clamp is on base + upgrades; the multiplier scales the clamped result, so a x2 item
        // can carry max health past 999
        var result = PlayerStats.ComputeMaxHealth(2000, 0, 2);
        Assert.That(result, Is.EqualTo(1998).Within(Tol));
    }

    [Test]
    public void MaxHealth_NeverDropsBelowOneBeforeMultiplying()
    {
        Assert.That(PlayerStats.ComputeMaxHealth(0, 0, 1), Is.EqualTo(1).Within(Tol));
    }

    [Test]
    public void MaxEnergy_AddsOneModulePerUpgrade()
    {
        var none = PlayerStats.ComputeMaxEnergy(10, 0, 1);
        var one = PlayerStats.ComputeMaxEnergy(10, 1, 1);
        Assert.That(one - none, Is.EqualTo(Constants.energyModuleAmount).Within(Tol));
    }

    // ---------- max speed ----------

    private static float Speed(float baseSpeed = 9.25f, int speedUps = 0, bool spider = false,
        bool empireHelm = false, float mapCompletion = 0, bool artifice = false, int greenScrap = 0,
        float bonusSpeed = 0, bool energyBoots = false, float energy = 0, float maxEnergy = 10) =>
        PlayerStats.ComputeMaxSpeed(baseSpeed, speedUps, spider, empireHelm, mapCompletion, artifice,
            greenScrap, bonusSpeed, energyBoots, energy, maxEnergy);

    [Test]
    public void MaxSpeed_SpiderFormScalesTheBaseButNotTheUpgrades()
    {
        Assert.That(Speed(spider: true), Is.EqualTo(9.25f * 1.25f).Within(Tol));
        var upgraded = Speed(speedUps: 2, spider: true);
        Assert.That(upgraded - Speed(spider: true),
            Is.EqualTo(2 * Constants.speedModuleAmount).Within(Tol));
    }

    [Test]
    public void MaxSpeed_IsClampedToThirtyFour()
    {
        Assert.That(Speed(bonusSpeed: 999), Is.EqualTo(34).Within(Tol));
    }

    [Test]
    public void MaxSpeed_NeverFallsBelowOne()
    {
        Assert.That(Speed(bonusSpeed: -999), Is.EqualTo(1).Within(Tol));
    }

    [Test]
    public void MaxSpeed_GreenScrapOnlyCountsInArtificeMode()
    {
        Assert.That(Speed(greenScrap: 10), Is.EqualTo(Speed()).Within(Tol));
        Assert.That(Speed(greenScrap: 10, artifice: true) - Speed(),
            Is.EqualTo(10 * Constants.speedModuleAmount).Within(Tol));
    }

    [Test]
    public void MaxSpeed_EmpireHelmScalesWithMapCompletion()
    {
        Assert.That(Speed(empireHelm: true, mapCompletion: 0f) - Speed(), Is.EqualTo(0).Within(Tol));
        Assert.That(Speed(empireHelm: true, mapCompletion: 0.5f) - Speed(), Is.EqualTo(1.5f).Within(Tol));
        Assert.That(Speed(empireHelm: true, mapCompletion: 1f) - Speed(), Is.EqualTo(3f).Within(Tol));
    }

    [Test]
    public void MaxSpeed_EnergyBootsBonusPeaksAtAThirdOfMaxEnergy()
    {
        var full = Speed(energyBoots: true, energy: 30, maxEnergy: 30);
        Assert.That(full - Speed(maxEnergy: 30), Is.EqualTo(10).Within(Tol));
        var empty = Speed(energyBoots: true, energy: 0, maxEnergy: 30);
        Assert.That(empty - Speed(maxEnergy: 30), Is.EqualTo(0).Within(Tol));
    }

    // ---------- attack delay ----------

    private static (float delay, float charge) Delay(float baseDelay = 0.4f, int attackUps = 0,
        int bonusAttack = 0, bool artifice = false, int blueScrap = 0, bool empireHelm = false,
        float mapCompletion = 0, bool healthBooster = false, int grayScrap = 0,
        float health = 10, float maxHealth = 10) =>
        PlayerStats.ComputeAttackDelay(baseDelay, attackUps, bonusAttack, artifice, blueScrap,
            empireHelm, mapCompletion, healthBooster, grayScrap, health, maxHealth);

    [Test]
    public void AttackDelay_EachUpgradeMultipliesByPointEightEight()
    {
        Assert.That(Delay(attackUps: 1).delay, Is.EqualTo(0.4f * 0.88f).Within(Tol));
        Assert.That(Delay(attackUps: 3).delay, Is.EqualTo(0.4f * 0.88f * 0.88f * 0.88f).Within(Tol));
    }

    [Test]
    public void AttackDelay_NegativeUpgradesDivideRatherThanMultiply()
    {
        Assert.That(Delay(bonusAttack: -1).delay, Is.EqualTo(0.4f / 0.88f).Within(Tol));
        Assert.That(Delay(bonusAttack: -2).delay, Is.EqualTo(0.4f / 0.88f / 0.88f).Within(Tol));
    }

    [Test]
    public void AttackDelay_UpgradesAndPenaltiesCancel()
    {
        Assert.That(Delay(attackUps: 3, bonusAttack: -3).delay, Is.EqualTo(0.4f).Within(Tol));
    }

    [Test]
    public void AttackDelay_IsClampedToAFloorOfFiftyMilliseconds()
    {
        Assert.That(Delay(attackUps: 100).delay, Is.EqualTo(0.05f).Within(Tol));
    }

    [Test]
    public void AttackDelay_ChargeTimeTracksTheSameCurveFromItsOwnBase()
    {
        Assert.That(Delay().charge, Is.EqualTo(1.75f).Within(Tol));
        Assert.That(Delay(attackUps: 2).charge, Is.EqualTo(1.75f * 0.88f * 0.88f).Within(Tol));
    }

    [Test]
    public void AttackDelay_ChargeTimeIsNotClampedWithTheDelay()
    {
        // the delay bottoms out at 0.05 but charge time keeps shrinking, so they decouple at the floor
        var many = Delay(attackUps: 40);
        Assert.That(many.delay, Is.EqualTo(0.05f).Within(Tol));
        Assert.That(many.charge, Is.LessThan(0.05f));
    }

    [Test]
    public void AttackDelay_BlueScrapOnlyCountsInArtificeMode()
    {
        Assert.That(Delay(blueScrap: 4).delay, Is.EqualTo(Delay().delay).Within(Tol));
        Assert.That(Delay(blueScrap: 4, artifice: true).delay,
            Is.EqualTo(Delay(attackUps: 4).delay).Within(Tol));
    }

    [Test]
    public void AttackDelay_HealthBoosterInArtificeModeRampsWithGrayScrap()
    {
        var none = Delay(healthBooster: true, artifice: true, grayScrap: 0).delay;
        var half = Delay(healthBooster: true, artifice: true, grayScrap: 50).delay;
        var full = Delay(healthBooster: true, artifice: true, grayScrap: 99).delay;

        Assert.That(none, Is.EqualTo(Delay().delay).Within(Tol), "no scrap, no bonus");
        Assert.That(half, Is.LessThan(none));
        Assert.That(full, Is.LessThan(half));
    }

    [Test]
    public void AttackDelay_HealthBoosterInArtificeModeIsWorthEightUpsAtFullScrap()
    {
        Assert.That(Delay(healthBooster: true, artifice: true, grayScrap: 99).delay,
            Is.EqualTo(Delay(attackUps: 8).delay).Within(Tol));
    }

    [Test]
    public void AttackDelay_HealthBoosterBonusIsLinearInGrayScrap()
    {
        // Lerp(0, 8, delta): half the scrap is worth half the bonus. The cast to int makes it a
        // staircase, so the value lands on whole attack ups.
        Assert.That(Delay(healthBooster: true, artifice: true, grayScrap: 25).delay,
            Is.EqualTo(Delay(attackUps: 2).delay).Within(Tol));
        Assert.That(Delay(healthBooster: true, artifice: true, grayScrap: 50).delay,
            Is.EqualTo(Delay(attackUps: 4).delay).Within(Tol));
        Assert.That(Delay(healthBooster: true, artifice: true, grayScrap: 75).delay,
            Is.EqualTo(Delay(attackUps: 6).delay).Within(Tol));
    }

    // ---------- damage ----------

    private static (float damage, float multiplier) Damage(float baseDamage = 3.5f, int damageUps = 0,
        float bonusDamage = 0, float itemMultiplier = 1, bool artifice = false, int redScrap = 0,
        bool empireHelm = false, float mapCompletion = 0, bool blackKey = false,
        float health = 10, float maxHealth = 10, bool scrapBooster = false, int grayScrap = 0) =>
        PlayerStats.ComputeDamage(baseDamage, damageUps, bonusDamage, itemMultiplier, artifice,
            redScrap, empireHelm, mapCompletion, blackKey, health, maxHealth, scrapBooster, grayScrap);

    [Test]
    public void Damage_UpgradesRaiseBothTheFlatBonusAndTheMultiplier()
    {
        var none = Damage();
        var two = Damage(damageUps: 2);
        Assert.That(two.damage - none.damage,
            Is.EqualTo(2 * Constants.damageModuleBonus).Within(Tol));
        Assert.That(two.multiplier - none.multiplier,
            Is.EqualTo(2 * Constants.damageModuleMultiplier).Within(Tol));
    }

    [Test]
    public void Damage_RedScrapOnlyCountsInArtificeMode()
    {
        Assert.That(Damage(redScrap: 5).damage, Is.EqualTo(Damage().damage).Within(Tol));
        Assert.That(Damage(redScrap: 5, artifice: true).damage,
            Is.EqualTo(Damage(damageUps: 5, artifice: true).damage).Within(Tol));
    }

    [Test]
    public void Damage_BlackKeyPaysOutAsHealthDrops()
    {
        Assert.That(Damage(blackKey: true, health: 10, maxHealth: 10).damage,
            Is.EqualTo(Damage(health: 10, maxHealth: 10).damage).Within(Tol));
        // at zero health the full 8 damage and +1 multiplier are granted
        var empty = Damage(blackKey: true, health: 0, maxHealth: 10);
        Assert.That(empty.damage - Damage(health: 0, maxHealth: 10).damage, Is.EqualTo(8).Within(Tol));
        Assert.That(empty.multiplier - Damage(health: 0, maxHealth: 10).multiplier,
            Is.EqualTo(1).Within(Tol));
    }

    [Test]
    public void Damage_ScrapBoosterRampsSmoothlyUnlikeTheHealthBooster()
    {
        // this one really is float division, so half the scrap gives half the bonus
        var half = Damage(scrapBooster: true, grayScrap: 49);
        var none = Damage();
        Assert.That(half.damage - none.damage, Is.EqualTo(Mathf.Lerp(0, 8, 49 / 99f)).Within(Tol));
    }

    [Test]
    public void Damage_IsClampedToAFloorOfPointOne()
    {
        Assert.That(Damage(baseDamage: 0, itemMultiplier: 0).damage, Is.EqualTo(0.1f).Within(Tol));
    }

    // ---------- shot speed and size ----------

    private static float ShotSpeed(float baseSpeed = 16, float modifier = 0, float bonus = 0,
        bool empireHelm = false, float mapCompletion = 0, bool healthBooster = false,
        bool artifice = false, int grayScrap = 0, float health = 10, float maxHealth = 10) =>
        PlayerStats.ComputeShotSpeed(baseSpeed, modifier, bonus, empireHelm, mapCompletion,
            healthBooster, artifice, grayScrap, health, maxHealth);

    [Test]
    public void ShotSpeed_HealthBoosterInArtificeModeRampsWithGrayScrap()
    {
        var none = ShotSpeed(healthBooster: true, artifice: true, grayScrap: 0);
        Assert.That(none, Is.EqualTo(ShotSpeed()).Within(Tol), "no scrap, no bonus");

        var previous = none;
        foreach (var scrap in new[] { 25, 50, 75, 99 })
        {
            var current = ShotSpeed(healthBooster: true, artifice: true, grayScrap: scrap);
            Assert.That(current, Is.GreaterThan(previous), "more scrap is never worse");
            previous = current;
        }
    }

    [Test]
    public void ShotSpeed_HealthBoosterInArtificeModeIsWorthEightAtFullScrap()
    {
        Assert.That(ShotSpeed(healthBooster: true, artifice: true, grayScrap: 99) - ShotSpeed(),
            Is.EqualTo(8).Within(Tol));
    }

    [Test]
    public void ShotSpeed_HealthBoosterBonusIsLinearInGrayScrap()
    {
        // Lerp(0, 8, delta) - the same shape as the non-Artifice branch, which scales a constant
        // max by its own delta rather than scaling the max as well
        foreach (var scrap in new[] { 25, 50, 75, 99 })
        {
            Assert.That(ShotSpeed(healthBooster: true, artifice: true, grayScrap: scrap) - ShotSpeed(),
                Is.EqualTo(8f * (scrap / 99f)).Within(Tol), "at " + scrap + " gray scrap");
        }
    }

    [Test]
    public void ShotSpeed_HealthBoosterOutsideArtificeScalesWithCurrentHealth()
    {
        // at full health delta is 1 and max is maxHealth/4, so the whole quarter is granted
        Assert.That(ShotSpeed(healthBooster: true, health: 20, maxHealth: 20) - ShotSpeed(),
            Is.EqualTo(5).Within(Tol));
    }

    [Test]
    public void ShotSpeed_BaseIsClampedBeforeTheBonusesAreAdded()
    {
        // the clamp covers base + modifier + bonus only, so item bonuses can still push past 99
        Assert.That(ShotSpeed(baseSpeed: 500), Is.EqualTo(99).Within(Tol));
        Assert.That(ShotSpeed(baseSpeed: 500, empireHelm: true, mapCompletion: 1),
            Is.EqualTo(102).Within(Tol));
    }

    [Test]
    public void ShotSize_BlackKeyAndScrapBoosterStack()
    {
        var none = PlayerStats.ComputeShotSize(1, 0, 1, false, 10, 10, false, 0);
        Assert.That(none, Is.EqualTo(1).Within(Tol));

        var both = PlayerStats.ComputeShotSize(1, 0, 1, true, 0, 10, true, 99);
        Assert.That(both, Is.EqualTo(1 + 2 + 2).Within(Tol));
    }

    [Test]
    public void ShotSize_ItemMultiplierScalesTheWholeResult()
    {
        Assert.That(PlayerStats.ComputeShotSize(1, 1, 3, false, 10, 10, false, 0),
            Is.EqualTo(6).Within(Tol));
    }
}
