using System.Collections.Generic;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

public class CoOpSaveDataTests
{
    private const MajorItem Owned = (MajorItem)1;
    private const MajorItem Other = (MajorItem)2;

    private static SaveGameData Game() => new()
    {
        grayScrap = 7,
        energyUpsCollected = 3,
        currentActivatedItem = Owned,
        itemsPossessed = new List<MajorItem> { Owned },
        itemsApplied = new HashSet<MajorItem> { Owned },
        lastRoom = new Int2D(4, 5),
        playerStart = new Vector3(1, 2, 0),
    };

    [Test]
    public void PlayerOneReadsTheTopLevelFields_AndMakesNoPartners()
    {
        var game = Game();
        var data = game.PlayerData(0);

        Assert.AreEqual(7, data.grayScrap);
        Assert.AreEqual(3, data.energyUps);
        Assert.IsTrue(new Int2D(4, 5) == data.lastRoom);
        Assert.IsNull(game.partners);
    }

    [Test]
    public void PlayerOneWritesTheTopLevelFields()
    {
        var game = Game();
        var data = game.PlayerData(0);
        data.grayScrap = 9;
        data.lastRoom = new Int2D(6, 7);
        game.SetPlayerData(0, data);

        Assert.AreEqual(9, game.grayScrap);
        Assert.IsTrue(new Int2D(6, 7) == game.lastRoom);
    }

    [Test]
    public void NewPartner_StartsFromDefaults_WithTheStartingItemsAndPosition()
    {
        var game = Game();
        var partner = game.PlayerData(1);

        Assert.AreEqual(0, partner.grayScrap);
        Assert.AreEqual(0, partner.energyUps);
        Assert.AreEqual(Constants.startingEnergy, partner.energy);
        Assert.AreEqual(Owned, partner.activatedItem);
        CollectionAssert.AreEqual(new[] { Owned }, partner.itemsPossessed);
        Assert.IsTrue(new Int2D(4, 5) == partner.lastRoom);
        Assert.AreEqual(new Vector3(1, 2, 0), partner.playerStart);

        partner.itemsPossessed.Add(Other);
        Assert.AreEqual(1, game.itemsPossessed.Count, "a partner's items are their own");
    }

    [Test]
    public void SetPosition_MovesOnlyThatPlayer_AndSetAllPositions_MovesEveryone()
    {
        var game = Game();
        game.PlayerData(1);

        game.SetPosition(1, new Int2D(8, 8), Vector3.one);
        Assert.IsTrue(new Int2D(4, 5) == game.lastRoom);
        Assert.IsTrue(new Int2D(8, 8) == game.partners[0].lastRoom);

        game.SetAllPositions(new Int2D(2, 2), Vector3.zero);
        Assert.IsTrue(new Int2D(2, 2) == game.lastRoom);
        Assert.IsTrue(new Int2D(2, 2) == game.partners[0].lastRoom);
    }

    [Test]
    public void Partner_RoundTripsThroughJson()
    {
        var game = Game();
        var partner = game.PlayerData(1);
        partner.lastRoom = new Int2D(9, 3);
        partner.playerStart = new Vector3(5, 6, 0);
        partner.itemsPossessed = new List<MajorItem> { Owned, Other };

        var json = JsonConvert.SerializeObject(game, JsonSettings.write);
        var loaded = JsonConvert.DeserializeObject<SaveGameData>(json, JsonSettings.read);

        Assert.IsTrue(new Int2D(9, 3) == loaded.partners[0].lastRoom);
        Assert.AreEqual(new Vector3(5, 6, 0), loaded.partners[0].playerStart);
        CollectionAssert.AreEqual(partner.itemsPossessed, loaded.partners[0].itemsPossessed);
        Assert.IsTrue(new Int2D(4, 5) == loaded.lastRoom);
    }
}
