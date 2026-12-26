using System.Collections.Generic;
using NUnit.Framework;

[TestFixture]
public class SaveSlotDataTests
{
    private static SaveSlotData Slot()
    {
        return new SaveSlotData
        {
            slotNumber = 1,
            achievements = new List<AchievementID> { AchievementID.ForestSlums, AchievementID.CoolantSewers },
            environmentsDiscovered = new List<EnvironmentType> { EnvironmentType.Cave },
            blood = false,
            activeGameData = new SaveGameData { seed = 42 },
        };
    }

    [Test]
    public void CopyWithoutRunKeepsTheSlotsUnlocksAndSettings()
    {
        var copy = Slot().CopyWithoutRun(SaveGameManager.PlaytestSlot);

        CollectionAssert.AreEqual(new[] { AchievementID.ForestSlums, AchievementID.CoolantSewers }, copy.achievements);
        CollectionAssert.AreEqual(new[] { EnvironmentType.Cave }, copy.environmentsDiscovered);
        Assert.IsFalse(copy.blood);
    }

    [Test]
    public void CopyWithoutRunHasTheNewSlotNumberAndNoRun()
    {
        var copy = Slot().CopyWithoutRun(SaveGameManager.PlaytestSlot);

        Assert.AreEqual(SaveGameManager.PlaytestSlot, copy.slotNumber);
        Assert.IsNull(copy.activeGameData);
    }

    [Test]
    public void CopyWithoutRunSharesNothingWithTheOriginal()
    {
        var original = Slot();
        var copy = original.CopyWithoutRun(SaveGameManager.PlaytestSlot);

        copy.achievements.Add(AchievementID.CrystalMines);
        copy.environmentsDiscovered.Clear();

        Assert.AreEqual(2, original.achievements.Count);
        Assert.AreEqual(1, original.environmentsDiscovered.Count);
        Assert.IsNotNull(original.activeGameData);
        Assert.AreEqual(1, original.slotNumber);
    }

    [Test]
    public void ThePlaytestSlotIsNotOneTheFileScreenLists()
    {
        Assert.That(SaveGameManager.PlaytestSlot, Is.Not.InRange(0, 2));
    }
}
