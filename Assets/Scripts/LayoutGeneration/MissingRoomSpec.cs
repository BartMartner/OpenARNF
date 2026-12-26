using System.Collections.Generic;
using System.Linq;
using System.Text;

/// <summary>
/// The room the catalogue could not supply at one point on one path: where it had to fit, how it had to be
/// entered and left, and what gate it had to carry.
///
/// Kept as data rather than a log line so the same facts can be read twice - once as a warning while
/// generating, and once aggregated across many runs to say which room is worth authoring first. See
/// <see cref="GroupKey"/> for what counts as "the same missing room" across seeds.
/// </summary>
public sealed class MissingRoomSpec
{
    public EnvironmentType environment;
    public Int2D cell;

    /// <summary>Empty cells running out from <see cref="cell"/>, which is what bounds the room's size.</summary>
    public int freeLeft, freeRight, freeUp, freeDown;

    /// <summary>The direction the room's entrance has to face, back towards where the path came from.</summary>
    public Direction entranceFacing;

    /// <summary>Directions to the neighbouring cells still on the path - the room has to leave by one.</summary>
    public List<Direction> exitsWanted = new();

    public EnvironmentalEffect environmentalEffect;
    public bool needsGate;

    /// <summary>
    /// The generation job that wanted this path - AddShops, AddMinorItems, AddMegaBeast, ConnectSegments and
    /// so on. Says whether a shortfall is costing the run an item, a shortcut or the critical path, which
    /// the geometry alone cannot: the same missing room is a different problem depending on who wanted it.
    /// </summary>
    public string calledBy;

    /// <summary>The job that wanted this path, safe to print - specs built by hand in tests carry no name.</summary>
    public string Caller => string.IsNullOrEmpty(calledBy) ? "an unnamed caller" : calledBy;

    /// <summary>What the gate demands, or null when no gate was required.</summary>
    public TraversalRequirements gate;

    public int roomsSearched;

    /// <summary>How many rooms in this environment could carry the gate with geometry ignored entirely.</summary>
    public int roomsThatCouldExpressGate;

    /// <summary>Of those, how many carry it on a door.</summary>
    public int roomsExpressingViaDoor;

    /// <summary>Of those, how many carry it on a traversal path splitting the room in two.</summary>
    public int roomsExpressingViaTraversalPath;

    /// <summary>
    /// How many carry it on a door that actually faces the way the path needs to leave. This is the number
    /// that matters for a straight pass-through: a gate on a door facing anywhere else is unreachable from
    /// this route, so a room can express the affordance perfectly and still be no use here.
    /// </summary>
    public int roomsWithGateDoorFacingExit;

    public string password;

    /// <summary>
    /// True when the room's entrance door and its exit door have to sit on the same cell - which they do
    /// whenever the path has anywhere to go.
    ///
    /// Doors sit on a room's perimeter facing outwards and reach exactly one cell, so the door reaching the
    /// neighbour the path wants is on the cell the path entered: a Right door reaching the cell to the
    /// right is in that cell's own column, a Down door reaching the cell below is on its own row. The
    /// direction pair makes no difference to that - a turn puts the two doors on a corner cell, a
    /// pass-through on a cell that is two opposite edges at once.
    ///
    /// This is decisive for which rooms can help: a traversal path gates by sitting between the entrance
    /// and the exit, so when both doors are on one cell there is nowhere for it to sit, and the side check
    /// in FindPathExtensionCandidates rejects every such room however well its affordance matches. See
    /// <see cref="LargerRoomCouldStraddle"/> for the one way out.
    /// </summary>
    public bool EntersAndLeavesSameCell => exitsWanted.Count > 0;

    /// <summary>
    /// True when the two doors are on opposite edges, which pins the room to a single cell on that axis.
    ///
    /// An Up door is on the top row and a Down door on the bottom row, so a cell carrying both would have
    /// to be its room's top and bottom at once - which only a one-cell-tall room manages. A Left and a
    /// Right door pin the width the same way.
    ///
    /// A turn pins nothing: a bottom-right corner cell carries a Down door and a Right door with no
    /// contradiction at all, in a room of any size. 240 rooms in the catalogue do exactly that.
    /// </summary>
    public bool OppositeDoorsPinAnAxis =>
        exitsWanted.Count > 0 && exitsWanted.All(d => d == entranceFacing.Opposite());

    /// <summary>Empty cells running out from <see cref="cell"/> the way the path wants to leave.</summary>
    public int FreeRunTowards(Direction direction) =>
        direction == Direction.Left ? freeLeft
        : direction == Direction.Right ? freeRight
        : direction == Direction.Up ? freeUp
        : freeDown;

