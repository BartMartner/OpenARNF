using System.Collections.Generic;
using System.Linq;

/// <summary>
/// What a player can actually reach in a finished layout, and with how many traversal items in hand.
///
/// Produced by <see cref="LayoutReachabilityExtensions.Explore"/>. The useful number is
/// <see cref="FirstReachedAt"/>: the capability index at which a room first opens up. Comparing that
/// against the room's own expectedCapabilitiesIndex is what catches generation putting a room behind a
/// gate that does not hold.
/// </summary>
public sealed class LayoutReachability
{
    /// <summary>
    /// Capability index at which each (room, region) first became reachable. Keyed by region because a
    /// traversal path splits a room into sides that can open up at different times.
    /// </summary>
    public readonly Dictionary<(RoomAbstract room, TraversalRegion region), int> reachedAt = new();

    /// <summary>
    /// The leading run of layout.itemOrder the player can collect. Capabilities are cumulative along that
    /// order, so only a prefix of it is meaningful - an item reachable out of order is recorded in
    /// <see cref="itemsReachableOutOfOrder"/> instead.
    /// </summary>
    public readonly List<MajorItem> collectableInOrder = new();

    /// <summary>
    /// Traversal items reachable without everything before them in itemOrder. Each one means the player
    /// can hold an ability the layout assumed they would not have yet.
    /// </summary>
    public readonly List<MajorItem> itemsReachableOutOfOrder = new();

    /// <summary>
    /// Places the player can get into but not back out of. Distinct from an unreachable room: the player
    /// gets here fine, which is what makes it dangerous.
    /// </summary>
    public readonly List<SoftLock> softLocks = new();

    /// <summary>Rooms no route reaches at all.</summary>
    public readonly List<RoomAbstract> unreachableRooms = new();

    /// <summary>How many traversal items the player ends up holding.</summary>
    public int finalCapabilityIndex;

    /// <summary>Whether the layout had a starting room to explore from at all.</summary>
    public bool hadStartingRoom;

    public bool IsReached(RoomAbstract room) =>
        reachedAt.Keys.Any(k => ReferenceEquals(k.room, room));

    /// <summary>
    /// The capability index at which any part of this room first opened up, or -1 if it never did.
    /// </summary>
    public int FirstReachedAt(RoomAbstract room)
    {
        var best = -1;
        foreach (var entry in reachedAt)
        {
            if (!ReferenceEquals(entry.Key.room, room)) continue;
            if (best < 0 || entry.Value < best) best = entry.Value;
        }

        return best;
    }

    /// <summary>
    /// The capability index at which a particular cell of a room opened up, or -1 if it never did. Use
    /// this over <see cref="FirstReachedAt"/> when the cell matters - an item's own square, say.
    /// </summary>
    public int FirstReachedAt(RoomAbstract room, Int2D localPosition)
    {
        return reachedAt.TryGetValue((room, room.TraversalRegionAt(localPosition)), out var index) ? index : -1;
    }
}
