using System.Linq;
using NUnit.Framework;

/// <summary>
/// Tests for the line format <see cref="PhantomSpec"/> reads and writes. It is the join between three
/// things that have to agree: the file a headless sweep reads, the window that edits it, and the "room to
/// author" column the demand report prints for pasting in. A parse and a write that disagree would show up
/// as a trial quietly running a different room than the one asked for, which is the failure this file
/// exists to catch.
/// </summary>
[TestFixture]
public class PhantomSpecTests
{
    private static PhantomSpec Parse(string line)
    {
        Assert.IsTrue(PhantomSpec.TryParse(line, out var spec), $"could not parse \"{line}\"");
        return spec;
    }

    [TestCase("Cave 2x1 all exits")]
    [TestCase("BuriedCity 1x1 R@0 D@0 L@0 x5")]
    [TestCase("ForestSlums 1x2 U@0 R@1 D@0 +path")]
    [TestCase("Cave 2x2 all exits +path@9 x2")]
    [TestCase("Cave 2x1 all exits +path:gap")]
    [TestCase("CrystalMines 3x3 all exits")]
    [TestCase("Glitch 2x3 R@1 L@0,2")]
    [TestCase("BuriedCity 1x1 R@0! D@0 L@0")]
    [TestCase("Cave 2x1 U@0,1 R@0! D@0,1 L@0!")]
    public void RoundTripsThroughTheLineFormat(string line)
    {
        Assert.AreEqual(line, Parse(line).ToLine());
    }

    /// <summary>
    /// Sides come back in U R D L order whatever order they were written in, so one room has one spelling
    /// and two lines meaning the same room compare equal. Worth pinning: the demand report prints that
    /// order, and a writer that preserved input order instead would make the file's rows stop matching it.
    /// </summary>
    [Test]
    public void NormalisesTheOrderSidesAreWrittenIn()
    {
        Assert.AreEqual("Glitch 2x3 R@1 L@0,2", Parse("Glitch 2x3 L@0,2 R@1").ToLine());
        //not every side, or this would come back as "all exits" and say nothing about ordering
        Assert.AreEqual("Cave 1x1 R@0 D@0 L@0", Parse("Cave 1x1 L@0 D@0 R@0").ToLine());
    }

    [Test]
    public void ReadsTheCellADoorSitsOn()
    {
        var spec = Parse("ForestSlums 1x2 U@0 R@1 D@0");

        //row 1 is the TOP cell of a 1x2 - the whole reason positions are in the format
        CollectionAssert.AreEqual(new[] { 1 }, spec.right);
        CollectionAssert.AreEqual(new[] { 0 }, spec.down);
        CollectionAssert.IsEmpty(spec.left);
    }

    /// <summary>
    /// A required door marks one the room already offers rather than adding a new one. Every one of the
    /// catalogue's 138 required exits also appears in possibleExits, and a phantom that broke that would be
    /// asking for a door the room does not have.
    /// </summary>
    [Test]
    public void ARequiredDoorIsAlsoADoor()
    {
        var spec = Parse("BuriedCity 1x1 R@0! D@0 L@0");

        CollectionAssert.AreEqual(new[] { 0 }, spec.right);
        Assert.IsTrue(spec.IsRequired(Direction.Right, 0));
        Assert.IsFalse(spec.IsRequired(Direction.Down, 0));
        Assert.AreEqual(1, spec.RequiredDoors().Count());
    }

    [Test]
    public void MarkingADoorRequiredAddsItWhenItWasNotThere()
    {
        var spec = Parse("Cave 2x2 R@0 L@0");
        spec.SetRequired(Direction.Up, 1, true);

        CollectionAssert.AreEqual(new[] { 1 }, spec.up);
        Assert.AreEqual("Cave 2x2 U@1! R@0 L@0", spec.ToLine());
    }

    /// <summary>
    /// "all exits" says every door is there and says nothing about which must be connected, so a room with
    /// anything required has to spell its sides out instead of using the shorthand.
    /// </summary>
    [Test]
    public void RequiredDoorsGiveUpTheAllExitsShorthand()
    {
        var spec = Parse("Cave 1x1 all exits");
        Assert.AreEqual("Cave 1x1 all exits", spec.ToLine());

        spec.SetRequired(Direction.Down, 0, true);
        Assert.AreEqual("Cave 1x1 U@0 R@0 D@0! L@0", spec.ToLine());
    }

