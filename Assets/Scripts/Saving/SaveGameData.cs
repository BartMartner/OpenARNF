using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[Serializable]
public class SaveGameData
{
    public bool started;
    public int seed;
    public string password;
    [JsonProperty(PropertyName = "time")]
    public float playTime;
    [JsonIgnore]
    public RoomLayout layout;
    [JsonProperty(PropertyName = "strt")]
    public Vector3 playerStart;
    [JsonProperty(PropertyName = "lstRm")]
    public Int2D lastRoom;
    [JsonProperty(PropertyName = "itCol")]
    public List<MajorItem> itemsCollected = new();
    [JsonProperty(PropertyName = "itPos")]
    public List<MajorItem> itemsPossessed = new();
    [JsonProperty(PropertyName = "itApl")]
    public HashSet<MajorItem> itemsApplied = new();
    [JsonProperty(PropertyName = "minTCol")]
    public List<MinorItemType> minorItemTypesCollected = new();
    [JsonProperty(PropertyName = "curItem")]
    public MajorItem currentActivatedItem;
    [JsonProperty(PropertyName = "hCol")]
    public int healthUpsCollected;
    [JsonProperty(PropertyName = "eCol")]
    public int energyUpsCollected;
    [JsonProperty(PropertyName = "dCol")]
    public int damageUpsCollected;
    [JsonProperty(PropertyName = "aCol")]
    public int attackUpsCollected;
    [JsonProperty(PropertyName = "sCol")]
    public int speedUpsCollected;
    [JsonProperty(PropertyName = "ssCol")]
    public int shotSpeedUpsCollected;
    [JsonProperty(PropertyName = "bots")]
    public int nanobots;
    [JsonProperty(PropertyName = "hlth")]
    public float playerHealth = Constants.startingHealth;
    [JsonProperty(PropertyName = "nrg")]
    public float playerEnergy = Constants.startingEnergy;
    [JsonProperty(PropertyName = "coop")]
    public List<PlayerSaveData> partners;
    [JsonProperty(PropertyName = "minCol")]
    public List<int> minorItemIdsCollected = new();
    [JsonProperty(PropertyName = "doors")]
    public List<int> doorsOpened = new();
    [JsonProperty(PropertyName = "visit")]
    public HashSet<string> roomsVisited = new();
    [JsonProperty(PropertyName = "disc")]
    public HashSet<string> roomsDiscovered = new();
    [JsonProperty(PropertyName = "rChmp")]
    public HashSet<string> roomsChampionsSpawned = new();
    [JsonProperty(PropertyName = "shpEmpt")]
    public List<string> shopsEmptied = new();
    [JsonProperty(PropertyName = "bossD")]
    public List<BossName> bossesDefeated = new();
    [JsonProperty(PropertyName = "ldrooms")]
    public List<string> lockDownRoomsCleared = new();
    [JsonProperty(PropertyName = "actSvPos")]
    public List<Int2D> activeSaveRoomPositions = new();
    [JsonProperty(PropertyName = "desSvPos")]
    public List<Int2D> destroyedSaveRoomPositions = new();
    [JsonProperty(PropertyName = "loose")]
    public Dictionary<string, List<LooseItemData>> looseItems = new();
    [JsonProperty(PropertyName = "mapSegs")]
    public Dictionary<string, AutomapSegmentState> automapSegmentStates = new();
    [JsonProperty(PropertyName = "scrp")]
    public int grayScrap;
    [JsonProperty(PropertyName = "rScrp")]
    public int redScrap;
    [JsonProperty(PropertyName = "gScrp")]
    public int greenScrap;
    [JsonProperty(PropertyName = "bScrp")]
    public int blueScrap;
    [JsonProperty(PropertyName = "tutCom")]
    public bool tutorialComplete;
    [JsonProperty(PropertyName = "plyrDed")]
    public bool playerDead;
    [JsonProperty(PropertyName = "rky")]
    public bool redKeyLit;
    [JsonProperty(PropertyName = "gky")]
    public bool greenKeyLit;
    [JsonProperty(PropertyName = "bky")]
    public bool blueKeyLit;
    [JsonProperty(PropertyName = "kky")]
    public bool blackKeyLit;
    
    [JsonProperty(PropertyName = "cmplt")]
    public bool runCompleted;

    //1.1.1.14
    [JsonProperty(PropertyName = "shrnUsd")]
    public Dictionary<ShrineType, int> shrinesUsed = new();

    //1.1.2.18
    [JsonProperty(PropertyName = "ints")]
    public Dictionary<string, int> otherInts = new();

    //1.1.2.20
    [JsonProperty(PropertyName = "prmsts")]
    public Dictionary<int, int> permanentStateObjects = new();

    [JsonProperty(PropertyName = "gmd")]
    public GameMode gameMode;

    //1.2.0.23
    [JsonProperty(PropertyName = "dscTel")]
    public List<Int2D> discoveredTeleporters = new();

    [JsonProperty(PropertyName = "trvgt")]
    public List<float> traversalItemCollectTimes = new();

    //1.6.0.32
    [JsonProperty(PropertyName = "rc")]
    public bool raceMode;
    [JsonProperty(PropertyName = "p2e")]
    public bool player2Entered;
    [JsonProperty(PropertyName = "p3e")]
    public bool player3Entered;
    [JsonProperty(PropertyName = "p4e")]
    public bool player4Entered;

