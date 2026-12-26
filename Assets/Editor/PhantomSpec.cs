using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// One room to try without authoring it: what to build, not the built thing. <see cref="PhantomRoomTrial"/>
/// turns these into RoomInfos for the length of a sweep, and <see cref="PhantomRoomWindow"/> edits them.
///
/// The line format is the whole point of keeping this separate. It is what <see cref="PhantomRoomTrial"/>
/// reads from PhantomRooms.txt, so a headless sweep needs no editor at all, and it is the spelling the
/// demand report prints in its "room to author" column, so a row of the authoring queue can be pasted
/// straight in. The window writes the same file rather than a format of its own: one store, and the two
/// ways in stay honest about each other.
/// </summary>
public sealed class PhantomSpec
{
    /// <summary>What a room's traversal path gates on, in the terms the catalogue actually gates them.</summary>
    public enum PathKind
    {
        /// <summary>No path at all. The room is one space with nothing dividing it.</summary>
        None,

        /// <summary>
        /// Splits the room and asks for nothing to cross. Far and away the commonest authored kind - 82 of
        /// the catalogue's 121 paths - and the one that matters most, since a room with any path at all
        /// escapes ReplaceRooms' bland rule.
        /// </summary>
        Free,

        /// <summary>Crossing needs a jump of <see cref="pathJump"/>.</summary>
        Jump,

        /// <summary>Crossing needs the grounded small gaps ability.</summary>
        Gap,

        /// <summary>Crossing needs a shot that ignores terrain.</summary>
        Pierce,
    }

    public EnvironmentType environment = EnvironmentType.Cave;
    public Int2D size = new Int2D(1, 1);

    /// <summary>
    /// Which cell along each side carries a door. The index runs along the side: column for up and down,
    /// row for left and right, and row 0 is the BOTTOM row - see <see cref="RoomConfiguration"/>, which is
    /// where that convention is spelled out and why it matters.
    /// </summary>
    public readonly List<int> up = new List<int>();

    public readonly List<int> right = new List<int>();
    public readonly List<int> down = new List<int>();
    public readonly List<int> left = new List<int>();

    /// <summary>
    /// The doors that must be connected for the room to be placed at all, as (side, cell) pairs. Always a
    /// subset of the doors above - the catalogue does the same thing, every one of its 138 required exits
    /// also appearing in possibleExits, because required marks a door rather than adding one.
    ///
    /// This is the cheaper half of authoring. A required entrance lets a room assume where the player comes
    /// in, so it can be built around that arrival instead of working from any side; the catalogue leans on
    /// it hardest at 1x1, where 61% of rooms have one.
    /// </summary>
    public readonly HashSet<(Direction side, int cell)> required = new HashSet<(Direction, int)>();

    public int copies = 1;
    public PathKind path = PathKind.None;
    public float pathJump = 9f;

    /// <summary>
    /// Above this, FindPathExtensionCandidates refuses the room outright - "Don't use rooms with more than
    /// 2 requiredExits to complete path. ReplaceRooms can handle that". No authored room exceeds it either.
    /// A phantom past it is not wrong, but it can only ever arrive by replacement, so it will read as a
    /// room nothing wanted rather than as one nothing could place.
    /// </summary>
    public const int MaxRequiredForPathExtension = 2;

    public bool IsRequired(Direction side, int cell) => required.Contains((side, cell));

    /// <summary>Marks a door required, adding the door itself if it was not there - required implies present.</summary>
    public void SetRequired(Direction side, int cell, bool isRequired)
    {
        if (isRequired)
        {
            var doors = DoorsOn(side);
            if (!doors.Contains(cell)) { doors.Add(cell); doors.Sort(); }
            required.Add((side, cell));
        }
        else
        {
            required.Remove((side, cell));
        }
    }

