using System.Collections.Generic;
using System.Linq;

/// <summary>
/// A read-only view of where the rooms sit: which room occupies each cell, and how big the grid is. Most of
/// what generation asks a <see cref="RoomLayout"/> is really one of these questions, so taking a RoomGrid
/// instead of a whole layout says so - and lets a caller be tested without building a layout at all.
/// </summary>
/// <remarks>
/// A view, not a copy. It is only valid while the layout it came from is unchanged, which is why nothing
/// here writes: a search that placed rooms as it went would invalidate its own view.
/// </remarks>
public readonly struct RoomGrid
{
    private readonly int[,] _cells;
    private readonly List<RoomAbstract> _rooms;

    public int width { get; }
    public int height { get; }

    public RoomGrid(int[,] cells, List<RoomAbstract> rooms, int width, int height)
    {
        _cells = cells;
        _rooms = rooms;
        this.width = width;
        this.height = height;
    }

    public bool Contains(Int2D position)
    {
        return position.x < width && position.y < height && position is { x: >= 0, y: >= 0 };
    }

    /// <summary>The room covering this cell, or null when it is empty or off the grid.</summary>
    public RoomAbstract RoomAt(Int2D position)
    {
        if (!Contains(position)) return null;
        var index = _cells[position.x, position.y];
        return index > -1 ? _rooms[index] : null;
    }

    public bool ValidRoomPlacement(Int2D position, Int2D size, int buffer = 0)
    {
        return LayoutExtensions.ValidRoomPlacement(position, size, _cells, width, height, buffer);
    }

    /// <summary>The exit facing this one from the room on the other side, or null if there is nothing there.</summary>
    public ExitAbstract ConnectedExit(ExitAbstract exit)
    {
        var target = exit.TargetPosition();
        var destination = RoomAt(target);
        return destination?.exits.FirstOrDefault(e =>
            e.direction == exit.direction.Opposite() && e.globalGridPosition == target);
    }
}