    /// <summary>The custom map this run plays - a file path, or a built-in map's id - or null for a generated run.</summary>
    [JsonProperty(PropertyName = "cstmMap")]
    public string customMap;

    /// <summary>
    /// One player's state. Player one's lives in the top-level fields, which is all a save from before co-op has, so
    /// theirs is a copy to hand back to <see cref="SetPlayerData"/>. A partner with no slot yet starts with no
    /// stats but the items and position the run started with.
    /// </summary>
    public PlayerSaveData PlayerData(int playerId)
    {
        if (playerId == 0)
        {
            return new PlayerSaveData
            {
                energy = playerEnergy,
                energyUps = energyUpsCollected,
                damageUps = damageUpsCollected,
                attackUps = attackUpsCollected,
                speedUps = speedUpsCollected,
                shotSpeedUps = shotSpeedUpsCollected,
                nanobots = nanobots,
                grayScrap = grayScrap,
                redScrap = redScrap,
                greenScrap = greenScrap,
                blueScrap = blueScrap,
                activatedItem = currentActivatedItem,
                itemsPossessed = itemsPossessed,
                itemsApplied = itemsApplied,
                lastRoom = lastRoom,
                playerStart = playerStart,
            };
        }

        partners ??= new List<PlayerSaveData>();
        while (partners.Count < playerId)
        {
            partners.Add(new PlayerSaveData
            {
                activatedItem = currentActivatedItem,
                itemsPossessed = itemsPossessed.ToList(),
                itemsApplied = new HashSet<MajorItem>(itemsApplied),
                lastRoom = lastRoom,
                playerStart = playerStart,
            });
        }

        return partners[playerId - 1];
    }

    public void SetPlayerData(int playerId, PlayerSaveData data)
    {
        if (playerId > 0)
        {
            PlayerData(playerId);
            partners[playerId - 1] = data;
            return;
        }

        playerEnergy = data.energy;
        energyUpsCollected = data.energyUps;
        damageUpsCollected = data.damageUps;
        attackUpsCollected = data.attackUps;
        speedUpsCollected = data.speedUps;
        shotSpeedUpsCollected = data.shotSpeedUps;
        nanobots = data.nanobots;
        grayScrap = data.grayScrap;
        redScrap = data.redScrap;
        greenScrap = data.greenScrap;
        blueScrap = data.blueScrap;
        currentActivatedItem = data.activatedItem;
        itemsPossessed = data.itemsPossessed;
        itemsApplied = data.itemsApplied;
        lastRoom = data.lastRoom;
        playerStart = data.playerStart;
    }

    public void SetPosition(int playerId, Int2D room, Vector3 position)
    {
        var data = PlayerData(playerId);
        data.lastRoom = room;
        data.playerStart = position;
        SetPlayerData(playerId, data);
    }

    /// <summary>Puts every player in one place, for what moves them all together.</summary>
    public void SetAllPositions(Int2D room, Vector3 position)
    {
        SetPosition(0, room, position);
        for (var i = 0; i < partners?.Count; i++) { SetPosition(i + 1, room, position); }
    }

    [JsonIgnore]
    public bool allowAchievements => string.IsNullOrEmpty(password) && string.IsNullOrEmpty(customMap) &&
                                     _permitAchievements.HasFlag(gameMode);

    [JsonIgnore]
    private const GameMode _permitAchievements = GameMode.Normal | GameMode.MegaMap | GameMode.Exterminator | GameMode.BossRush;

    [JsonIgnore]
    public float corruption
    {
        get
        {
            try //there are strange instance where this code can get called not on the main thread
            {
                var fromRooms = Mathf.Clamp(roomsVisited.Count / 10f, 0, 1); //corruption hits 1 after 10 rooms
                var iCount = itemsCollected.Count((i) => ItemManager.items[i].isTraversalItem) - 1;

                float fromTraversalItems;
                if (gameMode != GameMode.MegaMap)
                {
                    fromTraversalItems = Mathf.Clamp(iCount, 0, 6); //every traversal item after the first increases corruption by 1
                }
                else
                {
                    if (iCount < 0) { iCount = 0; }
                    var totalItems = (layout != null && layout.itemOrder != null) ? layout.itemOrder.Count - 1 : 6;
                    var t = iCount / totalItems;
                    fromTraversalItems = Mathf.Lerp(0, 6, t); //for mega map
                }
                //max corruption is 7
                return fromRooms + fromTraversalItems;
            }
            catch
            {
                return 0;
            }
        }
    }

    [JsonIgnore]
    public float collectRate
    {
        get
        {
            try //there are strange instance where this code can get called not on the main thread
            {
                if (layout == null) return 0f;
                
                if (gameMode is GameMode.BossRush or GameMode.ClassicBossRush)
                {
                    return 0;
                }

                float totalItems = layout.traversalItemCount + layout.minorItemCount + layout.bonusItemsAdded.Count;
                    
                if(totalItems == 0)
                    return 0;
                    
                var majorItemsCollected = itemsCollected.FindAll((i) => layout.itemOrder.Contains(i) || layout.bonusItemsAdded.Contains(i)).Count;
                float totalItemsCollected = minorItemIdsCollected.Count + majorItemsCollected;
                return totalItemsCollected / totalItems;
            }
            catch
            {
                return 0;
            }
        }
    }
}
