/// <summary>
/// Which side of a room's traversal path a cell sits on. Kept out of the general enumerations because it
/// only means anything alongside <see cref="RoomTraversalExtensions"/>.
/// </summary>
public enum TraversalRegion
{
    /// <summary>The room has no traversal path; every cell is mutually reachable.</summary>
    Whole,

    /// <summary>The near side of the traversal path.</summary>
    From,

    /// <summary>The far side of the traversal path.</summary>
    To,

    /// <summary>
    /// The room has a traversal path, but this cell is in neither endpoint. Treated as ungated rather than
    /// unreachable - see <see cref="RoomTraversalExtensions.HasPartitioningTraversalPath"/>, which reports
    /// the room data that causes it.
    /// </summary>
    Unassigned,
}