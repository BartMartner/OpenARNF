using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Replacing one environment's region of a generated map with the same region from another generation: finding
/// the pattern and environment choices the map was made with, checking the new rooms fit around the rooms that
/// stay, and moving them across with only the doors between them kept. A room belongs to a region when its centre
/// lies in it, whatever its environment, so transition rooms go with the region they stand in.
/// </summary>
public static class EnvironmentReroll
{
    /// <summary>The pattern the map was generated from, or null when it names none of its mode's patterns.</summary>
    public static LayoutPattern FindPattern(RoomLayout layout) =>
        string.IsNullOrEmpty(layout.patternName)
            ? null
            : MapMakerSession.Patterns(layout.gameMode).FirstOrDefault(p => p.name == layout.patternName);

    /// <summary>
    /// The <see cref="EnvironmentSlots"/> choice per pair that reproduces where the map's environments are. In a
    /// pattern authored with only the first of a pair, the map took the second if it has any of its rooms; in one
    /// authored with both, the pair is swapped if the first's rooms sit mostly in the second's authored region.
    /// </summary>
    public static int[] DetectChoices(RoomLayout layout, LayoutPattern pattern)
    {
        var choices = new int[EnvironmentSlots.Pairs.Length];
        for (var i = 0; i < choices.Length; i++)
        {
            var (first, second) = EnvironmentSlots.Pairs[i];
            var firstRegion = pattern.environmentLimits.FirstOrDefault(l => l.type == first);
            var secondRegion = pattern.environmentLimits.FirstOrDefault(l => l.type == second);

            bool swapped;
            if (secondRegion == null)
            {
                swapped = layout.roomAbstracts.Any(r => r.assignedRoomInfo.environmentType == second);
            }
            else
            {
                var firstRooms = layout.roomAbstracts.Where(r => r.assignedRoomInfo.environmentType == first).ToList();
                var inOwn = firstRegion == null ? 0 : firstRooms.Count(r => firstRegion.bounds.Contains(r.nonDiscreteCenter));
                var inOther = firstRooms.Count(r => secondRegion.bounds.Contains(r.nonDiscreteCenter));
                swapped = inOther > inOwn;
            }

            choices[i] = swapped ? EnvironmentSlots.Second : EnvironmentSlots.First;
        }

        return choices;
    }

    /// <summary>
    /// Where <paramref name="environment"/> stands in <paramref name="pattern"/> under <paramref name="choices"/>:
    /// the authored region of whichever environment it takes the place of. Null when the pattern has no such region.
    /// </summary>
    public static Rect? Region(LayoutPattern pattern, int[] choices, EnvironmentType environment)
    {
        var authored = environment;
        for (var i = 0; i < EnvironmentSlots.Pairs.Length && i < choices.Length; i++)
        {
            if (choices[i] != EnvironmentSlots.Second) continue;
            var (first, second) = EnvironmentSlots.Pairs[i];
            if (environment == first) authored = second;
            else if (environment == second) authored = first;
        }

        var limit = pattern.environmentLimits.FirstOrDefault(l => l.type == authored);
        return limit?.bounds;
    }

    /// <summary>
    /// The other environment of <paramref name="environment"/>'s pair, when <paramref name="pattern"/> is authored
    /// with only one of them and so can take either; null otherwise.
    /// </summary>
    public static EnvironmentType? Alternative(LayoutPattern pattern, EnvironmentType environment)
    {
        foreach (var (first, second) in EnvironmentSlots.Pairs)
        {
            if (environment != first && environment != second) continue;
            var authoredBoth = pattern.environmentLimits.Any(l => l.type == first) && pattern.environmentLimits.Any(l => l.type == second);
            return authoredBoth ? null : environment == first ? second : first;
        }

        return null;
    }

