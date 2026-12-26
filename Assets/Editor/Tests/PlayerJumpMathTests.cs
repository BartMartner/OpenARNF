using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Jump physics derived from the authored heights. Worth pinning before the movement rewrite: these
/// three values drive every jump, the hover, the spin jump and the gravity applied each FixedUpdate,
/// and nothing else in the suite would notice if they drifted.
/// </summary>
public class PlayerJumpMathTests
{
    private const float Tol = 0.0001f;

    // the shipped defaults, so a change to Constants shows up here as a failure worth reading
    private const float MaxHeight = 6.5f;
    private const float MinHeight = 0.45f;
    private const float ApexTime = 0.68f;

    private static (float gravity, float maxJumpVelocity, float minJumpVelocity) Jump(
        float maxHeight = MaxHeight, float minHeight = MinHeight, float apexTime = ApexTime,
        bool spiderForm = false, bool gravityFlipped = false) =>
        Player.ComputeJump(maxHeight, minHeight, apexTime, spiderForm, gravityFlipped);

    [Test]
    public void GravityPullsDownAndJumpVelocityPushesUp()
    {
        var (gravity, maxJumpVelocity, minJumpVelocity) = Jump();
        Assert.That(gravity, Is.LessThan(0));
        Assert.That(maxJumpVelocity, Is.GreaterThan(0));
        Assert.That(minJumpVelocity, Is.GreaterThan(0));
    }

    [Test]
    public void AFullJumpReachesTheAuthoredHeight()
    {
        // v^2 / 2g is the apex of a launch at maxJumpVelocity, and it should be maxJumpHeight
        var (gravity, maxJumpVelocity, _) = Jump();
        var apex = (maxJumpVelocity * maxJumpVelocity) / (2 * Mathf.Abs(gravity));
        Assert.That(apex, Is.EqualTo(MaxHeight).Within(0.001f));
    }

    [Test]
    public void AClippedJumpReachesTheAuthoredMinimumHeight()
    {
        var (gravity, _, minJumpVelocity) = Jump();
        var apex = (minJumpVelocity * minJumpVelocity) / (2 * Mathf.Abs(gravity));
        Assert.That(apex, Is.EqualTo(MinHeight).Within(0.001f));
    }

    [Test]
    public void TheApexArrivesAtTheAuthoredTime()
    {
        var (gravity, maxJumpVelocity, _) = Jump();
        Assert.That(maxJumpVelocity / Mathf.Abs(gravity), Is.EqualTo(ApexTime).Within(0.001f));
    }

    [Test]
    public void ALongerApexTimeMeansWeakerGravity()
    {
        Assert.That(Mathf.Abs(Jump(apexTime: ApexTime * 2).gravity),
            Is.LessThan(Mathf.Abs(Jump().gravity)));
    }

    // spider form scales both the height and the time to apex by this, so it is a lower and
    // quicker jump rather than the same arc played faster
    private const float SpiderJumpMod = 0.675f;

    [Test]
    public void SpiderFormJumpsToASmallerFractionOfTheAuthoredHeight()
    {
        var (gravity, maxJumpVelocity, _) = Jump(spiderForm: true);
        var apex = (maxJumpVelocity * maxJumpVelocity) / (2 * Mathf.Abs(gravity));
        Assert.That(apex, Is.EqualTo(MaxHeight * SpiderJumpMod).Within(0.001f));
    }

    [Test]
    public void SpiderFormReachesItsApexSoonerByTheSameFactor()
    {
        var (gravity, maxJumpVelocity, _) = Jump(spiderForm: true);
        Assert.That(maxJumpVelocity / Mathf.Abs(gravity),
            Is.EqualTo(ApexTime * SpiderJumpMod).Within(0.001f));
    }

    [Test]
    public void SpiderFormClipsItsMinimumHeightByTheSameFactorToo()
    {
        var (gravity, _, minJumpVelocity) = Jump(spiderForm: true);
        var apex = (minJumpVelocity * minJumpVelocity) / (2 * Mathf.Abs(gravity));
        Assert.That(apex, Is.EqualTo(MinHeight * SpiderJumpMod).Within(0.001f));
    }

    [Test]
    public void SpiderFormFallsHarderThanTheNormalJump()
    {
        Assert.That(Mathf.Abs(Jump(spiderForm: true).gravity),
            Is.GreaterThan(Mathf.Abs(Jump().gravity)));
    }

    [Test]
    public void FlippedGravityMirrorsAllThreeValues()
    {
        var normal = Jump();
        var flipped = Jump(gravityFlipped: true);
        Assert.That(flipped.gravity, Is.EqualTo(-normal.gravity).Within(Tol));
        Assert.That(flipped.maxJumpVelocity, Is.EqualTo(-normal.maxJumpVelocity).Within(Tol));
        Assert.That(flipped.minJumpVelocity, Is.EqualTo(-normal.minJumpVelocity).Within(Tol));
    }

    [Test]
    public void FlippedSpiderFormMirrorsToo()
    {
        var normal = Jump(spiderForm: true);
        var flipped = Jump(spiderForm: true, gravityFlipped: true);
        Assert.That(flipped.gravity, Is.EqualTo(-normal.gravity).Within(Tol));
        Assert.That(flipped.maxJumpVelocity, Is.EqualTo(-normal.maxJumpVelocity).Within(Tol));
    }

    [Test]
    public void AMinimumHeightEqualToTheMaximumMakesTheTwoVelocitiesEqual()
    {
        var (_, maxJumpVelocity, minJumpVelocity) = Jump(minHeight: MaxHeight);
        Assert.That(minJumpVelocity, Is.EqualTo(maxJumpVelocity).Within(0.001f));
    }
}