    public List<int> DoorsOn(Direction side)
    {
        switch (side)
        {
            case Direction.Up: return up;
            case Direction.Right: return right;
            case Direction.Down: return down;
            default: return left;
        }
    }

    public RoomConfiguration Configuration() => new RoomConfiguration(size, up, right, down, left);

    /// <summary>Required doors that sit on a cell the room still has, which is what actually gets built.</summary>
    public IEnumerable<(Direction side, int cell)> RequiredDoors() =>
        required.Where(door => DoorsOn(door.side).Contains(door.cell));

    /// <summary>A cell cannot be split in two, and nothing in the catalogue tries.</summary>
    public bool CanHavePath => size.x > 1 || size.y > 1;

    /// <summary>What crossing the path costs, or null when there is no path.</summary>
    public TraversalLimitations PathLimitations()
    {
        if (path == PathKind.None) return null;

        var limitations = new TraversalLimitations { supportedDamageTypes = DamageType.Generic };

        switch (path)
        {
            case PathKind.Jump: limitations.requiredJumpHeight = pathJump; break;
            case PathKind.Gap: limitations.requiresGroundedSmallGaps = true; break;
            case PathKind.Pierce: limitations.requiresShotIgnoresTerrain = true; break;
        }

        return limitations;
    }

    /// <summary>
    /// Names the path in the room's scene name as well as the report. Without it two specs differing only
    /// by their path build rooms with the same name, and every count downstream - repeats, placements -
    /// silently merges them.
    /// </summary>
    public string PathLabel()
    {
        switch (path)
        {
            case PathKind.Free: return "path";
            case PathKind.Jump: return $"path@{pathJump:0.#}";
            case PathKind.Gap: return "path:gap";
            case PathKind.Pierce: return "path:pierce";
            default: return "";
        }
    }

    /// <summary>
    /// The doors as an authoring brief, with a "!" on every cell that has to be connected: "R@0,1!" is two
    /// right doors of which the upper one is required.
    ///
    /// Falls back to spelling the sides out whenever anything is required, even on a room that offers every
    /// door - "all exits" says nothing about which of them are mandatory, and a shorthand that drops half
    /// the brief is worse than a longer line.
    /// </summary>
    public string DoorLabel()
    {
        var configuration = Configuration();
        if (required.Count == 0) return configuration.DoorLabel();

        var parts = new List<string>();

        foreach (var side in RoomConfiguration.sides)
        {
            var doors = configuration.DoorsAlong(side);
            if (doors.Count == 0) continue;

            var cells = doors.Select(cell => IsRequired(side, cell) ? $"{cell}{Required}" : cell.ToString());
            parts.Add($"{Letter(side)}@{string.Join(",", cells)}");
        }

        return parts.Count == 0 ? "no doors" : string.Join(" ", parts);
    }

    /// <summary>Marks a cell as a door that must be connected, rather than one that may be.</summary>
    private const char Required = '!';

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

    public string Label()
    {
        var label = PathLabel();
        return $"{environment} {Configuration().SizeLabel()} {DoorLabel()}" +
               (label.Length > 0 ? $" +{label}" : "") + (copies > 1 ? $" x{copies}" : "");
    }

    /// <summary>The spec as one line of PhantomRooms.txt, which <see cref="TryParse"/> reads back.</summary>
    public string ToLine()
    {
        var text = $"{environment} {Configuration().SizeLabel()} {DoorLabel()}";
        var label = PathLabel();
        if (label.Length > 0) text += $" +{label}";
        if (copies != 1) text += $" x{copies}";
        return text;
    }