    [Test]
    public void AllExitsFillsEverySideToTheRoomsSize()
    {
        var configuration = Parse("Cave 2x3 all exits").Configuration();

        Assert.IsTrue(configuration.IsAllExit);
        Assert.AreEqual(2, configuration.DoorsOn(Direction.Up));
        Assert.AreEqual(3, configuration.DoorsOn(Direction.Left));
    }

    /// <summary>
    /// The older spelling, from before the demand report printed cells. It fills from the bottom, which is
    /// a guess at which room was meant - so it has to keep working, and has to come back out as the cells
    /// it actually chose rather than as the count it was given.
    /// </summary>
    [Test]
    public void BareCountsStillParseAndComeBackAsCells()
    {
        Assert.AreEqual("Cave 1x2 R@0 L@0", Parse("Cave 1x2 R1 L1").ToLine());
        Assert.AreEqual("Cave 1x3 L@0,1", Parse("Cave 1x3 L2").ToLine());
    }

    [Test]
    public void PathKindsSurviveTheRoundTrip()
    {
        Assert.AreEqual(PhantomSpec.PathKind.None, Parse("Cave 2x1 all exits").path);
        Assert.AreEqual(PhantomSpec.PathKind.Free, Parse("Cave 2x1 all exits +path").path);
        Assert.AreEqual(PhantomSpec.PathKind.Gap, Parse("Cave 2x1 all exits +path:gap").path);
        Assert.AreEqual(PhantomSpec.PathKind.Pierce, Parse("Cave 2x1 all exits +path:pierce").path);

        var jump = Parse("Cave 2x1 all exits +path@10.5");
        Assert.AreEqual(PhantomSpec.PathKind.Jump, jump.path);
        Assert.AreEqual(10.5f, jump.pathJump, 0.001f);
    }

    [Test]
    public void APathBecomesRealLimitationsOnlyWhenThereIsOne()
    {
        Assert.IsNull(Parse("Cave 2x1 all exits").PathLimitations());
        Assert.AreEqual(0f, Parse("Cave 2x1 all exits +path").PathLimitations().requiredJumpHeight);
        Assert.AreEqual(9f, Parse("Cave 2x1 all exits +path@9").PathLimitations().requiredJumpHeight);
        Assert.IsTrue(Parse("Cave 2x1 all exits +path:gap").PathLimitations().requiresGroundedSmallGaps);
    }

    [TestCase("Cave 1x1 all exits +path", TestName = "a 1x1 cannot be split in two")]
    [TestCase("Cave 1x1 R@3", TestName = "a door on a cell the room does not have")]
    [TestCase("Cave 2x2 x2", TestName = "a room with no doors is not a room")]
    [TestCase("Atlantis 1x1 all exits", TestName = "an environment that does not exist")]
    [TestCase("Cave 0x2 all exits", TestName = "a room with no size")]
    [TestCase("Cave 2x1 all exits x0", TestName = "no copies of it")]
    [TestCase("Cave 2x1 all exits +path:sideways", TestName = "a gate nothing can express")]
    [TestCase("Cave", TestName = "a size and nothing else")]
    public void RefusesWhatCannotBeBuilt(string line)
    {
        Assert.IsFalse(PhantomSpec.TryParse(line, out _));
    }

    /// <summary>
    /// The window writes what the trial reads, so a spec built by clicking has to survive the file. This is
    /// the path that would break silently: the window would show one room and the sweep would run another.
    /// </summary>
    [Test]
    public void ASpecBuiltByHandSurvivesTheFile()
    {
        var built = new PhantomSpec
        {
            environment = EnvironmentType.BuriedCity,
            size = new Int2D(2, 2),
            copies = 3,
            path = PhantomSpec.PathKind.Jump,
            pathJump = 9f,
            up = { 0, 1 },
            right = { 1 },
            down = { 0 },
            left = { 0, 1 },
        };

        var reread = Parse(built.ToLine());

        Assert.AreEqual(built.ToLine(), reread.ToLine());
        Assert.AreEqual(built.environment, reread.environment);
        Assert.AreEqual(built.size, reread.size);
        Assert.AreEqual(built.copies, reread.copies);
        CollectionAssert.AreEqual(built.right, reread.right);
    }
}
