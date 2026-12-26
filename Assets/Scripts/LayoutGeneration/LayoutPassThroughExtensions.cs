using System.Collections.Generic;
using System.Linq;
using static LayoutItemRoomShortcutExtensions;

/// <summary>
/// Gives each gated item room a second, ungated way out, so the player walks through it and sees the item
/// rather than visiting a dead end. The way out may run through a few new rooms.
///
/// With nothing locking the loop, everything on it has to open up at the same point in the run: joined to an
/// earlier room it would let the player in ahead of the item room's own route, and to a later one, out.
/// </summary>
public static class LayoutPassThroughExtensions
{
    private const int MaxRooms = 3;

    /// <summary>A loop back to a room at least this many rooms away is not worth lengthening.</summary>
    private const int GoodLoopSteps = 5;

    /// <summary>Openings followed out of each new room, nearest to a target first.</summary>
    private const int OpeningsTried = 6;

    private sealed class Hop
    {
        public RoomAbstract room;
        public ExitLimitations entrance;
        public ExitLimitations exit;
    }

    private sealed class Link
    {
        public ExitLimitations itemRoomExit;

        /// <summary>The rooms to place, in order from the item room. Empty when the two rooms already touch.</summary>
        public List<Hop> hops;

        public RoomAbstract target;
        public ExitLimitations targetExit;
    }

    private sealed class Search
    {
        public RoomLayout layout;
        public RoomGrid grid;
        public RoomAbstract itemRoom;
        public List<RoomInfo> rooms;
        public readonly List<Link> links = new();

        /// <summary>Doors a loop can end at, by the cell they are in and the direction they are entered.</summary>
        public readonly Dictionary<(Int2D, Direction), (RoomAbstract room, ExitLimitations exit)> doors = new();

        /// <summary>Free cells from which one of those doors can be reached, by how many cells away it is.</summary>
        public readonly Dictionary<Int2D, int> distances = new();
    }

    /// <returns>how many item rooms became pass-throughs</returns>
    public static int AddItemRoomPassThroughs(this RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos)
    {
        if (layout.traversalCapabilities == null || layout.traversalCapabilities.Count == 0) return 0;

        var added = 0;
        var deadEnds = layout.roomAbstracts
            .Where(r => r.assignedRoomInfo is { hasItemGate: true } && r.exits.Count == 1).ToList();

        foreach (var itemRoom in deadEnds)
        {
            if (!roomInfos.TryGetValue(itemRoom.assignedRoomInfo.environmentType, out var roomList)) continue;

            var steps = StepsFrom(layout, itemRoom);
            int Saved(Link link) => steps.TryGetValue(link.target, out var count) ? count : 0;

            //the longest way round is the one a pass-through saves the most of
            var links = FindLinks(layout, roomList, itemRoom, link => Saved(link) >= GoodLoopSteps)
                .OrderByDescending(Saved)
                .ThenBy(l => l.hops.Count)
                .ThenBy(l => l.hops.Sum(h => RoomUseCount(layout, h.room.assignedRoomInfo)));

            if (links.Any(link => Wire(layout, random, itemRoom, link))) added++;
        }

        return added;
    }

    private static Dictionary<RoomAbstract, int> StepsFrom(RoomLayout layout, RoomAbstract start)
    {
        var grid = layout.grid;
        var steps = new Dictionary<RoomAbstract, int> { [start] = 0 };
        var queue = new Queue<RoomAbstract>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var room = queue.Dequeue();
            foreach (var next in room.GetConnectedRooms(grid))
            {
                if (next == null || !steps.TryAdd(next, steps[room] + 1)) continue;
                queue.Enqueue(next);
            }
        }

