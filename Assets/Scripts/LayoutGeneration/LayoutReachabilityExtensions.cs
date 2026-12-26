using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Walks a finished layout the way a player would: from the starting room, through doors the current
/// abilities allow, picking up traversal items on the way and re-walking with what they grant.
/// </summary>
public static class LayoutReachabilityExtensions
{
    /// <summary>
    /// Where the player is: which room, which side of any traversal path splitting it, and which door they
    /// came in by.
    ///
    /// The door matters because leaving depends on how you arrived. Come in through a door you can turn
    /// back out of and you are never stuck, whatever that door demands - you are standing at it. Come in
    /// through one that drops you and the way back costs whatever it costs. Keying states on the room
    /// alone cannot tell those apart.
    /// </summary>
    private readonly struct Walk
    {
        public readonly RoomAbstract room;
        public readonly TraversalRegion region;

        /// <summary>The door entered by, or null at the start and after moving within the room.</summary>
        public readonly ExitAbstract arrivedVia;

        public Walk(RoomAbstract room, TraversalRegion region, ExitAbstract arrivedVia)
        {
            this.room = room;
            this.region = region;
            this.arrivedVia = arrivedVia;
        }

        public (RoomAbstract, TraversalRegion, ExitAbstract) Key => (room, region, arrivedVia);
        public (RoomAbstract, TraversalRegion) Place => (room, region);
    }

    /// <summary>
    /// A step, and whether the player could turn round and undo it.
    ///
    /// Retracing is what separates an ordinary detour from a trap, and it is the step just taken that
    /// decides it: walk in through a door that leaves you standing in it and the way back is free, whatever
    /// that door demands. <see cref="ExitLimitations.unsafeEntry"/> is the authored answer to when it is
    /// not. Chained, these undo a whole excursion - which is the case a single arrivedVia cannot express.
    /// </summary>
    private readonly struct Move
    {
        public readonly Walk walk;
        public readonly bool reversible;

        public Move(Walk walk, bool reversible)
        {
            this.walk = walk;
            this.reversible = reversible;
        }
    }

    /// <summary>
    /// Explores the layout to a fixed point.
    ///
    /// A single pass is not enough: collecting an item expands capabilities, which reopens doors already
    /// walked past. So it floods, collects, and floods again with the larger ability set until a round adds
    /// no new items. That terminates in at most itemOrder.Count + 1 rounds, because capabilities only grow.
    /// </summary>
    public static LayoutReachability Explore(this RoomLayout layout)
    {
        var result = new LayoutReachability();

        /* startingPosition is where the game actually drops the player in (see LayoutManager), and it is
         * written by the last room added with isStartingRoom set. Several rooms can carry that flag - each
         * environment start does - so picking the first one finds the wrong room and explores an island. */
        var start = layout.GetRoomAtPositon(layout.startingPosition)
                    ?? layout.roomAbstracts.FirstOrDefault(r => r.isStartingRoom);

        if (start == null || layout.traversalCapabilities is not { Count: > 0 })
        {
            return result;
        }

        result.hadStartingRoom = true;
        var startWalk = new Walk(start,
            start.TraversalRegionAt(start.GetLocalPosition(layout.startingPosition)), null);

        var reached = new Dictionary<(RoomAbstract, TraversalRegion, ExitAbstract), int>();
        var trapped = new Dictionary<(RoomAbstract room, TraversalRegion region), SoftLock>();
        var capabilityIndex = 0;

        while (true)
        {
            Flood(layout, reached, startWalk, capabilityIndex);
            RecordSoftLocks(layout, reached, capabilityIndex, trapped);

            var collectable = CollectableItemCount(layout, reached);
            if (collectable <= capabilityIndex) break;

            capabilityIndex = collectable;
        }

        //collapse to places, keeping the earliest index each was reached at
        foreach (var entry in reached)
        {
            var place = (entry.Key.Item1, entry.Key.Item2);
            if (!result.reachedAt.TryGetValue(place, out var existing) || entry.Value < existing)
            {
                result.reachedAt[place] = entry.Value;
            }
        }

        result.softLocks.AddRange(trapped.Values);
        result.finalCapabilityIndex = capabilityIndex;
        RecordItems(layout.itemOrder, layout.roomAbstracts, result, capabilityIndex);

        foreach (var room in layout.roomAbstracts)
        {
            if (!IsWalkable(room)) continue;
            if (!result.IsReached(room)) result.unreachableRooms.Add(room);
        }

        return result;
    }