    /// <summary>
    /// Free cells beyond the wanted exit - the one way out of <see cref="EntersAndLeavesSameCell"/>.
    ///
    /// A room big enough to cover the neighbour the path is heading for leaves from a cell further along
    /// instead, so its two doors land on different cells and a traversal path can sit between them after
    /// all. Zero means nothing can be built that way and only a door will do, which is the difference
    /// between a shortfall a traversal-path room could answer and one it could not.
    /// </summary>
    public int LargerRoomCouldStraddle =>
        exitsWanted.Count == 0 ? 0 : exitsWanted.Max(FreeRunTowards);

    /// <summary>Above this a jump ceiling is not a real bound - float.MaxValue and the 66600 sentinel both land here.</summary>
    private const float NoCeiling = 1000f;

    /// <summary>Widest a room can be through this cell. 1 means the gap is one cell across.</summary>
    public int MaxWidth => freeLeft + freeRight + 1;

    /// <summary>Tallest a room can be through this cell.</summary>
    public int MaxHeight => freeUp + freeDown + 1;

    /// <summary>The axis a room's height is measured on, and so the one a vertical door pair pins.</summary>
    private static bool IsVertical(Direction direction) =>
        direction == Direction.Up || direction == Direction.Down;

    /// <summary>
    /// Widest and tallest a room could actually be here: the free space, except along an axis the path
    /// passes straight through.
    ///
    /// See <see cref="OppositeDoorsPinAnAxis"/> for why a straight pass-through has no room to grow along
    /// the axis it passes through, however much space is measured there - quoting the space instead is what
    /// let one shortfall ask for a room 2 tall that entered and left through a single cell.
    ///
    /// True only while rooms are rectangles. An L-shaped room could hold both doors on one cell and still
    /// be taller, and this goes when that arrives.
    /// </summary>
    public int UsableWidth => OppositeDoorsPinAnAxis && !IsVertical(entranceFacing) ? 1 : MaxWidth;

    /// <inheritdoc cref="UsableWidth"/>
    public int UsableHeight => OppositeDoorsPinAnAxis && IsVertical(entranceFacing) ? 1 : MaxHeight;

    /// <summary>
    /// How much of a cell's height the player's own body takes up, and so is not jumpable space. The player
    /// stands between two and three tiles tall in a <see cref="Constants.roomHeight"/>-tile cell.
    /// </summary>
    private const float PlayerHeadroom = 3f;

    /// <summary>
    /// The tallest jump any room fitting this space could ask for. A door has to be reachable from the floor
    /// beneath it with the player standing under it, so the demand has to fit inside the room's height less
    /// the player - which is why this is not simply the height.
    ///
    /// At one cell this comes out at 11, exactly the tallest jump authored on a door in a one-cell-tall room
    /// anywhere in the catalogue.
    /// </summary>
    public float MaxExpressibleJump => UsableHeight * Constants.roomHeight - PlayerHeadroom;

    /// <summary>
    /// The floor this gate puts on a door or traversal path, in whichever terms
    /// <see cref="TraversalLimitations.CanSatisfyRequirements"/> would compare it against: an underwater
    /// gate is measured by the water jump numbers and everything else by the dry ones.
    /// </summary>
    private float GateJumpFloor =>
        gate.requiredEnvironmentalResistance.HasFlag(EnvironmentalEffect.Underwater)
            ? gate.minWaterJumpHeight
            : gate.minEffectiveJumpHeight;

    /// <summary>
    /// True when nothing could ever be authored for this shortfall, because the jump the gate demands is
    /// taller than the space the room has to fit into. Worth separating rather than dropping: the failure is
    /// real and the count should stay honest, but ranking it beside rooms that could be built sends
    /// authoring effort somewhere it cannot go.
    ///
    /// Only the gate's floor matters. "jump 13.3-32.5" is satisfied by a door at 13.3, so a space is out of
    /// the running only when even that lower bound will not fit.
    /// </summary>
    public bool GateTooTallForSpace => needsGate && gate != null && GateJumpFloor > MaxExpressibleJump;

    /// <summary>Why the gate does not fit, with the two numbers that decide it.</summary>
    public string HeightVerdict() =>
        $"wants a jump of at least {GateJumpFloor:0.#}, but {UsableHeight} cell(s) of height can express " +
        $"at most {MaxExpressibleJump:0.#}" +
        (UsableHeight < MaxHeight
            ? $" - the space would allow {MaxHeight}, but both doors on one cell pin the room to one"
            : "");