        return steps;
    }

    private static List<Link> FindLinks(RoomLayout layout, RoomLists roomList, RoomAbstract itemRoom,
        System.Func<Link, bool> isGood)
    {
        var search = new Search
        {
            layout = layout, grid = layout.grid, itemRoom = itemRoom,
            rooms = roomList.generalRoomInfos.FindAll(info => info.traversalPaths.Count == 0 &&
                info.traversalLimitations.CapabilitesSufficient(layout.traversalCapabilities[0],
                    itemRoom.environmentalEffect)),
        };
        FindDoors(search);

        var ways = itemRoom.GetAllUnusedExits().FindAll(e => IsOpen(layout, itemRoom, e));
        foreach (var way in ways)
        {
            if (search.doors.TryGetValue((itemRoom.GetExitTarget(way), way.direction), out var door))
            {
                search.links.Add(new Link
                {
                    itemRoomExit = way, hops = new List<Hop>(), target = door.room, targetExit = door.exit,
                });
            }
        }

        for (var count = 1; count <= MaxRooms && !search.links.Any(isGood); count++)
        {
            foreach (var way in ways)
            {
                AddHops(search, way, new List<Hop>(), itemRoom.GetExitTarget(way), way.direction, count);
            }
        }

        return search.links;
    }

    private static void FindDoors(Search search)
    {
        var layout = search.layout;
        var frontier = new Queue<Int2D>();

        foreach (var target in layout.roomAbstracts)
        {
            if (QualifiesAsTarget(layout, search.itemRoom, target) != null) continue;

            foreach (var exit in target.GetAllUnusedExits())
            {
                var outside = target.GetExitTarget(exit);
                var neighbour = search.grid.RoomAt(outside);
                if (neighbour != null && neighbour != search.itemRoom) continue;

                var arriving = exit.direction.Opposite();
                var cell = outside + arriving.ToInt2D();
                var found = FindTargetExit(layout, search.itemRoom, target, cell, arriving, neighbour);
                if (found == null) continue;

                search.doors[(cell, arriving)] = (target, found);
                if (neighbour == null && IsFree(search, outside) && search.distances.TryAdd(outside, 0))
                {
                    frontier.Enqueue(outside);
                }
            }
        }

        while (frontier.Count > 0)
        {
            var cell = frontier.Dequeue();
            foreach (var direction in Directions)
            {
                var next = cell + direction.ToInt2D();
                if (!IsFree(search, next) || !search.distances.TryAdd(next, search.distances[cell] + 1)) continue;
                frontier.Enqueue(next);
            }
        }
    }

    /// <summary>
    /// Every way to reach a door by placing exactly <paramref name="count"/> more rooms, the first of them
    /// entered at <paramref name="cell"/>.
    /// </summary>
    private static void AddHops(Search search, ExitLimitations itemRoomExit, List<Hop> placed, Int2D cell,
        Direction heading, int count)
    {
        if (!search.distances.ContainsKey(cell)) return;

        var openings = new Dictionary<(Int2D, Int2D, Int2D, Direction), Hop>();

        foreach (var info in search.rooms)
        {
            if (placed.Any(h => h.room.assignedRoomInfo == info)) continue;

            foreach (var entrance in info.possibleExits)
            {
                if (entrance.direction != heading.Opposite() || entrance.unsafeEntry) continue;

                var room = search.grid.TryPlaceRoomByEntrance(info, cell, entrance, null, true);
                if (room == null || !FitsEnvironment(search.layout, room, info.environmentType)) continue;
                if (placed.Count > 0 && room.GetPositionsInRoom().Any(p => IsTaken(placed, p))) continue;

                room.environmentalEffect = search.itemRoom.environmentalEffect;
                if (!IsOpen(search.layout, room, entrance)) continue;

                foreach (var exit in info.possibleExits)
                {
                    if (exit.MatchesPosAndDir(entrance) || exit.unsafeEntry) continue;

                    var next = room.GetExitTarget(exit);
                    var ends = search.doors.TryGetValue((next, exit.direction), out var door);
                    if (count == 1 ? !ends : !search.distances.ContainsKey(next) || IsTaken(placed, next)) continue;
                    if (!IsOpen(search.layout, room, exit) || !AllRequiredExitsWired(info, entrance, exit)) continue;

                    var hop = new Hop { room = room, entrance = entrance, exit = exit };
                    if (count == 1)
                    {
                        search.links.Add(new Link
                        {
                            itemRoomExit = itemRoomExit, hops = new List<Hop>(placed) { hop },
                            target = door.room, targetExit = door.exit,
                        });
                        continue;
                    }

                    //rooms of the same shape leading to the same place differ only in how worn out they are
                    var key = (room.gridPosition, info.size, next, exit.direction);
                    if (!openings.TryGetValue(key, out var rival) ||
                        RoomUseCount(search.layout, info) < RoomUseCount(search.layout, rival.room.assignedRoomInfo))
                    {
                        openings[key] = hop;
                    }
                }
            }
        }

        var nearest = openings.Values.OrderBy(h => search.distances[h.room.GetExitTarget(h.exit)])
            .ThenBy(h => RoomUseCount(search.layout, h.room.assignedRoomInfo)).Take(OpeningsTried);

        foreach (var hop in nearest)
        {
            AddHops(search, itemRoomExit, new List<Hop>(placed) { hop }, hop.room.GetExitTarget(hop.exit),
                hop.exit.direction, count - 1);
        }
    }

    private static readonly Direction[] Directions =
        { Direction.Up, Direction.Down, Direction.Left, Direction.Right };

    private static bool IsFree(Search search, Int2D cell)
    {
        return search.layout.ContainsPosition(cell, search.itemRoom.assignedRoomInfo.environmentType) &&
               search.grid.RoomAt(cell) == null;
    }

    private static bool IsTaken(List<Hop> placed, Int2D cell)
    {
        return placed.Any(h => h.room.GetPositionsInRoom().Contains(cell));
    }

    /// <summary>The target's door for the link, or null when the room will not do.</summary>
    private static ExitLimitations FindTargetExit(RoomLayout layout, RoomAbstract itemRoom, RoomAbstract target,
        Int2D cell, Direction arrivingFrom, RoomAbstract permitted)
    {
        if (QualifiesAsTarget(layout, itemRoom, target) != null) return null;

        var exit = ReciprocalExit(layout, target, cell, arrivingFrom, permitted);
        if (exit == null || exit.unsafeEntry || !IsOpen(layout, target, exit)) return null;

        var doorIndex = target.GetExpectedCapabilitiesIndex(exit.localGridPosition);
        if (doorIndex != itemRoom.expectedCapabilitiesIndex) return null;

        return OpenToThePlayerBy(layout, target, doorIndex) ? exit : null;
    }

    /// <summary>Whether a player with no items can use this door, and nothing in the room is in its way.</summary>
    private static bool IsOpen(RoomLayout layout, RoomAbstract room, ExitLimitations exit)
    {
        return !room.minorItems.Any(m => m.ExitConflicts(exit)) &&
               exit.toExit.CapabilitesSufficient(layout.traversalCapabilities[0], room.environmentalEffect);
    }

    private static bool Wire(RoomLayout layout, MicrosoftRandom random, RoomAbstract itemRoom, Link link)
    {
        var doorways = new List<(RoomAbstract room, ExitAbstract exit)>();
        var from = itemRoom;
        var fromExit = link.itemRoomExit;

        foreach (var hop in link.hops)
        {
            hop.room.expectedCapabilitiesIndex = itemRoom.expectedCapabilitiesIndex;
            hop.room.useAltTileset = itemRoom.useAltTileset;
            hop.room.altPalette = itemRoom.altPalette;
            hop.room.parentPath = itemRoom.parentPath;

            if (!TryBuildDoorway(layout, random, from, fromExit, hop.room, hop.entrance, doorways)) return false;
            from = hop.room;
            fromExit = hop.exit;
        }

        if (!TryBuildDoorway(layout, random, from, fromExit, link.target, link.targetExit, doorways)) return false;

        foreach (var hop in link.hops) layout.Add(hop.room, random.ZeroToMaxInt());
        foreach (var (room, exit) in doorways) room.exits.Add(exit);
        return true;
    }

    private static bool TryBuildDoorway(RoomLayout layout, MicrosoftRandom random, RoomAbstract from,
        ExitLimitations fromExit, RoomAbstract to, ExitLimitations toExit,
        List<(RoomAbstract, ExitAbstract)> doorways)
    {
        var emptyHanded = layout.traversalCapabilities[0];
        var nearRequirements = LayoutExtensions.GetRandomSuitableRequirements(random, emptyHanded,
            fromExit.toExit, from.environmentalEffect);
        var farRequirements = LayoutExtensions.GetRandomSuitableRequirements(random, emptyHanded,
            toExit.toExit, to.environmentalEffect);
        if (nearRequirements == null || farRequirements == null) return false;

        MatchDoorColour(nearRequirements, farRequirements);
        var near = new ExitAbstract(fromExit, from, nearRequirements, layout.password);
        var far = new ExitAbstract(toExit, to, farRequirements, layout.password);
        if (!fromExit.CanSupportExitAbstract(near) || !toExit.CanSupportExitAbstract(far)) return false;

        doorways.Add((from, near));
        doorways.Add((to, far));
        return true;
    }
}
