using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json;

/// <summary>
/// Builds the generator's room catalogue: every RoomInfo the current achievements allow, bucketed by
/// environment and room type.
///
/// Loading and sorting are separate on purpose. <see cref="Load"/> is a thin wrapper over Resources that
/// cannot run outside the editor or a player; <see cref="Sort"/> and <see cref="IsAvailable"/> are pure
/// functions over RoomInfos, so the filtering and bucketing rules can be tested directly.
///
/// Order matters here and is preserved: rooms are appended in the order they are supplied, and generation
/// draws from these lists by weighted index, so reordering them would change every seed.
/// </summary>
public static class RoomCatalog
{
    /// <summary>Reads every room definition out of Resources/RoomData and sorts it.</summary>
    public static Dictionary<EnvironmentType, RoomLists> Load(IReadOnlyList<AchievementID> achievements)
    {
        var files = Resources.LoadAll<TextAsset>("RoomData");
        var roomInfos = new List<RoomInfo>(files.Length);

        foreach (var file in files)
        {
            roomInfos.Add(JsonConvert.DeserializeObject<RoomInfo>(file.text));
        }

        return Sort(roomInfos, achievements);
    }

    /// <summary>
    /// Buckets rooms by environment and type, skipping any the achievements do not unlock. Every
    /// environment gets an entry, even ones with no rooms, so callers can index without checking.
    /// </summary>
    public static Dictionary<EnvironmentType, RoomLists> Sort(IEnumerable<RoomInfo> roomInfos,
        IReadOnlyList<AchievementID> achievements)
    {
        var sorted = new Dictionary<EnvironmentType, RoomLists>();

        foreach (EnvironmentType env in Enum.GetValues(typeof(EnvironmentType)))
        {
            sorted[env] = new RoomLists();
        }

        foreach (var roomInfo in roomInfos)
        {
            if (!IsAvailable(roomInfo, achievements)) continue;
            Add(roomInfo, sorted[roomInfo.environmentType]);
        }

        return sorted;
    }

    /// <summary>
    /// Whether the achievements unlock this room. A null list means everything is unlocked.
    /// The two optional environments are gated by their own achievement; any other room can also declare
    /// requiredAchievements, all of which must be held.
    /// </summary>
    public static bool IsAvailable(RoomInfo roomInfo, IReadOnlyList<AchievementID> achievements)
    {
        if (achievements == null) return true;

        if (roomInfo.environmentType == EnvironmentType.CoolantSewers &&
            !achievements.Contains(AchievementID.CoolantSewers))
        {
            return false;
        }

        if (roomInfo.environmentType == EnvironmentType.CrystalMines &&
            !achievements.Contains(AchievementID.CrystalMines))
        {
            return false;
        }

        if (roomInfo.requiredAchievements is { Count: > 0 } &&
            !achievements.ContainsAll(roomInfo.requiredAchievements))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Files a room into its type's list. Item rooms and general rooms can additionally be minor item
    /// rooms, under opposite conditions - an item room qualifies whenever it has minor item locations,
    /// a general room only when those locations are not path-only. A gated item room goes in its own list alone.
    /// </summary>
    private static void Add(RoomInfo roomInfo, RoomLists lists)
    {
        switch (roomInfo.roomType)
        {
            case RoomType.StartingRoom:
                lists.startingRoomInfos.Add(roomInfo);
                break;
            case RoomType.TransitionRoom:
                lists.transitionRoomInfos.Add(roomInfo);
                break;
            case RoomType.MegaBeast:
                lists.megaBeastRoomInfos.Add(roomInfo);
                break;
            case RoomType.BossRoom:
                lists.bossRoomInfos.Add(roomInfo);
                break;
            case RoomType.SaveRoom:
                lists.saveRoomInfos.Add(roomInfo);
                break;
            case RoomType.Teleporter:
                lists.teleporterRoomInfos.Add(roomInfo);
                break;
            case RoomType.ItemRoom when roomInfo.hasItemGate:
                lists.gatedItemRoomInfos.Add(roomInfo);
                break;
            case RoomType.ItemRoom:
                lists.majorItemRoomInfos.Add(roomInfo);

                if (roomInfo.minorItemLocations.Count > 0)
                {
                    if (roomInfo.minorItemAlongPathOnly)
                    {
                        Debug.LogWarning(roomInfo.sceneName +
                                         " has mustBeItemRoom AND minorItemAlongPathOnly set.");
                    }

                    lists.minorItemRoomInfos.Add(roomInfo);
                }

                break;
            case RoomType.Shop:
                lists.shopRoomsInfos.Add(roomInfo);
                break;
            case RoomType.Shrine:
                lists.shrineRoomsInfos.Add(roomInfo);
                break;
            case RoomType.OtherSpecial:
                lists.otherSpecialRoomsInfos.Add(roomInfo);
                break;
            default:
                lists.generalRoomInfos.Add(roomInfo);
                if (roomInfo.minorItemLocations.Count > 0 && !roomInfo.minorItemAlongPathOnly)
                {
                    lists.minorItemRoomInfos.Add(roomInfo);
                }

                break;
        }
    }
}
