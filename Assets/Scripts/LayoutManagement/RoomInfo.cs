using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using Newtonsoft.Json;

[Serializable]
public class RoomInfo
{
    [JsonProperty(PropertyName = "scnNm")]
    public string sceneName;

    [JsonProperty(PropertyName = "versionCreated")]
    public string versionCreated = "1.1.1.13";

    [JsonProperty(PropertyName = "envTyp")]
    public EnvironmentType environmentType;

    public Int2D size;

    [JsonProperty(PropertyName = "travLim")]
    public TraversalLimitations traversalLimitations;

    [Range(0.01f,2f)]
    [JsonProperty(PropertyName = "bsWght")]
    public float baseWeight = 1f;

    [JsonProperty(PropertyName = "reqEx")]
    public List<ExitLimitations> requiredExits = new();

    [JsonProperty(PropertyName = "posEx")]
    public List<ExitLimitations> possibleExits = new();

    [JsonProperty(PropertyName = "travPths")]
    public List<TraversalPath> traversalPaths = new();

    [JsonProperty(PropertyName = "minItLoc")]
    public List<MinorItemSpawnInfo> minorItemLocations = new();

    [JsonProperty(PropertyName = "prmObjCnt")]
    public int permanentStateObjectCount;

    [JsonProperty(PropertyName = "transTo")]
    public EnvironmentType transitionsTo;

    [Tooltip("If true, this room can not be the dead end item room at the end of a minor item path.")]
    [JsonProperty(PropertyName = "minItPthOn")]
    public bool minorItemAlongPathOnly;

    [JsonProperty(PropertyName = "rmTyp")]
    public RoomType roomType;

    [JsonProperty(PropertyName = "pStrt")]
    public Vector3 playerStartOffset;

    [JsonProperty(PropertyName = "pFc")]
    public Direction playerStartFacing = Direction.Right;

    [DataMember]
    public BossName boss;

    [JsonProperty(PropertyName = "shpTyp")]
    public ShopType shopType;

    [JsonProperty(PropertyName = "shrnTyp")]
    public ShrineType shrineType;

    [JsonProperty(PropertyName = "mjItmLPos")]
    public Int2D majorItemLocalPosition;

    [JsonProperty(PropertyName = "itmRmLim")]
    public List<MajorItem> itemRoomLimitations = new();

    [Tooltip("Item rooms only. What it takes to get from the doors to the item. Anything a new player can't do makes this a gated item room, which only ever holds bonus items.")]
    [JsonProperty(PropertyName = "itmGt")]
    public TraversalLimitations itemGate;

    [JsonIgnore]
    public bool hasItemGate => roomType == RoomType.ItemRoom && ItemGates.IsGate(itemGate);

    public bool ShouldSerializeitemGate() => hasItemGate;

    [JsonProperty(PropertyName = "tsDir")]
    public Direction transitionStartDirection;

    [JsonProperty(PropertyName = "rnThr")]
    [Tooltip("Currently only works in DEBUG mode. Doesn't account for seed.")]
    public int runThreshhold;

    [JsonProperty(PropertyName = "rqAch")]
    public List<AchievementID> requiredAchievements;

    /// <summary>
    /// This room at one byte per tile, looked up by scene name, or null when it has not been exported.
    /// </summary>
    public RoomTileMap GetTileMap() => RoomTileMaps.Get(sceneName);

    public int CountRequiredExitsInDirection(Direction direction)
    {
        return requiredExits.Count(exit => exit.direction == direction);
    }

    public bool HasPossibleExitAtLocalPosition(Int2D localPosition, Direction direction)
    {
        return possibleExits.Any(exit => exit.direction == direction && exit.localGridPosition == localPosition);
    }

    /// <summary>
    ///Assumes that grid position describes the bottom left corner of the top left block of the room
    /// </summary>
    public Rect GetRectAtGridPosition(Int2D gridPosition)
    {
        var rect = new Rect
        {
            xMin = gridPosition.x,
            xMax = gridPosition.x + size.x,
            yMax = gridPosition.y + 1,
            yMin = gridPosition.y + 1 - size.y
        };
        return rect;
    }

    public bool SuitableBranchingRoom(TraversalCapabilities currentCapabilities, EnvironmentalEffect environmentalEffect = EnvironmentalEffect.None)
    {
        return requiredExits.Count == 0 && HasAllPossibleExitsForSize() && traversalPaths.All(p => p.limitations.CapabilitesSufficient(currentCapabilities, environmentalEffect)) &&
            (traversalLimitations == null || traversalLimitations.CapabilitesSufficient(currentCapabilities, environmentalEffect));
    }

