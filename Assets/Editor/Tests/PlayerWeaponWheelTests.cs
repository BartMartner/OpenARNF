using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The radial weapon selector's index maths. The wheel has one slice per energy weapon plus one for
/// the blaster: the blaster sits at the top and resolves to -1, weapons run clockwise from there, and
/// -99 means the stick is not pushed far enough to count as a selection at all.
/// </summary>
public class PlayerWeaponWheelTests
{
    private static int Index(float x, float y, int weaponCount = 3, bool toggle = false) =>
        PlayerWeaponWheel.ResolveWheelIndex(x, y, weaponCount, toggle);

    [Test]
    public void ACentredStickIsNotASelection()
    {
        Assert.That(Index(0, 0), Is.EqualTo(-99));
    }

    [Test]
    public void ASmallDeflectionIsNotASelection()
    {
        // the deadzone is half the stick's travel, so a nudge does not swap weapons
        Assert.That(Index(0.3f, 0.3f), Is.EqualTo(-99));
        Assert.That(Index(0, 0.49f), Is.EqualTo(-99));
    }

    [Test]
    public void PushingPastTheDeadzoneSelects()
    {
        Assert.That(Index(0, 0.51f), Is.Not.EqualTo(-99));
    }

    [Test]
    public void TheToggleBypassesTheDeadzoneEntirely()
    {
        // holding the wheel button reads the movement stick, which may legitimately be centred
        Assert.That(Index(0, 0, toggle: true), Is.Not.EqualTo(-99));
    }

    [Test]
    public void StraightUpIsTheBlaster()
    {
        Assert.That(Index(0, 1), Is.EqualTo(-1));
    }

    [Test]
    public void WeaponsRunClockwiseFromTheBlaster()
    {
        // four slices of 90 degrees with three weapons: up, right, down, left
        Assert.That(Index(0, 1), Is.EqualTo(-1), "up is the blaster");
        Assert.That(Index(1, 0), Is.EqualTo(0), "right is the first weapon");
        Assert.That(Index(0, -1), Is.EqualTo(1), "down is the second");
        Assert.That(Index(-1, 0), Is.EqualTo(2), "left is the third");
    }

    [Test]
    public void EveryDirectionResolvesInsideTheWeaponList()
    {
        // whatever the stick does, the result must be something Select can take without
        // reaching past the end of the list
        for (var count = 1; count <= 6; count++)
        {
            for (var degrees = 0; degrees < 360; degrees += 5)
            {
                var radians = degrees * Mathf.Deg2Rad;
                var index = PlayerWeaponWheel.ResolveWheelIndex(
                    Mathf.Sin(radians), Mathf.Cos(radians), count, false);
                Assert.That(index, Is.InRange(-1, count - 1),
                    $"{count} weapons at {degrees} degrees resolved to {index}");
            }
        }
    }

    [Test]
    public void ASingleWeaponSplitsTheWheelInHalf()
    {
        Assert.That(Index(0, 1, weaponCount: 1), Is.EqualTo(-1), "up is the blaster");
        Assert.That(Index(0, -1, weaponCount: 1), Is.EqualTo(0), "down is the only weapon");
    }

    [Test]
    public void SliceBoundariesSitHalfwayBetweenTheSlots()
    {
        // with three weapons the slices are 90 degrees, so the blaster owns 45 degrees either side
        // of straight up and the first weapon starts past that
        Assert.That(Index(0.7f, 0.72f), Is.EqualTo(-1), "just inside the blaster slice");
        Assert.That(Index(0.72f, 0.7f), Is.EqualTo(0), "just past it, into the first weapon");
    }
}