    /// <summary>
    /// Marks everything reachable with <paramref name="capabilityIndex"/> items in hand. States already
    /// reached keep the lower index they were first reached at, but are re-expanded, because the larger
    /// ability set may open doors out of them that were shut before.
    /// </summary>
    private static void Flood(RoomLayout layout,
        Dictionary<(RoomAbstract, TraversalRegion, ExitAbstract), int> reached, Walk start,
        int capabilityIndex)
    {
        var capabilities = CapabilitiesAt(layout, capabilityIndex);
        var queue = new Queue<Walk>();

        void Visit(Walk walk)
        {
            if (reached.ContainsKey(walk.Key)) return;
            reached[walk.Key] = capabilityIndex;
            queue.Enqueue(walk);
        }

        //everything already reached gets another look with the bigger ability set
        foreach (var key in reached.Keys.ToList())
        {
            queue.Enqueue(new Walk(key.Item1, key.Item2, key.Item3));
        }

        if (start.room.CanBeEnteredWith(capabilities))
        {
            Visit(start);
        }

        while (queue.Count > 0)
        {
            foreach (var move in MovesFrom(layout, queue.Dequeue(), capabilities))
            {
                Visit(move.walk);
            }
        }
    }

    /// <summary>
    /// Everywhere the player can step to from one state: across their own room's traversal path, out
    /// through any usable door, and - if they came in by a door they can turn back out of - back the way
    /// they came regardless of what that door demands.
    /// </summary>
    private static IEnumerable<Move> MovesFrom(RoomLayout layout, Walk walk,
        TraversalCapabilities capabilities)
    {
        //crossing to the room's other side loses the doorway the player was standing in
        foreach (var other in walk.room.OccupiedRegions())
        {
            if (other != walk.region && walk.room.CanCrossTraversalPath(walk.region, other, capabilities))
            {
                //a one-way path is free in reverse, a reciprocal one costs the same again
                yield return new Move(new Walk(walk.room, other, null),
                    walk.room.CanCrossTraversalPath(other, walk.region, capabilities));
            }
        }

        foreach (var exit in walk.room.exits)
        {
            if (walk.room.TryTraverseExit(layout.grid, walk.region, exit, capabilities, out var next,
                    out var entryRegion) == ExitTraversal.Traversable)
            {
                var arrived = layout.GetConnectedExit(exit);
                yield return new Move(new Walk(next, entryRegion, arrived),
                    arrived != null && next.IsSafeToTurnBack(arrived));
            }
        }

        /* Turning straight back out of the door just entered. Free, because the player never left it - so
         * it is offered even when that door's own requirements are unmet, which is exactly the case the
         * exit loop above refuses. */
        if (walk.arrivedVia == null || !walk.room.IsSafeToTurnBack(walk.arrivedVia)) yield break;

        var back = layout.GetRoomAtPositon(walk.arrivedVia.TargetPosition());
        if (back == null || !back.CanBeEnteredWith(capabilities)) yield break;

        var backDoor = layout.GetConnectedExit(walk.arrivedVia);
        if (backDoor == null) yield break;

        yield return new Move(
            new Walk(back, back.TraversalRegionAt(back.GetLocalPosition(backDoor.globalGridPosition)),
                backDoor),
            back.IsSafeToTurnBack(backDoor));
    }

