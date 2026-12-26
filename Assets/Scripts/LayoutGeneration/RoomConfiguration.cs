using System.Collections.Generic;
using System.Linq;

/// <summary>
/// A room's shape and doors, at the altitude authoring happens at: how big it is, and which cell each door
/// sits on. "2x3 L@0 R@0" is a brief you can build from - a 2x3 with a left door and a right door, both on
/// the bottom row.
///
/// Positions are part of it, and have to be. A door reaches exactly one neighbouring cell, so a left door
/// on the bottom row is no use to a path arriving at the top one: where the door sits decides whether a
/// room can take a placement at all, which makes it eligibility rather than authoring detail. Counting
/// doors per side and dropping the cell - which this did at first - prices a room against demand it cannot
/// serve, and the phantom trial caught it doing exactly that.
///
/// A side's index runs along it: column for the top and bottom sides, row for the left and right. Row 0 is
/// the BOTTOM row, following local grid positions, where (0,0) is a room's bottom left cell. A room's
/// gridPosition is its top left cell, which is the opposite convention, and mixing the two is a standing
/// trap in this codebase.
///
/// Shared by the census (what the catalogue supplies), the demand report (what generation asks for) and
/// the phantom trial (what a new room would change), so all three can be read against each other. Keep it
/// that way: two spellings of "configuration" that drift apart make the join silently wrong rather than
/// loudly broken.
/// </summary>
public readonly struct RoomConfiguration
{
    public readonly Int2D size;

    /// <summary>
    /// Which cell along each side carries a door, ascending, and never null. Duplicates are possible in
    /// principle - two doors on one cell facing the same way - and are left as they come rather than
    /// collapsed, so a room that really does that is not quietly described as something else.
    /// </summary>
    private readonly int[] _up, _right, _down, _left;

    public RoomConfiguration(Int2D size, IEnumerable<int> up, IEnumerable<int> right, IEnumerable<int> down,
        IEnumerable<int> left)
    {
        this.size = size;
        _up = Sorted(up);
        _right = Sorted(right);
        _down = Sorted(down);
        _left = Sorted(left);
    }

    private static int[] Sorted(IEnumerable<int> indices) =>
        indices == null ? new int[0] : indices.OrderBy(i => i).ToArray();

    public static RoomConfiguration Of(RoomInfo info)
    {
        var up = new List<int>();
        var right = new List<int>();
        var down = new List<int>();
        var left = new List<int>();

        foreach (var exit in info.possibleExits)
        {
            Add(exit.direction, exit.localGridPosition, up, right, down, left);
        }

        return new RoomConfiguration(info.size, up, right, down, left);
    }

    /// <summary>Files one door under its side, by the index that runs along that side.</summary>
    public static void Add(Direction direction, Int2D localGridPosition, List<int> up, List<int> right,
        List<int> down, List<int> left)
    {
        switch (direction)
        {
            case Direction.Up: up.Add(localGridPosition.x); break;
            case Direction.Down: down.Add(localGridPosition.x); break;
            case Direction.Left: left.Add(localGridPosition.y); break;
            case Direction.Right: right.Add(localGridPosition.y); break;
        }
    }

    /// <summary>How many doors a side can hold: a room's width along the top and bottom, its height up the sides.</summary>
    public int Capacity(Direction direction) =>
        direction == Direction.Up || direction == Direction.Down ? size.x : size.y;

    /// <summary>The cells along one side that carry a door, ascending.</summary>
    public IReadOnlyList<int> DoorsAlong(Direction direction)
    {
        switch (direction)
        {
            case Direction.Up: return _up ?? (IReadOnlyList<int>)new int[0];
            case Direction.Right: return _right ?? (IReadOnlyList<int>)new int[0];
            case Direction.Down: return _down ?? (IReadOnlyList<int>)new int[0];
            case Direction.Left: return _left ?? (IReadOnlyList<int>)new int[0];
            default: return new int[0];
        }
    }

    public int DoorsOn(Direction direction) => DoorsAlong(direction).Count;

    public bool HasDoorOn(Direction direction) => DoorsOn(direction) > 0;

    /// <summary>
    /// Whether this room offers a door everywhere <paramref name="wanted"/> needs one, and so could take
    /// any placement that shape took. Compares cells, not counts: a right door one row up from the one
    /// wanted reaches a different room and does not answer it.
    /// </summary>
    public bool Covers(RoomConfiguration wanted)
    {
        if (size != wanted.size) return false;

        foreach (var side in sides)
        {
            var mine = DoorsAlong(side);
            foreach (var cell in wanted.DoorsAlong(side))
            {
                if (!mine.Contains(cell)) return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Every side filled on every cell - the same test as <see cref="RoomInfo.HasAllPossibleExitsForSize"/>,
    /// restated in these terms so the reports and the generator agree on what "all exit" means.
    /// </summary>
    public bool IsAllExit =>
        DoorsOn(Direction.Up) == size.x && DoorsOn(Direction.Down) == size.x &&
        DoorsOn(Direction.Left) == size.y && DoorsOn(Direction.Right) == size.y;

    public static readonly Direction[] sides =
        { Direction.Up, Direction.Right, Direction.Down, Direction.Left };

    /// <summary>The sides with at least one door, as "UDLR" - the coarse shape, for grouping.</summary>
    public string DirectionSet()
    {
        var text = "";
        if (HasDoorOn(Direction.Up)) text += "U";
        if (HasDoorOn(Direction.Down)) text += "D";
        if (HasDoorOn(Direction.Left)) text += "L";
        if (HasDoorOn(Direction.Right)) text += "R";
        return text.Length == 0 ? "none" : text;
    }

    /// <summary>
    /// The doors as an authoring brief: "all exits", or each side with the cells its doors sit on -
    /// "U@0 R@0,2" being a door in the top side's first column and two right doors, on rows 0 and 2.
    /// </summary>
    public string DoorLabel()
    {
        if (IsAllExit) return "all exits";

        var parts = new List<string>();

        foreach (var side in sides)
        {
            var doors = DoorsAlong(side);
            if (doors.Count == 0) continue;
            parts.Add($"{Letter(side)}@{string.Join(",", doors)}");
        }

        return parts.Count == 0 ? "no doors" : string.Join(" ", parts);
    }

    private static string Letter(Direction side)
    {
        switch (side)
        {
            case Direction.Up: return "U";
            case Direction.Right: return "R";
            case Direction.Down: return "D";
            default: return "L";
        }
    }

    public string SizeLabel() => $"{size.x}x{size.y}";

    public override string ToString() => $"{SizeLabel()} {DoorLabel()}";
}
