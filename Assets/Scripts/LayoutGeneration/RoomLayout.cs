using System.Collections.Generic;
using System;
using UnityEngine;
using System.Linq;
using Newtonsoft.Json;

[Serializable]
public class RoomLayout
{
    public const int standardWidth = 52;
    public const int standardHeight = 40;
    public const int standardTraversalItemCount = 7;
    public const int standardMinorItemCount = 32;

    [JsonProperty(PropertyName = "strtPos")]
    public Int2D startingPosition;
    public int seed;
    public int width;
    public int height;
    [JsonProperty(PropertyName = "travItm")]
    public int traversalItemCount;
    [JsonProperty(PropertyName = "minItmCnt")]
    public int minorItemCount;
    [JsonProperty(PropertyName = "minItm")]
    public List<MinorItemType> minorItemsAdded = new();
    [JsonProperty(PropertyName = "rmAbs")]
    public List<RoomAbstract> roomAbstracts = new();
    [JsonProperty(PropertyName = "itmOrd")]
    public List<MajorItem> itemOrder;
    [JsonProperty(PropertyName = "nonTravs")]
    public List<MajorItem> allNonTraversalItemsAdded = new();
    [JsonProperty(PropertyName = "bonusItms")]
    public List<MajorItem> bonusItemsAdded = new();
    [JsonProperty(PropertyName = "shopItms")]
    public List<MajorItem> shopItemsAdded = new();
    [JsonProperty(PropertyName = "envLims")]
    public Dictionary<EnvironmentType, Rect> environmentLimits = new();
    [JsonProperty(PropertyName = "travCaps")]
    public List<TraversalCapabilities> traversalCapabilities;
    [JsonProperty(PropertyName = "rmCnt")]
    public Dictionary<string, int> roomCounts = new();
    [JsonProperty(PropertyName = "bosses")]
    public List<BossName> bossesAdded = new();
    [JsonProperty(PropertyName = "itmCnt")]
    public int traversalItemsAdded;
    [JsonProperty(PropertyName = "ptrnid")]
    public int patternID;
    /// <summary>The pattern a map maker map was generated from, by name; null for any other layout.</summary>
    [JsonProperty(PropertyName = "ptrnName")]
    public string patternName;
    [JsonProperty(PropertyName = "glch")]
    public bool hasGlitchWorld;
    [JsonProperty(PropertyName = "pswrd")]
    public string password;
    [JsonProperty(PropertyName = "gameMode")]
    public GameMode gameMode = GameMode.Normal;
    [JsonProperty(PropertyName = "envOrdr")]
    public EnvironmentType[] environmentOrder;

    [JsonIgnore]
    //Meant to help with certain layout stuff. First intended for linking up glitch world
    public List<LayoutPathInfo> pathInfos = new ();

    [JsonIgnore]
    //to place teleporters
    public List<int> connectingPaths = new ();

    [JsonIgnore]
    public LayoutPattern pattern;

    /// <summary>
    /// Branches saved for later connection
    /// </summary>
    [JsonProperty(PropertyName = "conBrnch")]
    public Dictionary<string, int> connectorBranches = new ();

    [JsonProperty(PropertyName = "StrtPsv")]
    public MajorItem startingPassiveItem;
    [JsonProperty(PropertyName = "StrtAct")]
    public MajorItem startingActivatedItem;
    [JsonProperty(PropertyName = "StrtMin")]
    public MinorItemType startingMinorItem;
    [JsonProperty(PropertyName = "StrtWep")]
    public MajorItem startingWeapon;
    [JsonProperty(PropertyName = "StrtOrb")]
    public MajorItem startingFollower;

    //grid with positional indices to rooms corresponding to those positions
    [JsonProperty]
    private int[,] _grid;

    private Dictionary<string, int> _backUpConnectorBranches;
    private List<BossName> _backUpBossesAdded;
    private List<RoomAbstract> _backUpRoomAbstracts;    
    private Dictionary<string, int> _backUpRoomCounts;
    private List<MinorItemType> _backUpMinorItemsAdded;    
    private List<MajorItem> _backupAllNonTraversalItemsAdded;    
    private List<MajorItem> _backupBonusItemsAdded;    
    private List<MajorItem> _backupShopItemsAdded;
    private List<LayoutPathInfo> _backupPathInfos;
    private int[,] _backUpGrid;

