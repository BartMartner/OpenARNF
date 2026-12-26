using System.Linq;
using NUnit.Framework;

/// <summary>
/// Tests for the naming audit. The last case runs it over the real room data and expects silence - it is
/// a canary for a room whose environmentType was left on whatever scene it was duplicated from, which is
/// otherwise only visible as that environment's catalogue quietly being one room short.
/// </summary>
[TestFixture]
public class RoomNamingAuditTests
{
    private static RoomInfo Room(string sceneName, EnvironmentType environment,
        RoomType roomType = RoomType.None)
    {
        return new RoomInfo
        {
            sceneName = sceneName, environmentType = environment, roomType = roomType,
            size = new Int2D(1, 1),
        };
    }

    // ---- the rule --------------------------------------------------------------------------------

    [TestCase(EnvironmentType.Surface, "Surface")]
    [TestCase(EnvironmentType.CoolantSewers, "CoolantSewers")]
    [TestCase(EnvironmentType.ForestSlums, "Forest")]
    public void NameFragment_IsTheEnumName_ExceptForForestSlums(EnvironmentType environment, string expected)
    {
        Assert.AreEqual(expected, RoomNamingAudit.NameFragmentFor(environment));
    }

    [Test]
    public void ARoomNamedForItsOwnEnvironment_Matches()
    {
        Assert.IsTrue(RoomNamingAudit.NameMatchesEnvironment(Room("Cave1x2VeryHighLeft02", EnvironmentType.Cave)));
    }

    /// <summary>The bug this exists for: Surface art and a Surface name, filed under Cave.</summary>
    [Test]
    public void ARoomNamedForAnotherEnvironment_IsAMismatch()
    {
        Assert.IsFalse(RoomNamingAudit.NameMatchesEnvironment(
            Room("Surface1x1JumpLeftDown", EnvironmentType.Cave)));
    }

    /// <summary>ForestSlums rooms are named both ways, and the shorter form has to be accepted.</summary>
    [TestCase("Forest1x1JumpLeft")]
    [TestCase("ForestSlums3x2Start01")]
    public void AForestSlumsRoom_MayUseEitherSpelling(string sceneName)
    {
        Assert.IsTrue(RoomNamingAudit.NameMatchesEnvironment(Room(sceneName, EnvironmentType.ForestSlums)));
    }

    /// <summary>
    /// A transition room is filed under the environment it leads out of, so the leading half of the name
    /// is the one that has to agree. Accepting either half would let the whole family swap environments
    /// unnoticed, which is the same mistake in a larger size.
    /// </summary>
    [Test]
    public void ATransitionRoom_IsNamedForTheEnvironmentItLeaves()
    {
        Assert.IsTrue(RoomNamingAudit.NameMatchesEnvironment(
            Room("CavesToBuriedCity01", EnvironmentType.Cave, RoomType.TransitionRoom)));
        Assert.IsFalse(RoomNamingAudit.NameMatchesEnvironment(
            Room("CavesToBuriedCity01", EnvironmentType.BuriedCity, RoomType.TransitionRoom)));
    }

    /// <summary>
    /// Starting rooms run the other way round - named for where the player comes from, filed under where
    /// they arrive - so they are only asked to mention their environment at all.
    /// </summary>
    [TestCase("ForestToCaveStart01", EnvironmentType.Cave)]
    [TestCase("SurfaceToCoolantSewersStart01", EnvironmentType.CoolantSewers)]
    [TestCase("CaveStart01", EnvironmentType.Cave)]
    public void ACrossEnvironmentStartingRoom_MayNameItsEnvironmentSecond(string sceneName,
        EnvironmentType environment)
    {
        Assert.IsTrue(RoomNamingAudit.NameMatchesEnvironment(Room(sceneName, environment, RoomType.StartingRoom)));
    }

    /// <summary>The relaxation is only a relaxation: a starting room still has to name its environment.</summary>
    [Test]
    public void AStartingRoomThatNeverMentionsItsEnvironment_IsStillAMismatch()
    {
        Assert.IsFalse(RoomNamingAudit.NameMatchesEnvironment(
            Room("Surface1x2Start01", EnvironmentType.Factory, RoomType.StartingRoom)));
    }

    // ---- the real data ---------------------------------------------------------------------------

    [Test]
    public void EveryRoomInTheProject_IsNamedForItsEnvironment()
    {
        var rooms = RoomCatalog.Load(null).Values.SelectMany(lists => lists.AllRoomInfos()).ToList();

        Assert.IsNotEmpty(rooms, "no room data loaded - the check would pass vacuously");

        var mismatches = RoomNamingAudit.Mismatches(rooms);

        Assert.IsEmpty(mismatches, "rooms whose name disagrees with their environmentType:\n    " +
                                   string.Join("\n    ", mismatches.Select(RoomNamingAudit.Describe)));
    }
}