    public bool HasAllPossibleExitsForSize()
    {
        return possibleExits.Count == (size.x + size.y) * 2;
    }

    public bool HasPossibleVerticalExits()
    {
        foreach (var exit in possibleExits)
        {
            if (exit.direction == Direction.Up || exit.direction == Direction.Down)
            {
                return true;
            }
        }

        return false;
    }

    public bool HasPossibleHorizontalExits()
    {
        foreach (var exit in possibleExits)
        {
            if (exit.direction == Direction.Right || exit.direction == Direction.Left)
            {
                return true;
            }
        }

        return false;
    }

    public bool HasRequiredExitInDirection(Direction direction)
    {
        foreach (var exit in requiredExits)
        {
            if (exit.direction == direction)
            {
                return true;
            }
        }

        return false;
    }

    public bool HasRequiredExitMatch(ExitLimitations e)
    {
        return requiredExits.Any((exit) => e.localGridPosition == exit.localGridPosition && e.direction == exit.direction);
    }


    public bool HasPossibleExitInDirection(Direction direction)
    {
        foreach (var exit in possibleExits)
        {
            if (exit.direction == direction) { return true; }
        }

        return false;
    }

    public bool HasPossibleExitInDirection(Direction direction, TraversalRequirements requirements)
    {
        foreach (var exit in possibleExits)
        {
            if (exit.direction == direction && exit.toExit.CanSatisfyRequirements(requirements))
            {
                return true;
            }
        }

        return false;
    }

    public RoomMatchResult MatchesAbstract(RoomLayout layout, RoomAbstract roomAbstract)
    {
        //check size
        if (size.x != roomAbstract.width || size.y != roomAbstract.height)
        {
            return RoomMatchResult.WrongSize;
        }

        if (roomType == RoomType.StartingRoom && !(roomAbstract.isStartingRoom || roomAbstract.isEnvironmentStart))
        {
            return RoomMatchResult.MustBeStartRoom;
        }

        if(roomType == RoomType.ItemRoom && roomAbstract.majorItem == 0 && roomAbstract.minorItems.Count == 0)
        {
            return RoomMatchResult.MustBeItemRoom;
        }

        if(roomAbstract.minorItems.Count > minorItemLocations.Count)
        {
            return RoomMatchResult.TooManyMinorItems;
        }

        if(!traversalLimitations.CapabilitesSufficient(roomAbstract.ExpectedCapabilities(layout.traversalCapabilities)))
        {
            return RoomMatchResult.RoomLimitationMismatch;
        }

        if (itemRoomLimitations.Count > 0 && !itemRoomLimitations.Contains(roomAbstract.majorItem))
        {
            return RoomMatchResult.ItemNotSupported;
        }

        if (hasItemGate && (roomAbstract.itemGateRequirements == null ||
                            !itemGate.CanSatisfyRequirements(roomAbstract.itemGateRequirements)))
        {
            return RoomMatchResult.ItemGateMismatch;
        }

        if (possibleExits.Count < roomAbstract.exits.Count)
        {
            return RoomMatchResult.TooFewExits;
        }

        foreach (var exitAbstract in roomAbstract.exits)
        {
            var exit = possibleExits.Find(e => e.CanSupportExitAbstract(exitAbstract));
            if (exit == null)
            {
                return RoomMatchResult.PossibleExitMismatch;
            }
        }

        foreach (var exitLimitation in requiredExits)
        {
            var exit = roomAbstract.exits.Find(e => exitLimitation.CanSupportExitAbstract(e));
            if (exit == null)
            {
                return RoomMatchResult.RequiredExitMismatch;
            }
        }

        foreach (var minorItem in roomAbstract.minorItems)
        {
            if (!minorItemLocations.Any(l => l.localGridPosition == minorItem.spawnInfo.localGridPosition &&
                                             l.conflictingExits.Count == minorItem.spawnInfo.conflictingExits.Count &&
                                             l.localID == minorItem.spawnInfo.localID))
            {
                return RoomMatchResult.MinorItemMismatch;
            }
        }

        if(roomAbstract.traversalPathRequirements.Count > traversalPaths.Count) //Should this be !=???
        {
            return RoomMatchResult.TraversalPathCountMismatch;
        }

        foreach (var path in traversalPaths)
        {
            if (!roomAbstract.traversalPathRequirements.Any(p => path.limitations.CanSatisfyRequirements(p)))
            {
                return RoomMatchResult.TraversalPathRequirementMismatch;
            }
        }

        return RoomMatchResult.Success;
    }
}