    /// <summary><paramref name="choices"/> with the pair holding <paramref name="replacement"/> set so it is the one generated.</summary>
    public static int[] WithReplacement(int[] choices, EnvironmentType replacement)
    {
        var replaced = (int[])choices.Clone();
        for (var i = 0; i < EnvironmentSlots.Pairs.Length && i < replaced.Length; i++)
        {
            var (first, second) = EnvironmentSlots.Pairs[i];
            if (replacement == first) replaced[i] = EnvironmentSlots.First;
            else if (replacement == second) replaced[i] = EnvironmentSlots.Second;
        }

        return replaced;
    }

    private static List<RoomAbstract> RoomsIn(RoomLayout layout, Rect region) =>
        layout.roomAbstracts.Where(r => region.Contains(r.nonDiscreteCenter)).ToList();

    private static IEnumerable<Int2D> Cells(RoomAbstract room)
    {
        for (var x = 0; x < room.width; x++)
        {
            for (var y = 0; y < room.height; y++)
            {
                yield return new Int2D(room.gridPosition.x + x, room.gridPosition.y - y);
            }
        }
    }

    /// <summary>
    /// The map's rooms outside the region that <paramref name="candidate"/>'s rooms in the region would land on,
    /// or null when one would land off the map's grid.
    /// </summary>
    public static HashSet<RoomAbstract> Overlapped(RoomLayout layout, RoomLayout candidate, Rect region)
    {
        var leaving = new HashSet<RoomAbstract>(RoomsIn(layout, region));
        var overlapped = new HashSet<RoomAbstract>();
        foreach (var room in RoomsIn(candidate, region))
        {
            foreach (var cell in Cells(room))
            {
                if (cell.x < 0 || cell.y < 0 || cell.x >= layout.width || cell.y >= layout.height) return null;
                var occupant = layout.GetRoomAtPositon(cell);
                if (occupant != null && !leaving.Contains(occupant)) overlapped.Add(occupant);
            }
        }

        return overlapped;
    }

    /// <summary>Whether <paramref name="candidate"/>'s rooms in the region land only on empty cells or cells of rooms being cleared.</summary>
    public static bool Fits(RoomLayout layout, RoomLayout candidate, Rect region) =>
        Overlapped(layout, candidate, region) is { Count: 0 };

    /// <summary>
    /// Clears the map's rooms in the region, and <paramref name="alsoClear"/>, and moves <paramref name="candidate"/>'s
    /// across, keeping only the doors between the moved rooms. Permanent object ids are renumbered past the map's
    /// own, a moved starting room becomes the start unless the map still has one elsewhere, and the region is
    /// recorded under <paramref name="replacement"/> in place of <paramref name="environment"/>. Returns how many
    /// rooms were moved.
    /// </summary>
    public static int Transplant(RoomLayout layout, RoomLayout candidate, Rect region, EnvironmentType environment,
        EnvironmentType replacement, IEnumerable<RoomAbstract> alsoClear = null)
    {
        foreach (var room in RoomsIn(layout, region).Concat(alsoClear ?? Enumerable.Empty<RoomAbstract>()).Distinct().ToList())
        {
            LayoutAuthoring.Remove(layout, room);
        }

        var incoming = RoomsIn(candidate, region);
        var covered = new HashSet<Int2D>(incoming.SelectMany(Cells));
        var nextId = layout.roomAbstracts.SelectMany(r => r.permanentStateObjectGlobalIds).DefaultIfEmpty(-1).Max() + 1;

        foreach (var room in incoming)
        {
            room.exits.RemoveAll(e => !covered.Contains(e.TargetPosition()));
            for (var i = 0; i < room.permanentStateObjectGlobalIds.Count; i++) room.permanentStateObjectGlobalIds[i] = nextId++;

            if (room.isStartingRoom && layout.GetRoomAtPositon(layout.startingPosition) != null) room.isStartingRoom = false;
            layout.Add(room, room.seed);
            if (room.isStartingRoom) layout.startingPosition = room.gridPosition;
        }

        if (replacement != environment) layout.environmentLimits.Remove(environment);
        if (candidate.environmentLimits.TryGetValue(replacement, out var limits)) layout.environmentLimits[replacement] = limits;
        return incoming.Count;
    }
}
