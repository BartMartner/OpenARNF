using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// Unit tests for the room catalogue's filtering and bucketing, without loading the real Resources folder.
/// </summary>
[TestFixture]
public class RoomCatalogTests
{
    private static RoomInfo RoomOf(RoomType roomType, EnvironmentType environment = EnvironmentType.Cave,
        string name = null)
    {
        return new RoomInfo
        {
            sceneName = name ?? $"{environment}{roomType}",
            roomType = roomType,
            environmentType = environment,
            size = new Int2D(1, 1),
        };
    }

    private static RoomInfo WithMinorItemLocations(RoomInfo info, bool alongPathOnly = false)
    {
        info.minorItemLocations.Add(new MinorItemSpawnInfo());
        info.minorItemAlongPathOnly = alongPathOnly;
        return info;
    }

    // ---- IsAvailable -----------------------------------------------------------------------------

    /// <summary>A null achievement list means everything is unlocked - the debug allAchievements path.</summary>
    [Test]
    public void IsAvailable_NullAchievements_AllowsEverything()
    {
        var gated = RoomOf(RoomType.None, EnvironmentType.CrystalMines);
        gated.requiredAchievements = new List<AchievementID> { AchievementID.TheTraitor };

        Assert.IsTrue(RoomCatalog.IsAvailable(gated, null));
    }

    [TestCase(EnvironmentType.CoolantSewers, AchievementID.CoolantSewers)]
    [TestCase(EnvironmentType.CrystalMines, AchievementID.CrystalMines)]
    public void IsAvailable_OptionalEnvironments_RequireTheirOwnAchievement(
        EnvironmentType environment, AchievementID achievement)
    {
        var room = RoomOf(RoomType.None, environment);

        Assert.IsFalse(RoomCatalog.IsAvailable(room, new List<AchievementID>()),
            "locked without the achievement");
        Assert.IsTrue(RoomCatalog.IsAvailable(room, new List<AchievementID> { achievement }));
    }

    [Test]
    public void IsAvailable_RequiredAchievements_MustAllBeHeld()
    {
        var room = RoomOf(RoomType.None);
        room.requiredAchievements = new List<AchievementID>
        {
            AchievementID.TheTraitor,
            AchievementID.AllyBot,
        };

        Assert.IsFalse(RoomCatalog.IsAvailable(room, new List<AchievementID> { AchievementID.TheTraitor }),
            "holding only one of the two is not enough");
        Assert.IsTrue(RoomCatalog.IsAvailable(room,
            new List<AchievementID> { AchievementID.TheTraitor, AchievementID.AllyBot }));
    }

    [Test]
    public void IsAvailable_NoRequirements_IsAlwaysAllowed()
    {
        Assert.IsTrue(RoomCatalog.IsAvailable(RoomOf(RoomType.None), new List<AchievementID>()));
    }

    // ---- Sort ------------------------------------------------------------------------------------

    [Test]
    public void Sort_GivesEveryEnvironmentAnEntry()
    {
        var sorted = RoomCatalog.Sort(new List<RoomInfo>(), null);

        foreach (EnvironmentType env in System.Enum.GetValues(typeof(EnvironmentType)))
        {
            Assert.IsTrue(sorted.ContainsKey(env), $"{env} should have an entry even with no rooms");
        }
    }

    [TestCase(RoomType.StartingRoom)]
    [TestCase(RoomType.TransitionRoom)]
    [TestCase(RoomType.MegaBeast)]
    [TestCase(RoomType.BossRoom)]
    [TestCase(RoomType.SaveRoom)]
    [TestCase(RoomType.Teleporter)]
    [TestCase(RoomType.Shop)]
    [TestCase(RoomType.Shrine)]
    [TestCase(RoomType.OtherSpecial)]
    public void Sort_FilesEachRoomTypeIntoItsOwnList(RoomType roomType)
    {
        var room = RoomOf(roomType);

        var lists = RoomCatalog.Sort(new[] { room }, null)[EnvironmentType.Cave];

        CollectionAssert.Contains(lists.GetList(roomType), room);
    }