    /// <summary>
    /// Finds the places reachable at this capability level from which the run cannot be finished.
    ///
    /// The test is deliberately "can the player still progress", not "can the player get back to the
    /// start". Being unable to return is ordinary metroidvania structure - descending into the next
    /// environment strands you there until a later ability opens the way back, and flagging that would
    /// report most of the map. What ruins a run is dropping somewhere the next item cannot be reached from.
    /// </summary>
    private static void RecordSoftLocks(RoomLayout layout,
        Dictionary<(RoomAbstract, TraversalRegion, ExitAbstract), int> reached, int capabilityIndex,
        Dictionary<(RoomAbstract room, TraversalRegion region), SoftLock> trapped)
    {
        var goals = GoalStates(layout.itemOrder, layout.roomAbstracts, capabilityIndex);
        if (goals.Count == 0) return;

        var capabilities = CapabilitiesAt(layout, capabilityIndex);
        var canProgress = StatesThatCanReachAny(layout, reached, goals, capabilities);

        foreach (var key in reached.Keys)
        {
            var walk = new Walk(key.Item1, key.Item2, key.Item3);
            if (!IsWalkable(walk.room)) continue;

            if (canProgress.Contains(key))
            {
                if (trapped.TryGetValue(walk.Place, out var freed) && freed.escapableAt < 0)
                {
                    freed.escapableAt = capabilityIndex;
                }

                continue;
            }

            if (trapped.ContainsKey(walk.Place)) continue;

            trapped[walk.Place] = new SoftLock
            {
                room = walk.room,
                region = walk.region,
                enteredVia = walk.arrivedVia,
                trappedFrom = capabilityIndex,
            };
        }
    }

    /// <summary>
    /// What the player still has to be able to get to: the next traversal item they need, or - once every
    /// item is in hand - the final boss.
    /// </summary>
    private static HashSet<(RoomAbstract, TraversalRegion)> GoalStates(List<MajorItem> itemOrder,
        List<RoomAbstract> rooms, int capabilityIndex)
    {
        var goals = new HashSet<(RoomAbstract, TraversalRegion)>();

        if (itemOrder != null && capabilityIndex < itemOrder.Count)
        {
            var next = itemOrder[capabilityIndex];
            foreach (var room in rooms)
            {
                if (room.majorItem != next || !IsWalkable(room)) continue;
                goals.Add((room, room.TraversalRegionAt(room.assignedRoomInfo.majorItemLocalPosition)));
            }

            return goals;
        }

        foreach (var room in rooms)
        {
            var info = room.assignedRoomInfo;
            if (info == null || !IsWalkable(room)) continue;
            if (info.roomType != RoomType.MegaBeast && info.boss != BossName.BeastRemnants) continue;

            foreach (var region in room.OccupiedRegions())
            {
                goals.Add((room, region));
            }
        }

        return goals;
    }

    /// <summary>
    /// Every state from which any of <paramref name="goals"/> is reachable, by walking the movement edges
    /// backwards. Built per call because the edges depend on the capabilities in hand.
    /// </summary>
    private static HashSet<(RoomAbstract, TraversalRegion, ExitAbstract)> StatesThatCanReachAny(
        RoomLayout layout, Dictionary<(RoomAbstract, TraversalRegion, ExitAbstract), int> reached,
        HashSet<(RoomAbstract, TraversalRegion)> goals, TraversalCapabilities capabilities)
    {
        var incoming = new Dictionary<(RoomAbstract, TraversalRegion, ExitAbstract),
            List<(RoomAbstract, TraversalRegion, ExitAbstract)>>();

        void Edge((RoomAbstract, TraversalRegion, ExitAbstract) from,
            (RoomAbstract, TraversalRegion, ExitAbstract) to)
        {
            if (!incoming.TryGetValue(to, out var sources))
            {
                sources = new List<(RoomAbstract, TraversalRegion, ExitAbstract)>();
                incoming[to] = sources;
            }

            sources.Add(from);
        }

        foreach (var key in reached.Keys)
        {
            foreach (var move in MovesFrom(layout, new Walk(key.Item1, key.Item2, key.Item3), capabilities))
            {
                Edge(key, move.walk.Key);

                /*Undoing a step is a move like any other, and MovesFrom cannot offer it: a Walk remembers
                 * only the door just used, so a player who steps next door and comes back is read as having
                 * given up the way they came in. Chaining these retraces the whole excursion - and they
                 * exist only where the step was reversible, so a drop through an unsafeEntry door still
                 * strands the player exactly as it should.*/
                if (move.reversible) Edge(move.walk.Key, key);
            }
        }

        //a goal is a place, so every way of standing in it counts as having arrived
        var canReach = new HashSet<(RoomAbstract, TraversalRegion, ExitAbstract)>();
        var queue = new Queue<(RoomAbstract, TraversalRegion, ExitAbstract)>();

        foreach (var key in reached.Keys)
        {
            if (!goals.Contains((key.Item1, key.Item2))) continue;
            if (canReach.Add(key)) queue.Enqueue(key);
        }

        while (queue.Count > 0)
        {
            if (!incoming.TryGetValue(queue.Dequeue(), out var sources)) continue;

            foreach (var source in sources)
            {
                if (canReach.Add(source)) queue.Enqueue(source);
            }
        }

        return canReach;
    }