    public void Initialize(LayoutPattern pattern)
    {
        this.pattern = pattern;
        Initialize(pattern.width, pattern.height, pattern.minorItemCount, pattern.traversalItemCount);
    }

    public void Initialize(int width, int height, int minorItemCount, int traversalItemCount)
    {
        this.traversalItemCount = traversalItemCount;
        this.minorItemCount = minorItemCount;
        this.width = width;
        this.height = height;

        _grid = new int[width, height];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                _grid[x, y] = -1;
            }
        }

        traversalItemsAdded = 0;

        startingActivatedItem = MajorItem.None;
        startingFollower = MajorItem.None;
        startingPassiveItem = MajorItem.None;
        startingMinorItem = MinorItemType.None;
        startingWeapon = MajorItem.None;

        roomAbstracts.Clear();
        roomCounts.Clear();
        bossesAdded.Clear();
        minorItemsAdded.Clear();
        allNonTraversalItemsAdded.Clear();
        bonusItemsAdded.Clear();
        shopItemsAdded.Clear();
        connectorBranches.Clear();
    }

    public void SetEnvironmentOrder(List<LayoutGenerationSegment> segments)
    {
        var order = new HashSet<EnvironmentType>();
        foreach (var segment in segments.Where(segment => segment.environmentType is not (EnvironmentType.Glitch or EnvironmentType.BeastGuts)))
        {
            order.Add(segment.environmentType);
        }
        order.Add(EnvironmentType.BeastGuts);
        order.Add(EnvironmentType.Glitch);

        environmentOrder = order.ToArray();
    }

    public void CreateUndo()
    {
        _backUpGrid = _grid.Clone() as int[,];
        _backUpRoomCounts = new Dictionary<string, int>(roomCounts);
        _backUpBossesAdded = new List<BossName>(bossesAdded);
        _backUpConnectorBranches = new Dictionary<string, int>(connectorBranches);
        _backUpMinorItemsAdded = new List<MinorItemType>(minorItemsAdded);
        _backupAllNonTraversalItemsAdded = new List<MajorItem>(allNonTraversalItemsAdded);
        _backupBonusItemsAdded = new List<MajorItem>(bonusItemsAdded);
        _backupShopItemsAdded = new List<MajorItem>(shopItemsAdded);

        _backUpRoomAbstracts = new List<RoomAbstract>();
        foreach (var room in roomAbstracts)
        {
            _backUpRoomAbstracts.Add(new RoomAbstract(room));
        }

        _backupPathInfos = new List<LayoutPathInfo>();
        foreach (var info in pathInfos)
        {
            _backupPathInfos.Add(new LayoutPathInfo(info));
        }
    }

    public void Undo()
    {
        Debug.Log("Layout Undo Called");
        if (_backUpGrid == null || _backUpRoomAbstracts == null)
        {
            Debug.LogError("Call CreateUndo before calling Undo!");
            return;
        }

        _grid = _backUpGrid.Clone() as int[,];
        var maxCount = roomAbstracts.Count > _backUpRoomAbstracts.Count ? roomAbstracts.Count : _backUpRoomAbstracts.Count;

        for (var i = 0; i < maxCount; i++)
        {
            var backUp = i < _backUpRoomAbstracts.Count ? _backUpRoomAbstracts[i] : null;
            if (i < roomAbstracts.Count)
            {
                if (backUp != null)
                {
                    roomAbstracts[i].CopyFrom(backUp);
                }
                else
                {
                    roomAbstracts[i] = null;
                }
            }
            else if (backUp != null)
            {
                roomAbstracts.Add(backUp);
            }
        }

        roomAbstracts.RemoveAll(r => r == null);

        pathInfos = new List<LayoutPathInfo>(_backupPathInfos);
        roomCounts = new Dictionary<string, int>(_backUpRoomCounts);
        connectorBranches = new Dictionary<string, int>(_backUpConnectorBranches);
        bossesAdded = new List<BossName>(_backUpBossesAdded);
        minorItemsAdded = new List<MinorItemType>(_backUpMinorItemsAdded);
        allNonTraversalItemsAdded = new List<MajorItem>(_backupAllNonTraversalItemsAdded);
        bonusItemsAdded = new List<MajorItem>(_backupBonusItemsAdded);
        shopItemsAdded = new List<MajorItem>(_backupShopItemsAdded);

        _backUpGrid = null;
        _backUpRoomAbstracts = null;
        _backupPathInfos = null;
        _backUpRoomCounts = null;
        _backUpBossesAdded = null;
        _backUpMinorItemsAdded = null;
        _backupAllNonTraversalItemsAdded = null;
        _backupBonusItemsAdded = null;
        _backupShopItemsAdded = null;
    }

    public bool ValidRoomPlacement(Int2D position, Int2D size, int buffer = 0)
    {
        return grid.ValidRoomPlacement(position, size, buffer);
    }
    
    /// <summary>A read-only view of the room grid, for the many searches that want nothing else.</summary>
    public RoomGrid grid => new(_grid, roomAbstracts, width, height);

    public bool ContainsPosition(Int2D position)
    {
        return grid.Contains(position);
    }

    public bool ContainsPosition(Int2D position, EnvironmentType environmentType)
    {
        if (environmentLimits.TryGetValue(environmentType, out var limit))
            return limit.ContainsGridPosition(position);
        
        Debug.LogError("ContainsPosition called for " + environmentType + " when layout does not contain " + environmentType);
        return false;

    }

    //TODO: Create a bool TryAddRoom(RoomAbstract roomAbstract) method that's more secure?
    public RoomAbstract Add(RoomAbstract roomAbstract, int roomSeed)
    {
        var roomIndex = -1;

        if (roomAbstracts.Contains(roomAbstract))
        {
            roomIndex = roomAbstracts.IndexOf(roomAbstract);
        }
        else
        {
            roomAbstracts.Add(roomAbstract);
            roomIndex = roomAbstracts.Count - 1;
        }

        roomAbstract.index = roomIndex;
        var positionX = roomAbstract.gridPosition.x;
        var positionY = roomAbstract.gridPosition.y;

        for (var x = 0; x < roomAbstract.width; x++)
        {
            for (var y = 0; y < roomAbstract.height; y++)
            {
                var p = new Int2D(positionX + x, positionY - y);
                if(_grid[p.x, p.y] == roomIndex)
                {
                    continue;
                }
                
                if (_grid[p.x, p.y] == -1)
                {
                    _grid[p.x, p.y] = roomIndex;
                }
                else
                {
                    Debug.LogError("Attempting to add room (" + roomAbstract.assignedRoomInfo.sceneName + ") " +
                        "over top of an existing room(" + GetRoomAtPositon(p).assignedRoomInfo.sceneName + ") at position " + p);
                }
            }
        }
        
        roomAbstract.seed = roomSeed;

        if (roomAbstract.isStartingRoom)
        {
            startingPosition = roomAbstract.gridPosition;
        }

        if (!roomCounts.TryAdd(roomAbstract.assignedRoomInfo.sceneName, 1))
        {
            roomCounts[roomAbstract.assignedRoomInfo.sceneName]++;
        }

        return roomAbstract;
    }

    /// <summary>
    /// Takes a room back off the grid. Every room after it shifts down an index, and the grid is renumbered
    /// to match.
    /// </summary>
    public void Remove(RoomAbstract roomAbstract)
    {
        var roomIndex = roomAbstracts.IndexOf(roomAbstract);
        if (roomIndex < 0) return;

        roomAbstracts.RemoveAt(roomIndex);

        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                if (_grid[x, y] == roomIndex) _grid[x, y] = -1;
                else if (_grid[x, y] > roomIndex) _grid[x, y]--;
            }
        }

        for (var i = roomIndex; i < roomAbstracts.Count; i++)
        {
            roomAbstracts[i].index = i;
        }

        var sceneName = roomAbstract.assignedRoomInfo?.sceneName;
        if (sceneName != null && roomCounts.TryGetValue(sceneName, out var count))
        {
            if (count <= 1) roomCounts.Remove(sceneName);
            else roomCounts[sceneName] = count - 1;
        }
    }

    public RoomAbstract WeightedRoomPick(List<RoomAbstract> roomAbstracts, MicrosoftRandom random, bool sizeBonus = false)
    {
        var list = new List<RoomInfo>();
        foreach (var a in roomAbstracts)
        {
            list.Add(a.assignedRoomInfo);
        }

        var pick = WeightedRoomPick(list, random, sizeBonus);
        var i = list.IndexOf(pick);
        return roomAbstracts[i];
    }

    public RoomInfo WeightedRoomPick(List<RoomInfo> roomInfos, MicrosoftRandom random, bool sizeBonus = false)
    {
        var weights = new Dictionary<String, float>();
        float roomWeight;
        var totalWeight = 0f;

        foreach (var room in roomInfos)
        {
            if (roomCounts.TryGetValue(room.sceneName, out var roomCount))
            {
                var divisor = (room.size.x == 1 && room.size.y == 1) ? ((roomCount + 2) * (roomCount + 1)) : ((roomCount + 1) * (roomCount + 1));
                roomWeight = room.baseWeight / divisor;
            }
            else
            {
                roomWeight = room.baseWeight;
            }

            if (sizeBonus)
            {
                if (room.size.x > 1)
                {
                    roomWeight *= 4;
                }

                if (room.size.y > 1)
                {
                    roomWeight *= 4;
                }
            }

            weights.Add(room.sceneName, roomWeight);
            totalWeight += roomWeight;
        }

        var rand = random.value;
        foreach (var room in roomInfos)
        {
            roomWeight = weights[room.sceneName];
            var probability = roomWeight / totalWeight;

            if (rand < probability)
            {
                return room;
            }

            rand -= probability;
        }

        return roomInfos.Last();
    }

    public RoomAbstract GetItemRoom(int itemIndex)
    {
        return itemIndex < itemOrder.Count ? roomAbstracts.FirstOrDefault((r) => r.majorItem == itemOrder[itemIndex]) : null;
    }

    public int GetIndexOfFirstSuitableCapabilities(TraversalLimitations limitations, EnvironmentalEffect environmentalEffect = EnvironmentalEffect.None)
    {
        if (traversalCapabilities == null) { return -1; }

        for (var i = 0; i < traversalCapabilities.Count; i++)
        {
            if (limitations.CapabilitesSufficient(traversalCapabilities[i], environmentalEffect)) { return i; }
        }

        return -1;
    }

    public int GetIndexOfFirstSuitableCapabilities(TraversalRequirements requirements)
    {
        if(traversalCapabilities == null) { return -1; }

        for (var i = 0; i < traversalCapabilities.Count; i++)
        {
            if (requirements.CapabilitiesSufficient(traversalCapabilities[i])) { return i; }
        }

        return -1;
    }

    public RoomAbstract GetSaveRoom(EnvironmentType env)
    {
        return roomAbstracts.FirstOrDefault((r) => r.assignedRoomInfo.roomType == RoomType.SaveRoom && r.assignedRoomInfo.environmentType == env);
    }

    public RoomAbstract GetTeleporterRoom(EnvironmentType env)
    {
        return roomAbstracts.FirstOrDefault((r) => r.assignedRoomInfo.roomType == RoomType.Teleporter && r.assignedRoomInfo.environmentType == env);
    }

    public RoomAbstract GetShopRoom(ShopType shopType)
    {
        return roomAbstracts.FirstOrDefault((r) => r.assignedRoomInfo.shopType == shopType);
    }

    public RoomAbstract GetShrineRoom(ShrineType shrineType)
    {
        return roomAbstracts.FirstOrDefault((r) => r.assignedRoomInfo.shrineType == shrineType);
    }

    public RoomAbstract GetBossRoom(int bossIndex)
    {
        if(bossIndex < bossesAdded.Count)
        {
            return roomAbstracts.FirstOrDefault((r) => r.assignedRoomInfo.boss == bossesAdded[bossIndex]);
        }
        else
        {
            return null;
        }
    }

    public RoomAbstract GetEnvironmentStart(EnvironmentType env)
    {
        return roomAbstracts.FirstOrDefault((r) => (r.assignedRoomInfo.roomType == RoomType.TransitionRoom && r.assignedRoomInfo.transitionsTo == env) || 
        ((r.isStartingRoom || r.isEnvironmentStart) && r.assignedRoomInfo.environmentType == env));
    }

    public RoomAbstract GetRoomAtPositon(Vector2 position)
    {
        var i = new Int2D((int)position.x, (int)position.y);
        return GetRoomAtPositon(i);
    }

    public RoomAbstract GetRoomAtPositon(Int2D position)
    {
        return grid.RoomAt(position);
    }
    
    public bool ValidRect(Rect rect, Rect? boundry)
    {
        //Assume a rect with a yMin of 0 and an xMin of 0 and a width of 3 
        //this will check 0,0 ; 1,0 ; 2,0
        //                0,1 ; 1,1 ; 2,1
        //                0,2 ; 1,2 ; 2,2

        for (var y = (int)rect.yMin; y < rect.yMax; y++)
        {
            for (var x = (int)rect.xMin; x < rect.xMax; x++)
            {
                var position = new Int2D(x, y);
                var limit = boundry ?? new Rect() { xMin = 0, yMin = 0, xMax = width, yMax = height };
                var containsPos = x < limit.max.x && y < limit.max.y && x >= limit.min.x && y >= limit.min.y;
                if (!containsPos || GetRoomAtPositon(position) != null) { return false; }
            }
        }

        return true;
    }

    public bool MovePositionAwayFromRooms(ref Int2D position, Buffer2D buffer, Vector2 direction, Rect? boundary = null)
    {
        var rect = new Rect() { xMin = position.x, yMin = position.y, xMax = position.x + 1, yMax = position.y+1 };
        var result = MovePositionAwayFromRooms(ref rect, buffer, direction, boundary);
        position = Int2D.GetRoomPosFromRect(rect);
        return result;
    }

    /// <summary>
    /// Binds this layout to <see cref="LayoutSeparationExtensions.MoveAwayFromRooms"/>, which holds the search.
    /// Everything stateful lives here: the ref parameter and the failure log.
    /// </summary>
    public bool MovePositionAwayFromRooms(ref Rect rect, Buffer2D buffer, Vector2 direction, Rect? boundary)
    {
        var limit = boundary ?? new Rect { xMin = 0, yMin = 0, xMax = width, yMax = height };
        var result = grid.MoveAwayFromRooms(rect, buffer, direction, limit);

        if (!result.success)
        {
            Debug.LogWarning("MovePositionAwayFromRooms got stuck trying to move " + rect + "(made more than " +
                             LayoutSeparationExtensions.defaultMaxAttempts + " attempts. Password: " + password);
            return false;
        }

        rect = result.rect;
        return true;
    }

    public bool IsRoomLandLocked(RoomAbstract room)
    {
        var aboveY = room.gridPosition.y + 1;
        var belowY = room.gridPosition.y - room.height;
        var leftX = room.gridPosition.x - 1;
        var rightX = room.gridPosition.x + room.width;

        for (var i = 0; i < room.height; i++)
        {
            var adjacentRoom = GetRoomAtPositon(new Vector2(rightX, room.gridPosition.y + i));

            if (adjacentRoom == null)
            {
                return false;
            }

            adjacentRoom = GetRoomAtPositon(new Vector2(leftX, room.gridPosition.y + i));

            if (adjacentRoom == null)
            {
                return false;
            }
        }

        for (var i = 0; i < room.width; i++)
        {
            var adjacentRoom = GetRoomAtPositon(new Vector2(room.gridPosition.x + i, aboveY));

            if (adjacentRoom == null)
            {
                return false;
            }

            adjacentRoom = GetRoomAtPositon(new Vector2(room.gridPosition.x + i, belowY));

            if (adjacentRoom == null)
            {
                return false;
            }
        }

        return true;
    }

    public ExitAbstract GetConnectedExit(ExitAbstract exit)
    {
        return grid.ConnectedExit(exit);
    }
}