    [Test]
    public void Sort_UnrecognisedRoomType_FallsIntoGeneralRooms()
    {
        var room = RoomOf(RoomType.None);

        var lists = RoomCatalog.Sort(new[] { room }, null)[EnvironmentType.Cave];

        CollectionAssert.Contains(lists.generalRoomInfos, room);
    }

    /// <summary>
    /// The two minor-item rules are opposites and easy to get backwards: an item room counts whenever it
    /// has locations at all, a general room only when those locations are *not* path-only.
    /// </summary>
    [Test]
    public void Sort_ItemRoomWithMinorItemLocations_IsAlsoAMinorItemRoom()
    {
        var room = WithMinorItemLocations(RoomOf(RoomType.ItemRoom));

        var lists = RoomCatalog.Sort(new[] { room }, null)[EnvironmentType.Cave];

        CollectionAssert.Contains(lists.majorItemRoomInfos, room);
        CollectionAssert.Contains(lists.minorItemRoomInfos, room);
    }

    [Test]
    public void Sort_GeneralRoomWithPathOnlyLocations_IsNotAMinorItemRoom()
    {
        var pathOnly = WithMinorItemLocations(RoomOf(RoomType.None, name: "PathOnly"), alongPathOnly: true);
        var normal = WithMinorItemLocations(RoomOf(RoomType.None, name: "Normal"));

        var lists = RoomCatalog.Sort(new[] { pathOnly, normal }, null)[EnvironmentType.Cave];

        CollectionAssert.Contains(lists.generalRoomInfos, pathOnly);
        CollectionAssert.DoesNotContain(lists.minorItemRoomInfos, pathOnly);
        CollectionAssert.Contains(lists.minorItemRoomInfos, normal);
    }

    [Test]
    public void Sort_RoomWithNoMinorItemLocations_IsNotAMinorItemRoom()
    {
        var room = RoomOf(RoomType.None);

        var lists = RoomCatalog.Sort(new[] { room }, null)[EnvironmentType.Cave];

        CollectionAssert.IsEmpty(lists.minorItemRoomInfos);
    }

    [Test]
    public void Sort_SkipsRoomsTheAchievementsDoNotUnlock()
    {
        var allowed = RoomOf(RoomType.None, EnvironmentType.Cave, "Allowed");
        var gated = RoomOf(RoomType.None, EnvironmentType.CrystalMines, "Gated");

        var sorted = RoomCatalog.Sort(new[] { allowed, gated }, new List<AchievementID>());

        CollectionAssert.Contains(sorted[EnvironmentType.Cave].generalRoomInfos, allowed);
        CollectionAssert.IsEmpty(sorted[EnvironmentType.CrystalMines].generalRoomInfos);
    }

    [Test]
    public void Sort_BucketsByEnvironment()
    {
        var cave = RoomOf(RoomType.None, EnvironmentType.Cave, "Cave");
        var factory = RoomOf(RoomType.None, EnvironmentType.Factory, "Factory");

        var sorted = RoomCatalog.Sort(new[] { cave, factory }, null);

        CollectionAssert.AreEqual(new[] { cave }, sorted[EnvironmentType.Cave].generalRoomInfos);
        CollectionAssert.AreEqual(new[] { factory }, sorted[EnvironmentType.Factory].generalRoomInfos);
    }

    /// <summary>
    /// Generation draws from these lists by weighted index, so the order rooms arrive in has to survive
    /// sorting - reordering it would change every seed.
    /// </summary>
    [Test]
    public void Sort_PreservesInputOrderWithinAList()
    {
        var rooms = Enumerable.Range(0, 5)
            .Select(i => RoomOf(RoomType.None, EnvironmentType.Cave, $"Room{i}"))
            .ToArray();

        var lists = RoomCatalog.Sort(rooms, null)[EnvironmentType.Cave];

        CollectionAssert.AreEqual(rooms, lists.generalRoomInfos);
    }
}
