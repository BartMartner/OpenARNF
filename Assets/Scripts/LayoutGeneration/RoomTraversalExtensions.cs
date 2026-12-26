using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Whether a player with given capabilities can actually move through a finished layout: survive a room,
/// and get from one point inside it to another.
///
/// Deliberately thin over the existing model - TraversalRequirements.CapabilitesSufficient already answers
/// "do these abilities satisfy this gate", and TraversalPathPoint.ContainsLocalGridPosition already answers
/// "is this cell on that side". What is added is the part nothing encoded before: which side of a room's
/// traversal path a cell is on, and what crossing it costs in each direction.
///
/// Everything is a pure function of its arguments, so a room can be built by hand in a test.
/// </summary>
public static class RoomTraversalExtensions
{
    /// <summary>
    /// The traversal path splitting this room, or null when it has none. Rooms carry at most one, so the
    /// split is two-way at most.
    /// </summary>
    public static TraversalPath MainTraversalPath(this RoomInfo roomInfo)
    {
        return roomInfo?.traversalPaths is { Count: > 0 } ? roomInfo.traversalPaths[0] : null;
    }

    /// <summary>Which side of its traversal path <paramref name="localPosition"/> is on.</summary>
    public static TraversalRegion TraversalRegionAt(this RoomAbstract room, Int2D localPosition)
    {
        var path = room?.assignedRoomInfo.MainTraversalPath();
        if (path == null) return TraversalRegion.Whole;

        //from is checked first, so a cell listed on both sides counts as the near side
        if (path.from != null && path.from.ContainsLocalGridPosition(localPosition)) return TraversalRegion.From;
        if (path.to != null && path.to.ContainsLocalGridPosition(localPosition)) return TraversalRegion.To;

        return TraversalRegion.Unassigned;
    }

