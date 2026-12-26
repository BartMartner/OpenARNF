using System.Collections.Generic;

public class RoomLists
{
    public List<RoomInfo> generalRoomInfos = new();
    public List<RoomInfo> majorItemRoomInfos = new();

    /// <summary>Item rooms with a gate in front of the item. Bonus items only, so never in the lists above or below.</summary>
    public List<RoomInfo> gatedItemRoomInfos = new();
    public List<RoomInfo> minorItemRoomInfos = new();
    public List<RoomInfo> startingRoomInfos = new();
    public List<RoomInfo> bossRoomInfos = new();
    public List<RoomInfo> transitionRoomInfos = new();
    public List<RoomInfo> saveRoomInfos = new();
    public List<RoomInfo> teleporterRoomInfos = new();
    public List<RoomInfo> megaBeastRoomInfos = new();
    public List<RoomInfo> shopRoomsInfos = new();
    public List<RoomInfo> shrineRoomsInfos = new();
    public List<RoomInfo> otherSpecialRoomsInfos = new();

    /// <summary>
    /// Every room in this environment, deduplicated - a room can be filed in two lists, since item and
    /// general rooms also land in minorItemRoomInfos when they have minor item locations.
    /// </summary>
    public IEnumerable<RoomInfo> AllRoomInfos()
    {
        var seen = new HashSet<RoomInfo>();
        var lists = new[]
        {
            generalRoomInfos, majorItemRoomInfos, minorItemRoomInfos, startingRoomInfos, bossRoomInfos,
            transitionRoomInfos, saveRoomInfos, teleporterRoomInfos, megaBeastRoomInfos, shopRoomsInfos,
            shrineRoomsInfos, otherSpecialRoomsInfos, gatedItemRoomInfos,
        };

        foreach (var list in lists)
        {
            foreach (var info in list)
            {
                if (seen.Add(info)) yield return info;
            }
        }
    }

    public List<RoomInfo> GetList(RoomType type)
    {
        switch (type)
        {
            case RoomType.StartingRoom:
                return startingRoomInfos;
            case RoomType.Teleporter:
                return teleporterRoomInfos;
            case RoomType.TransitionRoom:
                return transitionRoomInfos;
            case RoomType.MegaBeast:
                return megaBeastRoomInfos;
            case RoomType.OtherSpecial:
                return otherSpecialRoomsInfos;
            case RoomType.SaveRoom:
                return saveRoomInfos;
            case RoomType.Shop:
                return shopRoomsInfos;
            case RoomType.Shrine:
                return shrineRoomsInfos;
            case RoomType.ItemRoom:
                return majorItemRoomInfos;
            case RoomType.BossRoom:
                return bossRoomInfos;
            case RoomType.None:
            default:
                return generalRoomInfos;
        }
    }
}