    /// <summary>
    /// The gate in the terms rooms are authored in, rather than as a float dump. Rounded, because two
    /// demands a tenth of a jump-height apart want the same room.
    /// </summary>
    public string GateSummary()
    {
        if (!needsGate || gate == null) return "none";

        var parts = new List<string>();

        if (gate.requiredEnvironmentalResistance != EnvironmentalEffect.None)
        {
            parts.Add(gate.requiredEnvironmentalResistance.ToString());
        }

        if (gate.requiresShotIgnoresTerrain) parts.Add("shot-ignores-terrain");
        if (gate.requiresGroundedSmallGaps) parts.Add("grounded-small-gaps");
        if (gate.requiresPhaseThroughWalls) parts.Add("phase-through-walls");
        if (gate.minEffectiveJumpHeight > 0)
        {
            /*Ceilings come through as float.MaxValue or the 66600 sentinel, both meaning "no upper bound".
             * Printing them raw splits one authoring need across several rows, so they collapse to "+".*/
            var ceiling = gate.maxEffectiveJumpHeight >= NoCeiling
                ? "+"
                : $"-{gate.maxEffectiveJumpHeight:0.#}";
            parts.Add($"jump {gate.minEffectiveJumpHeight:0.#}{ceiling}");
        }

        if (gate.requiredDamageType != 0) parts.Add(gate.requiredDamageType.ToString());
        if (gate.requiresPhaseProof) parts.Add("phase-proof");

        return parts.Count == 0 ? "any" : string.Join(" + ", parts);
    }

    /// <summary>
    /// Whether the path is being asked to pass straight through vertically, straight through horizontally,
    /// or to turn.
    ///
    /// This is the cut that says whether to author a door or a traversal path: a one-tall room asked for a
    /// vertical pass-through cannot gate on a traversal path, because such a path splits the room left from
    /// right and a route going straight up never crosses it. Only a door can gate that.
    /// </summary>
    public string DoorPair()
    {
        if (exitsWanted.Count == 0) return "no exit on the path";

        bool Vertical(Direction d) => d == Direction.Up || d == Direction.Down;

        var entranceVertical = Vertical(entranceFacing);
        if (!exitsWanted.All(d => Vertical(d) == entranceVertical)) return "turn";

        return entranceVertical ? "vertical pass-through" : "horizontal pass-through";
    }

    /// <summary>
    /// What makes two failures the same authoring job: same environment, same space to fit into, same pair
    /// of doors, same gate. Grid positions and seeds are deliberately absent - they vary run to run while
    /// the room that would fix them does not.
    /// </summary>
    public string GroupKey()
    {
        var exits = string.Join("/", exitsWanted.OrderBy(d => (int)d));
        return $"{environment} | fits {Bucket(UsableWidth)}w x {Bucket(UsableHeight)}h | in {entranceFacing} out {exits} " +
               $"| fx {environmentalEffect} | gate {GateSummary()}";
    }

    /// <summary>Sizes past 4 stop mattering - nothing in the catalogue is that big, so the shape is not the constraint.</summary>
    private static string Bucket(int n) => n >= 4 ? "4+" : n.ToString();

    /// <summary>
    /// The size constraint as the group actually holds it, rather than one member's exact measurements.
    /// When both directions are open the shape was never the problem, and saying so keeps the reader from
    /// authoring to a number that did not matter.
    /// </summary>
    /// <param name="withSides">
    /// Name which side of the cell the space is on. Off by default because the sides are outside
    /// <see cref="GroupKey"/>, so one member's measurement does not necessarily describe its group - the
    /// report only turns this on for groups whose members all agree. Where the space is decides whether a
    /// larger room can be built at all, which is not recoverable from the totals: "3 wide" reads as room to
    /// grow either way when it can mean two cells to the left and none to the right.
    /// </param>
    public string SizeConstraint(bool withSides = false)
    {
        if (UsableWidth >= 4 && UsableHeight >= 4) return "unconstrained (4+ wide and 4+ tall available)";

        /*Each axis says one thing about itself - either that the door pair pinned it, or where its free
         * space sits. Never both: a pinned axis has no usable space to locate, and the two notes ran into
         * each other at the end of the line when they were appended there instead. Only one axis can ever
         * be pinned, since the pair that pins width is horizontal and the pair that pins height vertical.*/
        return $"at most {Bucket(UsableWidth)} wide{WidthNote(withSides)} " +
               $"x {Bucket(UsableHeight)} tall{HeightNote(withSides)}";
    }

    private string WidthNote(bool withSides) =>
        UsableWidth < MaxWidth ? " (both doors on one cell, so exactly 1)"
        : withSides ? Where(freeLeft, freeRight, "left", "right")
        : "";

    private string HeightNote(bool withSides) =>
        UsableHeight < MaxHeight ? " (both doors on one cell, so exactly 1)"
        : withSides ? Where(freeDown, freeUp, "below", "above")
        : "";

    /// <summary>Where one axis' free space sits, or nothing at all when there is none to place.</summary>
    private static string Where(int before, int after, string beforeWord, string afterWord)
    {
        if (before == 0 && after == 0) return "";
        if (after == 0) return $" (all of it {beforeWord})";
        if (before == 0) return $" (all of it {afterWord})";
        return $" ({before} {beforeWord}, {after} {afterWord})";
    }

