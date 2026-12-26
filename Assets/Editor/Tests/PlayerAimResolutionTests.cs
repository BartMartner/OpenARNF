using NUnit.Framework;

/// <summary>
/// The eight-direction aim resolution. aim is the discrete level the animator and every weapon read:
/// -2 straight down, -1 down-diagonal, 0 forward, 1 up-diagonal, 2 straight up.
///
/// The ceiling rule that downgrades a straight-up aim when the player cannot stand is deliberately
/// not covered here - it needs a physics query, so it stays in PlayerAiming.Tick.
/// </summary>
public class PlayerAimResolutionTests
{
    private static int Aim(float x, float y, int currentAim = 0, bool angleUp = false,
        bool angleDown = false, bool moving = false, bool onGround = true,
        bool lockPosition = false, bool crouching = false) =>
        PlayerAiming.ResolveAim(currentAim, x, y, angleUp, angleDown, moving, onGround,
            lockPosition, crouching);

    [Test]
    public void NeutralStickAimsForward()
    {
        Assert.That(Aim(0, 0), Is.EqualTo(0));
    }

    [Test]
    public void HorizontalAimsForwardInEitherDirection()
    {
        Assert.That(Aim(1, 0), Is.EqualTo(0));
        Assert.That(Aim(-1, 0), Is.EqualTo(0));
    }

    [Test]
    public void StraightUpAimsUpWhenStandingStill()
    {
        Assert.That(Aim(0, 1), Is.EqualTo(2));
    }

    [Test]
    public void StraightUpBecomesDiagonalWhileRunning()
    {
        // a running player cannot aim straight up, so it degrades to the up-diagonal
        Assert.That(Aim(0, 1, moving: true, onGround: true), Is.EqualTo(1));
        Assert.That(Aim(0, 1, moving: true, onGround: false), Is.EqualTo(2),
            "in the air the running downgrade does not apply");
    }

    [Test]
    public void DiagonalsResolveToTheAngledAims()
    {
        Assert.That(Aim(1, 1), Is.EqualTo(1));
        Assert.That(Aim(-1, 1), Is.EqualTo(1));
        Assert.That(Aim(1, -1), Is.EqualTo(-1));
        Assert.That(Aim(-1, -1), Is.EqualTo(-1));
    }

    [Test]
    public void StraightDownAimsDownOnlyWhileAirborne()
    {
        Assert.That(Aim(0, -1, onGround: false), Is.EqualTo(-2));
    }

    [Test]
    public void StraightDownWhileLockedAimsDownDiagonal()
    {
        Assert.That(Aim(0, -1, onGround: true, lockPosition: true), Is.EqualTo(-1));
    }

    [Test]
    public void StraightDownWhileCrouchedAimsForward()
    {
        Assert.That(Aim(0, -1, onGround: true, crouching: true), Is.EqualTo(0));
    }

    [Test]
    public void StraightDownGroundedAndUnlockedKeepsThePreviousAim()
    {
        // there is no assignment on this path, so whatever was aimed last frame carries over.
        Assert.That(Aim(0, -1, currentAim: 2, onGround: true), Is.EqualTo(2));
        Assert.That(Aim(0, -1, currentAim: -1, onGround: true), Is.EqualTo(-1));
    }

    [Test]
    public void AngleUpButtonOverridesTheStick()
    {
        Assert.That(Aim(0, -1, angleUp: true, onGround: false), Is.EqualTo(1));
    }

    [Test]
    public void AngleDownButtonOverridesTheStick()
    {
        Assert.That(Aim(0, 1, angleDown: true), Is.EqualTo(-1));
    }

    [Test]
    public void BothAngleButtonsAimStraightUp()
    {
        Assert.That(Aim(0, 0, angleUp: true, angleDown: true), Is.EqualTo(2));
    }

    [Test]
    public void BothAngleButtonsWhileRunningFallBackToTheUpDiagonal()
    {
        // the combined-button shortcut is suppressed when running on the ground, so angleUp wins
        Assert.That(Aim(0, 0, angleUp: true, angleDown: true, moving: true, onGround: true),
            Is.EqualTo(1));
        Assert.That(Aim(0, 0, angleUp: true, angleDown: true, moving: true, onGround: false),
            Is.EqualTo(2));
    }

    [Test]
    public void ShallowDiagonalsStillCountAsForward()
    {
        // the 45-degree sectors are centred on the eight compass points, so a shallow stick
        // deflection stays forward rather than flicking to a diagonal
        Assert.That(Aim(1f, 0.3f), Is.EqualTo(0));
        Assert.That(Aim(1f, -0.3f), Is.EqualTo(0));
    }

    [Test]
    public void TheStraightUpSectorEndsAtTwentyTwoAndAHalfDegrees()
    {
        // each compass point owns 45 degrees, so straight up runs to 22.5 either side.
        // x = 0.4 is 21.8 degrees off vertical and still aims up; x = 0.5 is 26.6 and does not.
        Assert.That(Aim(0.4f, 1f), Is.EqualTo(2), "21.8 degrees off vertical is still straight up");
        Assert.That(Aim(0.5f, 1f), Is.EqualTo(1), "26.6 degrees off vertical is the up-diagonal");
    }

    [Test]
    public void TheStraightDownSectorHasTheSameWidth()
    {
        Assert.That(Aim(0.4f, -1f, onGround: false), Is.EqualTo(-2));
        Assert.That(Aim(0.5f, -1f, onGround: false), Is.EqualTo(-1));
    }
}
