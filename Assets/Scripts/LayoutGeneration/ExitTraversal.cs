/// <summary>
/// The outcome of trying to walk through one door. Only <see cref="Traversable"/> means the player gets
/// through; the rest say why not, so a layout validator can explain an unreachable room rather than just
/// reporting one.
/// </summary>
public enum ExitTraversal
{
    /// <summary>The player gets through, and arrives in the room beyond.</summary>
    Traversable,

    /// <summary>
    /// The door itself is out of reach from where the player is standing - a traversal path splits this
    /// room and the door is on the far side of it.
    /// </summary>
    DoorUnreachable,

    /// <summary>The player reached the door but cannot use it: the exit's own requirements are unmet.</summary>
    RequirementsUnmet,

    /// <summary>Nothing is placed on the other side. In a finished layout this is a generation fault.</summary>
    NoRoomBeyond,

    /// <summary>
    /// The room beyond carries an environmental effect the player has no resistance to - heat, darkness,
    /// confusion or water.
    /// </summary>
    RoomNotSurvivable,

    /// <summary>
    /// The room beyond has no door facing back through this one. Doors are two-sided, so this is a
    /// generation fault rather than a legitimate one-way passage; treated as impassable so a validator
    /// reports a room unreachable rather than silently claiming a route through a wall.
    /// </summary>
    NoReciprocalExit,

    /// <summary>
    /// The player can step through the door but no further: the gate sits just beyond it, separating that
    /// door from the rest of the room. Each door's toExit gates it against its own room's interior, so a
    /// door whose requirements are unmet is a pocket - enterable, but it leads nowhere and the player can
    /// only turn around. Nothing is gained, so this counts as not getting through.
    /// </summary>
    BlockedBeyondDoor,
}