    /// <summary>Whether two specs measure the same free space on every side, and so describe one geometry.</summary>
    public bool SameSidesAs(MissingRoomSpec other) =>
        freeLeft == other.freeLeft && freeRight == other.freeRight &&
        freeUp == other.freeUp && freeDown == other.freeDown;

    /// <summary>The wanted exits as the reader sees them, joined however the caller wants them joined.</summary>
    public string ExitsText(string separator) =>
        exitsWanted.Count > 0 ? string.Join(separator, exitsWanted) : "the exit";

    /// <summary>
    /// What can carry the gate here, and why. Reads on from the fact that the two doors sit on one cell,
    /// so the caller says that part.
    ///
    /// The door answer is always available and always correct. What the rest settles is whether it is the
    /// *only* answer, which is what decides whether a traversal-path room in the catalogue is any use here:
    /// it is the only answer exactly when there is no free space for a larger room to straddle the next
    /// cell with. The report words this its own way to fit its column, but reads the same
    /// <see cref="LargerRoomCouldStraddle"/> - keep the verdict there, not in either piece of prose.
    /// </summary>
    public string GateCarrier()
    {
        var exits = ExitsText("/");

        if (LargerRoomCouldStraddle == 0)
        {
            return $"the exit DOOR - no free space {exits} for a larger room to straddle the next cell " +
                   $"instead, so nothing gating on a traversal path can help here";
        }

        return $"the exit DOOR, unless a room {StraddleSize()} covers the next cell and leaves further " +
               $"{exits} - {LargerRoomCouldStraddle} free cell(s) that way, so a traversal path can still gate it";
    }

    /// <summary>How a room big enough to straddle the next cell has to grow, when the axis is unambiguous.</summary>
    private string StraddleSize()
    {
        if (exitsWanted.All(IsVertical)) return "2+ tall";
        if (exitsWanted.All(d => !IsVertical(d))) return "2+ wide";
        return "large enough";
    }

    /// <summary>The warning text, spelled out as an authoring brief.</summary>
    public string Describe(Int2D fromPos, Int2D toPos)
    {
        /*The golden log summary groups by first line only, so the environment, the job that wanted the path
         * and whether a gate was wanted go there - between them they decide which room to author and how
         * much it matters - and the measurements follow underneath.*/
        var text = new StringBuilder();
        text.AppendLine($"AddRoomsToPath for {Caller} from {fromPos} to {toPos} could not proceed past {cell} in " +
                        $"{environment} (gate required: {needsGate}) - no room in the catalogue fits there " +
                        "and does what the path needs:");
        text.AppendLine($"  environment      {environment} ({roomsSearched} general rooms searched)");
        text.AppendLine($"  must cover       {cell}");
        text.AppendLine($"  space available  {freeLeft} left, {freeRight} right, {freeUp} up, {freeDown} down " +
                        $"(so at most {MaxWidth} wide or {MaxHeight} tall through this cell)");
        text.AppendLine($"  entered facing   {entranceFacing}");
        text.AppendLine($"  must leave by    {(exitsWanted.Count > 0 ? string.Join(", ", exitsWanted) : "nothing - no neighbouring cell is on the path")}");
        text.AppendLine($"  environment fx   {environmentalEffect}");

        if (!needsGate)
        {
            text.Append("  carrying a gate  no - any room of the right shape and doors would have done");
            return text.ToString();
        }

        text.AppendLine("  carrying a gate  yes - on a traversal path crossed between those two doors, or on the exit door itself");
        //AppendLine writes \r\n on Windows, so both have to go or the fields come back split across lines
        text.AppendLine($"  gate demands     {gate.ToString().Replace("\r\n", " ").Replace("\n", " ").Trim()}");

        if (gate.requiresPhaseProof)
        {
            text.AppendLine("  phase proof      REQUIRED - the player can already phase through walls here, so a " +
                            "gate that is not phaseProof would be bypassed rather than gating anything");
        }

        if (EntersAndLeavesSameCell)
        {
            text.AppendLine("  door pair        both doors sit on one cell - the path enters and leaves through the same one");
            text.AppendLine($"  gate must be on  {GateCarrier()}");

            if (UsableWidth < MaxWidth || UsableHeight < MaxHeight)
            {
                text.AppendLine($"  room shape       {UsableWidth} wide x {UsableHeight} tall at most - both doors sit " +
                                "on one cell, which pins that axis to a single cell whatever the free space above says");
            }
        }

        text.Append($"  rooms expressing this gate, ignoring geometry: {roomsThatCouldExpressGate} " +
                    $"({roomsExpressingViaDoor} on a door, {roomsExpressingViaTraversalPath} on a traversal path)");
        return text.ToString();
    }
}