    /// <summary>
    /// The authored limitations for a placed door, matched back to the room data by position and
    /// direction, or null when the room data has no matching entry.
    /// </summary>
    public static ExitLimitations LimitationsFor(this RoomInfo roomInfo, ExitAbstract door)
    {
        if (roomInfo?.possibleExits == null || door == null) return null;

        foreach (var exit in roomInfo.possibleExits)
        {
            if (exit.direction == door.direction && exit.localGridPosition == door.localGridPosition)
            {
                return exit;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether coming in through this door leaves the player standing at it, so they can always turn round
    /// and go back out - even without whatever the door requires.
    ///
    /// Authored, not inferred: <see cref="ExitLimitations.unsafeEntry"/> is set on the doors that drop the
    /// player somewhere they cannot climb back to. Everything else is safe, which is why the default is the
    /// safe answer and an unrecognised door gets it too.
    /// </summary>
    public static bool IsSafeToTurnBack(this RoomAbstract room, ExitAbstract door)
    {
        var limitations = room?.assignedRoomInfo.LimitationsFor(door);
        return limitations == null || !limitations.unsafeEntry;
    }

    /// <summary>
    /// Whether the player can survive in this room at all. Effects like heat and darkness gate the whole
    /// room rather than any particular door, and a room can in principle carry more than one.
    /// </summary>
    /// <remarks>
    /// Reads the room's own environmentalEffect rather than the destination flags on ExitAbstract
    /// (toHeatRoom and friends). Those are set from this same value in FinishLayout, so this is the source
    /// they derive from - and it also covers Darkness, which has no exit flag.
    ///
    /// Water is not among them. The player swims in without the resistance and is held back only by jumps
    /// above their water jump height, which the room's door and path requirements already carry.
    /// </remarks>
    public static bool CanBeEnteredWith(this RoomAbstract room, TraversalCapabilities capabilities)
    {
        var effect = room.environmentalEffect;
        if (effect == EnvironmentalEffect.None) return true;

        foreach (var flag in effect.GetFlags())
        {
            if (flag == EnvironmentalEffect.None) continue;
            if (flag == EnvironmentalEffect.Underwater) continue;
            if (!flag.RequiresTraversalAbility()) continue;
            if (!capabilities.environmentalResistance.HasFlag(flag)) return false;
        }

        return true;
    }

    /// <summary>
    /// Whether the traversal path splitting this room can be crossed from one side to the other.
    ///
    /// The ability is spent going From -> To. Whether it is also spent coming back is what `reciprocal`
    /// says: a reciprocal path costs the same either way, while a one-way path is free in reverse. The
    /// jump rooms are the clearest case - you need the jump height to get from the bottom of the room to
    /// the top, but nothing stops you dropping back down. (Dropping down without the jump strands you
    /// there, which is a soft lock rather than an unreachable room, so it does not belong in this check.)
    /// </summary>
    public static bool CanCrossTraversalPath(this RoomAbstract room, TraversalRegion from, TraversalRegion to,
        TraversalCapabilities capabilities)
    {
        if (from == to) return true;

        //an ungated room, or a cell the path does not account for, costs nothing to move across
        if (from == TraversalRegion.Whole || to == TraversalRegion.Whole) return true;
        if (from == TraversalRegion.Unassigned || to == TraversalRegion.Unassigned) return true;

        var path = room?.assignedRoomInfo.MainTraversalPath();
        if (path == null) return true;

        //going back the way the ability was not needed costs nothing
        if (from == TraversalRegion.To && !path.reciprocal) return true;

        /* The requirement generation settled on, which is what the layout was actually built against.
         * Rooms whose requirements were never assigned fall back to what the room supports at all. */
        if (room.traversalPathRequirements is { Count: > 0 })
        {
            var requirements = room.traversalPathRequirements[0];
            return requirements == null || requirements.CapabilitiesSufficient(capabilities);
        }

        return path.limitations == null ||
               path.limitations.CapabilitesSufficient(capabilities, room.environmentalEffect);
    }

    /// <summary>
    /// Whether the player can get from one cell of a room to another. Free within a region; across the
    /// room's traversal path it costs whatever that path requires.
    /// </summary>
    public static bool CanMoveWithin(this RoomAbstract room, Int2D fromLocal, Int2D toLocal,
        TraversalCapabilities capabilities)
    {
        return room.CanCrossTraversalPath(room.TraversalRegionAt(fromLocal), room.TraversalRegionAt(toLocal),
            capabilities);
    }

    /// <summary>
    /// Tries to walk from a cell in this room, out through one of its exits, into the room beyond.
    ///
    /// Three things have to hold, and the first is easy to overlook: the player must be able to reach the
    /// door from where they are standing. A traversal path can put a door on the far side of a gate the
    /// player cannot yet cross, which makes the door unusable without the exit's own requirements having
    /// anything to say about it.
    /// </summary>
    /// <param name="fromLocal">where the player is standing, in this room's local coordinates</param>
    /// <param name="next">the room arrived in, set only when the result is Traversable</param>
    /// <param name="entryLocal">where the player arrives, in <paramref name="next"/>'s local coordinates</param>
    public static ExitTraversal TryTraverseExit(this RoomAbstract from, RoomGrid grid, Int2D fromLocal,
        ExitAbstract exit, TraversalCapabilities capabilities, out RoomAbstract next, out Int2D entryLocal)
    {
        var result = from.TryTraverseExit(grid, from.TraversalRegionAt(fromLocal), exit, capabilities,
            out next, out _);

        entryLocal = result == ExitTraversal.Traversable ? next.GetLocalPosition(exit.TargetPosition()) : default;
        return result;
    }

    /// <summary>
    /// <see cref="TryTraverseExit(RoomAbstract,RoomGrid,Int2D,ExitAbstract,TraversalCapabilities,out RoomAbstract,out Int2D)"/>
    /// in terms of regions rather than cells. A search works in regions - every cell on one side of a
    /// room's traversal path behaves identically - so this is the form that avoids inventing a
    /// representative cell for each one.
    /// </summary>
    public static ExitTraversal TryTraverseExit(this RoomAbstract from, RoomGrid grid,
        TraversalRegion fromRegion, ExitAbstract exit, TraversalCapabilities capabilities,
        out RoomAbstract next, out TraversalRegion entryRegion)
    {
        next = null;
        entryRegion = TraversalRegion.Whole;

        //the door has to be reachable from where the player actually is inside this room
        if (!from.CanCrossTraversalPath(fromRegion, from.TraversalRegionAt(exit.localGridPosition), capabilities))
        {
            return ExitTraversal.DoorUnreachable;
        }

        /* toExit are the requirements for reaching this door from inside its own room, so this check is
         * one-directional - the door back carries its own, which is what governs the return trip. */
        if (exit.toExit != null && !exit.toExit.CapabilitiesSufficient(capabilities))
        {
            return ExitTraversal.RequirementsUnmet;
        }

        var target = exit.TargetPosition();
        var destination = grid.RoomAt(target);

        if (destination == null) return ExitTraversal.NoRoomBeyond;

        var back = grid.ConnectedExit(exit);
        if (back == null) return ExitTraversal.NoReciprocalExit;
        if (!CanPassBarrierBeyondDoor(back, capabilities)) return ExitTraversal.BlockedBeyondDoor;
        if (!destination.CanBeEnteredWith(capabilities)) return ExitTraversal.RoomNotSurvivable;

        next = destination;
        entryRegion = destination.TraversalRegionAt(destination.GetLocalPosition(target));
        return ExitTraversal.Traversable;
    }

    /// <summary>
    /// Whether the player can get past the barrier sitting immediately beyond a door, into the room it
    /// belongs to.
    ///
    /// Only the <see cref="GatedAbility"/> requirements work that way. They are authored as an obstacle
    /// just inside the doorway, separating that door from the rest of its room, so a player without the
    /// ability can step through and only turn back. The door is a pocket.
    ///
    /// Jump height is deliberately not among them, and neither is damage type: those gate *reaching* the
    /// door from inside the room, not entering through it - you can always drop in from outside. Treating
    /// them as barriers severs the graph; measured over six seeds it took collectable items from 7/7 down
    /// to 1/7.
    /// </summary>
    private static bool CanPassBarrierBeyondDoor(ExitAbstract door, TraversalCapabilities capabilities)
    {
        var requirements = door.toExit;
        if (requirements == null) return true;

        foreach (var ability in GatedAbilities.inRollOrder)
        {
            if (requirements.Requires(ability) && !capabilities.Has(ability)) return false;
        }

        return true;
    }

    /// <summary>Every region this room actually has cells in - one, or two where a traversal path splits it.</summary>
    public static IEnumerable<TraversalRegion> OccupiedRegions(this RoomAbstract room)
    {
        if (room.assignedRoomInfo.MainTraversalPath() == null)
        {
            yield return TraversalRegion.Whole;
            yield break;
        }

        var seen = new HashSet<TraversalRegion>();
        for (var x = 0; x < room.width; x++)
        {
            for (var y = 0; y < room.height; y++)
            {
                var region = room.TraversalRegionAt(new Int2D(x, y));
                if (seen.Add(region)) yield return region;
            }
        }
    }

    /// <summary>
    /// Whether a room's traversal path actually splits it in two: every cell on exactly one side. Authoring
    /// mistakes show up as a path whose sides overlap, or that leaves cells in neither - both make the room
    /// gate less than it looks like it does.
    /// </summary>
    public static bool HasPartitioningTraversalPath(this RoomInfo roomInfo)
    {
        var path = roomInfo.MainTraversalPath();
        if (path?.from == null || path.to == null) return false;

        var from = path.from.AllGridPositions();
        var to = path.to.AllGridPositions();

        if (from.Any(to.Contains)) return false;

        for (var x = 0; x < roomInfo.size.x; x++)
        {
            for (var y = 0; y < roomInfo.size.y; y++)
            {
                var cell = new Int2D(x, y);
                if (!from.Contains(cell) && !to.Contains(cell)) return false;
            }
        }

        return true;
    }
}
