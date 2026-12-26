using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Checks that a room's name agrees with the environment it is filed under.
///
/// environmentType is an authored field on the Room component, so building a room by duplicating an
/// existing scene carries the old value across - and nothing downstream complains. The room imports,
/// exports and generates perfectly well, just into the wrong environment's RoomLists, where it is
/// invisible to the environment it was drawn for and placeable in one whose tileset it never uses.
/// Surface1x1JumpLeft and Surface1x1JumpLeftDown were both authored that way.
///
/// The name is the only independent record of what the author meant, which is why this is a naming check
/// and not a stronger one.
/// </summary>
public static class RoomNamingAudit
{
    /// <summary>
    /// The fragment rooms of this environment are named after. That is the enum name everywhere except
    /// ForestSlums, which is named both ways - Forest1x1JumpLeft alongside ForestSlums3x2Start01.
    /// </summary>
    public static string NameFragmentFor(EnvironmentType environment)
    {
        return environment == EnvironmentType.ForestSlums ? "Forest" : environment.ToString();
    }

    /// <summary>
    /// Whether the name agrees with the environment.
    ///
    /// Rooms lead with their own environment, transition rooms included: CavesToBuriedCity01 is a Cave
    /// room, and the far side of the transition is only ever the second half of the name.
    ///
    /// Starting rooms invert that and so are only asked to mention their environment somewhere. The
    /// cross-environment ones are named for where the player comes from and filed under where they
    /// arrive, which makes ForestToCaveStart01 a Cave room.
    /// </summary>
    public static bool NameMatchesEnvironment(RoomInfo room)
    {
        var name = room.sceneName ?? "";
        var fragment = NameFragmentFor(room.environmentType);

        return room.roomType == RoomType.StartingRoom ? name.Contains(fragment) : name.StartsWith(fragment);
    }

    public static List<RoomInfo> Mismatches(IEnumerable<RoomInfo> rooms)
    {
        return rooms.Where(room => !NameMatchesEnvironment(room)).ToList();
    }

    public static string Describe(RoomInfo room)
    {
        return $"{room.sceneName} is filed under {room.environmentType}";
    }
}