    /// <summary>
    /// Reads one line. Accepts "all exits", the "R@1" form naming the cells a side's doors sit on, and the
    /// older bare-count "R2" form, which fills from the bottom - a guess at which room was meant, kept
    /// because the demand report printed counts before it printed cells.
    /// </summary>
    public static bool TryParse(string text, out PhantomSpec spec)
    {
        spec = null;

        var parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        if (!Enum.TryParse<EnvironmentType>(parts[0], out var environment)) return false;

        var dimensions = parts[1].Split('x');
        if (dimensions.Length != 2) return false;
        if (!int.TryParse(dimensions[0], out var width) || !int.TryParse(dimensions[1], out var height)) return false;
        if (width <= 0 || height <= 0) return false;

        var parsed = new PhantomSpec { environment = environment, size = new Int2D(width, height) };
        var allExits = false;

        for (var i = 2; i < parts.Length; i++)
        {
            var token = parts[i];

            if (token.Equals("all", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("exits", StringComparison.OrdinalIgnoreCase))
            {
                allExits = true;
                continue;
            }

            if (token.StartsWith("x", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(token.Substring(1), out var copies))
            {
                if (copies <= 0) return false;
                parsed.copies = copies;
                continue;
            }

            if (token.StartsWith("+path", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryParsePath(token, parsed)) return false;
                continue;
            }

            if (token.Length < 2) return false;
            if (!TryParseSide(token, parsed)) return false;
        }

        if (allExits)
        {
            parsed.up.AddRange(Enumerable.Range(0, width));
            parsed.down.AddRange(Enumerable.Range(0, width));
            parsed.left.AddRange(Enumerable.Range(0, height));
            parsed.right.AddRange(Enumerable.Range(0, height));
        }

        //a door has to sit on a cell the room actually has, and a room with no doors is not a room
        if (parsed.up.Concat(parsed.down).Any(cell => cell >= width)) return false;
        if (parsed.left.Concat(parsed.right).Any(cell => cell >= height)) return false;
        if (parsed.up.Count + parsed.right.Count + parsed.down.Count + parsed.left.Count == 0) return false;
        if (parsed.path != PathKind.None && !parsed.CanHavePath) return false;

        spec = parsed;
        return true;
    }

    private static bool TryParseSide(string token, PhantomSpec spec)
    {
        var cells = new List<int>();

        var side = char.ToUpperInvariant(token[0]);
        var mandatory = new List<int>();

        if (token[1] == '@')
        {
            foreach (var cell in token.Substring(2).Split(','))
            {
                var text = cell;
                //a trailing marker says this door has to be connected, not merely that it exists
                var isRequired = text.EndsWith(Required.ToString(), StringComparison.Ordinal);
                if (isRequired) text = text.Substring(0, text.Length - 1);

                if (!int.TryParse(text, out var index) || index < 0) return false;
                cells.Add(index);
                if (isRequired) mandatory.Add(index);
            }
        }
        else
        {
            if (!int.TryParse(token.Substring(1), out var count) || count < 0) return false;
            for (var cell = 0; cell < count; cell++) cells.Add(cell);
        }

        Direction direction;

        switch (side)
        {
            case 'U': direction = Direction.Up; break;
            case 'R': direction = Direction.Right; break;
            case 'D': direction = Direction.Down; break;
            case 'L': direction = Direction.Left; break;
            default: return false;
        }

        var doors = spec.DoorsOn(direction);
        doors.Clear();
        doors.AddRange(cells);
        foreach (var cell in mandatory) spec.required.Add((direction, cell));
        return true;
    }

    private static bool TryParsePath(string token, PhantomSpec spec)
    {
        var rest = token.Substring("+path".Length);

        if (rest.Length == 0)
        {
            spec.path = PathKind.Free;
            return true;
        }

        if (rest[0] == '@')
        {
            if (!float.TryParse(rest.Substring(1), out var jump) || jump < 0) return false;
            spec.path = PathKind.Jump;
            spec.pathJump = jump;
            return true;
        }

        if (rest[0] != ':') return false;

        switch (rest.Substring(1).ToLowerInvariant())
        {
            case "gap": spec.path = PathKind.Gap; return true;
            case "pierce": spec.path = PathKind.Pierce; return true;
            default: return false;
        }
    }
}