    /// <summary>
    /// How many items from the front of itemOrder are reachable. Capabilities are cumulative along that
    /// order, so a later item reachable without an earlier one does not raise the count - it is a fault,
    /// reported separately.
    /// </summary>
    private static int CollectableItemCount(RoomLayout layout,
        Dictionary<(RoomAbstract, TraversalRegion, ExitAbstract), int> reached)
    {
        if (layout.itemOrder == null) return 0;

        var count = 0;
        while (count < layout.itemOrder.Count && IsItemReachable(layout.roomAbstracts, reached, layout.itemOrder[count]))
        {
            count++;
        }

        return Mathf.Min(count, layout.traversalCapabilities.Count - 1);
    }

    /// <summary>
    /// Whether the item's own square is reachable - not merely its room. A traversal path can put the item
    /// on the far side of a gate within the room that holds it.
    /// </summary>
    private static bool IsItemReachable(List<RoomAbstract> rooms,
        Dictionary<(RoomAbstract, TraversalRegion, ExitAbstract), int> reached, MajorItem item)
    {
        foreach (var room in rooms)
        {
            if (room.majorItem != item) continue;

            var region = room.TraversalRegionAt(room.assignedRoomInfo.majorItemLocalPosition);
            foreach (var key in reached.Keys)
            {
                if (ReferenceEquals(key.Item1, room) && key.Item2 == region) return true;
            }
        }

        return false;
    }

    private static void RecordItems(List<MajorItem> itemOrder, List<RoomAbstract> rooms,
        LayoutReachability result, int capabilityIndex)
    {
        if (itemOrder == null) return;

        for (var i = 0; i < itemOrder.Count; i++)
        {
            var item = itemOrder[i];
            if (i < capabilityIndex)
            {
                result.collectableInOrder.Add(item);
                continue;
            }

            foreach (var room in rooms)
            {
                if (room.majorItem != item) continue;
                if (result.FirstReachedAt(room, room.assignedRoomInfo.majorItemLocalPosition) < 0) continue;
                result.itemsReachableOutOfOrder.Add(item);
                break;
            }
        }
    }

    private static TraversalCapabilities CapabilitiesAt(RoomLayout layout, int capabilityIndex) =>
        layout.traversalCapabilities[Mathf.Clamp(capabilityIndex, 0, layout.traversalCapabilities.Count - 1)];

    /// <summary>
    /// Whether this room is part of the layout the player walks through. Glitch and Beast Guts are entered
    /// by other means entirely, so a walking search neither reaches them nor should report on them - and
    /// they must not be treated as goals, or everything outside them looks like a dead end.
    /// </summary>
    private static bool IsWalkable(RoomAbstract room)
    {
        var environment = room.assignedRoomInfo?.environmentType;
        return environment != EnvironmentType.Glitch && environment != EnvironmentType.BeastGuts;
    }
}
