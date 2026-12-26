using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using UnityEditor;
using Debug = UnityEngine.Debug;

/// <summary>
/// Runs a batch of generations and ranks the rooms the catalogue could not supply, so authoring effort can
/// go where it removes the most failures rather than where the last bug happened to land.
///
/// A single failure is a story about one seed's geometry; the same failure across forty seeds is a room
/// that should exist. Grouping is <see cref="MissingRoomSpec.GroupKey"/> - environment, the space to fit
/// into, the pair of doors, and the gate - with grid positions and seeds deliberately left out.
///
/// Shortfalls wanting a jump taller than their space allows are held apart - see
/// <see cref="MissingRoomSpec.GateTooTallForSpace"/>. They are still counted and still listed, at the end,
/// but they are kept out of every tally above: no amount of authoring answers them, so leaving them in the
/// ranking would put the biggest numbers on the work that cannot be done.
///
/// In the editor:  MegaBeast > Layout Generation > Report Missing Rooms
/// </summary>
public static class MissingRoomReport
{
    private const string OutputFile = "MissingRoomReport.txt";

    /// <summary>How many example passwords to keep per group. Enough to reproduce, not enough to bury the row.</summary>
    private const int ExamplesPerGroup = 3;

    [MenuItem("MegaBeast/Layout Generation/Report Missing Rooms")]
    public static void Generate() => Run(LayoutGoldenDigest.Seeds);

    /// <summary>
    /// A wider sweep than the golden seeds, for when a rare shortfall needs enough samples to rank. Slower
    /// in proportion - generation runs somewhere around 50ms a seed.
    /// </summary>
    [MenuItem("MegaBeast/Layout Generation/Report Missing Rooms (1000 seeds)")]
    public static void GenerateWide() => Run(Enumerable.Range(1, 1000).ToArray());

    private sealed class Group
    {
        public MissingRoomSpec exemplar;
        public int count;

        /// <summary>
        /// True while every member measures the same free space on every side, which is what makes the
        /// exemplar's sides safe to print. They are deliberately outside
        /// <see cref="MissingRoomSpec.GroupKey"/> - the same room answers a shortfall whichever side the
        /// slack was on - so a group can hold members that disagree, and naming one member's sides for all
        /// of them would be a measurement the reader cannot act on.
        /// </summary>
        public bool sidesAgree = true;
        public readonly HashSet<string> passwords = new HashSet<string>();
        public readonly HashSet<EnvironmentType> environments = new HashSet<EnvironmentType>();

        /// <summary>
        /// Which jobs wanted this room, and how often each. Deliberately outside
        /// <see cref="MissingRoomSpec.GroupKey"/>: one room answers the shortfall whoever asked for it, so
        /// splitting the group by caller would inflate the ranking with duplicate authoring work.
        /// </summary>
        public readonly Dictionary<string, int> callers = new Dictionary<string, int>();
    }

    /// <summary>Collects every unavailable-room report the generator makes, and nothing else.</summary>
    private sealed class TallyObserver : ILayoutObserver
    {
        public readonly List<MissingRoomSpec> specs = new List<MissingRoomSpec>();

        public void OnPathComputed(List<Int2D> path) { }
        public void OnPhase(string description) { }
        public void OnAttemptFailed(string reason, int attempt) { }
        public void OnRoomUnavailable(MissingRoomSpec spec) => specs.Add(spec);
        public void OnRoomChosen(RoomDemandSpec spec) { }
    }

    public static void Run(int[] seeds)
    {
        var watch = Stopwatch.StartNew();
        var observer = new TallyObserver();
        var generated = 0;
        var threw = 0;

        foreach (var seed in seeds)
        {
            var generator = new LayoutGenerator { observer = observer };

            /*Generation is noisy by design and a lot of what it logs is recoverable. Silencing it keeps the
             * console usable across a thousand runs; the specs come back through the observer regardless.*/
            var previousHandler = Debug.unityLogger.logHandler;
            var previousEnabled = Debug.unityLogger.logEnabled;
            Debug.unityLogger.logEnabled = false;

            try
            {
                generator.GenerateStandardLayout(seed);
                generated++;
            }
            catch (Exception e)
            {
                threw++;
                Debug.unityLogger.logHandler = previousHandler;
                Debug.unityLogger.logEnabled = previousEnabled;
                Debug.LogWarning($"[missing-rooms] seed {seed} threw {e.GetType().Name}: {e.Message}");
                continue;
            }
            finally
            {
                Debug.unityLogger.logHandler = previousHandler;
                Debug.unityLogger.logEnabled = previousEnabled;
            }
        }

        /*Split before grouping rather than after, so no group can hold both kinds and the tallies and the
         * ranking are drawn from exactly the same set.*/
        var buildable = observer.specs.Where(s => !s.GateTooTallForSpace).ToList();
        var outOfReach = observer.specs.Where(s => s.GateTooTallForSpace).ToList();

        var buildableGroups = GroupBySpec(buildable);
        var outOfReachGroups = GroupBySpec(outOfReach);

        var report = Compose(seeds.Length, generated, threw, buildable, outOfReach, buildableGroups,
            outOfReachGroups, watch.ElapsedMilliseconds);
        LayoutInfo.Write(OutputFile, report);

        Debug.Log($"[missing-rooms] {observer.specs.Count} failures over {generated} layouts in " +
                  $"{buildableGroups.Count} authorable shortfalls " +
                  $"(plus {outOfReachGroups.Count} out of reach) -> {LayoutInfo.Describe(OutputFile)}");
    }

    private static Dictionary<string, Group> GroupBySpec(IEnumerable<MissingRoomSpec> specs)
    {
        var groups = new Dictionary<string, Group>();

        foreach (var spec in specs)
        {
            if (!groups.TryGetValue(spec.GroupKey(), out var group))
            {
                group = new Group { exemplar = spec };
                groups[spec.GroupKey()] = group;
            }

            group.count++;
            if (!spec.SameSidesAs(group.exemplar)) group.sidesAgree = false;
            group.environments.Add(spec.environment);
            group.callers.TryGetValue(spec.Caller, out var seen);
            group.callers[spec.Caller] = seen + 1;
            if (!string.IsNullOrEmpty(spec.password)) group.passwords.Add(spec.password);
        }

        return groups;
    }

    private static string Compose(int requested, int generated, int threw, List<MissingRoomSpec> buildable,
        List<MissingRoomSpec> outOfReach, Dictionary<string, Group> buildableGroups,
        Dictionary<string, Group> outOfReachGroups, long ms)
    {
        var total = buildable.Count + outOfReach.Count;
        var distinct = buildableGroups.Count + outOfReachGroups.Count;

        var text = new StringBuilder();
        text.AppendLine("Rooms the catalogue could not supply, ranked by how often generation wanted one.");
        text.AppendLine("Generated by MegaBeast > Layout Generation > Report Missing Rooms. Not an assertion -");
        text.AppendLine("this is an authoring to-do list, ordered by what would remove the most failures.");
        text.AppendLine();
        text.AppendLine($"{generated} layouts generated ({requested} requested, {threw} threw) in {ms}ms.");
        text.AppendLine($"{total} unavailable-room failures, falling into {distinct} distinct shortfalls.");
        text.AppendLine();

        if (outOfReach.Count > 0)
        {
            text.AppendLine($"{outOfReach.Count} of those failures ({outOfReachGroups.Count} shortfalls) want a jump taller than the space");
            text.AppendLine("the room has to fit into, so nothing could be authored for them at any price. They are");
            text.AppendLine("listed at the end of this file. Everything between here and there counts only the");
            text.AppendLine($"{buildable.Count} failures ({buildableGroups.Count} shortfalls) that authoring could actually answer.");
            text.AppendLine();
        }

        var gated = buildable.Count(s => s.needsGate);
        text.AppendLine($"of those failures, {gated} wanted a room carrying a gate and {buildable.Count - gated} did not.");
        text.AppendLine();

        /*What the shortfall is costing the run, which the geometry never says: a path to a minor item that
         * cannot be built loses an item, the same failure in ConnectSegments loses the whole layout.*/
        text.AppendLine("--- by what wanted the path ---");
        foreach (var byCaller in buildable.GroupBy(s => s.Caller).OrderByDescending(g => g.Count()))
        {
            text.AppendLine($"  {byCaller.Count(),5}  {byCaller.Key}");
        }

        text.AppendLine();
        text.AppendLine("--- by environment ---");
        foreach (var byEnv in buildable.GroupBy(s => s.environment).OrderByDescending(g => g.Count()))
        {
            text.AppendLine($"  {byEnv.Key,-15} {byEnv.Count(),5}");
        }

        /*Shape and door pair first: across a wide sweep these separate far more cleanly than the gate does,
         * and between them they say what kind of room to sit down and build.*/
        text.AppendLine();
        text.AppendLine("--- by space available ---");
        foreach (var bySize in buildable.GroupBy(s => s.SizeConstraint()).OrderByDescending(g => g.Count()))
        {
            text.AppendLine($"  {bySize.Count(),5}  {bySize.Key}");
        }

        text.AppendLine();
        text.AppendLine("--- by door pair ---");
        foreach (var byDoors in buildable.GroupBy(s => s.DoorPair()).OrderByDescending(g => g.Count()))
        {
            text.AppendLine($"  {byDoors.Count(),5}  {byDoors.Key}");
        }

        /*The cut that says whether a traversal-path room could ever have helped. A straight pass-through
         * gates on a door or not at all, so counting these separates "author a shape" from "author a door".*/
        var gatedSpecs = buildable.Where(s => s.needsGate).ToList();
        var straightThrough = gatedSpecs.Count(s => s.EntersAndLeavesSameCell);
        var noDoorFacingExit = gatedSpecs.Count(s => s.EntersAndLeavesSameCell && s.roomsWithGateDoorFacingExit == 0);

        text.AppendLine();
        text.AppendLine("--- how the gate could be carried ---");
        text.AppendLine($"  {straightThrough,5}  enter and leave the same cell, so ONLY a door facing the way out can gate them");
        text.AppendLine($"  {noDoorFacingExit,5}  ...and of those, the environment has no room at all with a gate-capable door");
        text.AppendLine("         facing that way. Traversal-path rooms cannot substitute: a traversal path gates by");
        text.AppendLine("         sitting between the two doors, and there is no between when both are on one cell.");
        text.AppendLine("         These are the clearest authoring wins in the whole report.");
        text.AppendLine($"  {gatedSpecs.Count - straightThrough,5}  turn or offset, where a traversal path could gate them");

        text.AppendLine();
        text.AppendLine("--- by gate ---");
        foreach (var byGate in buildable.GroupBy(s => s.GateSummary()).OrderByDescending(g => g.Count()))
        {
            text.AppendLine($"  {byGate.Count(),5}  {byGate.Key}");
        }

        text.AppendLine();
        text.AppendLine("--- distinct shortfalls, most wanted first ---");
        text.AppendLine();

        var rank = 0;
        foreach (var group in buildableGroups.Values.OrderByDescending(g => g.count))
        {
            AppendGroup(text, ++rank, group);
        }

        if (buildableGroups.Count == 0)
        {
            text.AppendLine(outOfReachGroups.Count == 0
                ? "  none - every path found a room it could use."
                : "  none that could be authored - every shortfall is out of reach.");
        }

        if (outOfReachGroups.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("--- out of reach: the gate wants a taller jump than the space can hold ---");
            text.AppendLine();
            text.AppendLine($"A cell is {Constants.roomHeight:0.#} tiles tall and the player takes up about three of them, so the");
            text.AppendLine("tallest jump a room can ask for is its height less that - 11 for a one-cell-tall room. These");
            text.AppendLine("shortfalls want more than their space allows, so there is no room to author: the answer, if");
            text.AppendLine("there is one, is for generation to stop asking rather than for the catalogue to supply.");
            text.AppendLine("They are ranked the same way and counted in the totals at the top of this file, but they");
            text.AppendLine("are excluded from every tally above.");
            text.AppendLine();
            text.AppendLine("  wanted by:");
            foreach (var byCaller in outOfReach.GroupBy(s => s.Caller).OrderByDescending(g => g.Count()))
            {
                text.AppendLine($"  {byCaller.Count(),5}  {byCaller.Key}");
            }

            text.AppendLine();

            rank = 0;
            foreach (var group in outOfReachGroups.Values.OrderByDescending(g => g.count))
            {
                AppendGroup(text, ++rank, group);
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// The jobs that wanted this room, busiest first. Counts are only worth printing once there is more
    /// than one job in the group - otherwise they just restate the "wanted N time(s)" on the line above.
    /// </summary>
    private static string DescribeCallers(Group group)
    {
        var ordered = group.callers.OrderByDescending(c => c.Value).ThenBy(c => c.Key).ToList();
        if (ordered.Count == 0) return "unknown";
        if (ordered.Count == 1) return ordered[0].Key;

        return string.Join(", ", ordered.Select(c => $"{c.Key} ({c.Value})"));
    }

    /// <summary>
    /// One shortfall, written the same way in both sections so the two can be read against each other.
    /// </summary>
    private static void AppendGroup(StringBuilder text, int rank, Group group)
    {
        var e = group.exemplar;
        text.AppendLine($"{rank,3}. wanted {group.count} time(s)");
        text.AppendLine($"     wanted by     {DescribeCallers(group)}");
        text.AppendLine($"     environment   {e.environment}");
        text.AppendLine($"     room size     {e.SizeConstraint(group.sidesAgree)}");
        text.AppendLine($"     entered from  a door facing {e.entranceFacing}");
        text.AppendLine($"     leaving by    {(e.exitsWanted.Count > 0 ? string.Join(" or ", e.exitsWanted) : "nothing on the path")} ({e.DoorPair()})");
        text.AppendLine($"     environment fx {e.environmentalEffect}");
        text.AppendLine($"     gate          {e.GateSummary()}");

        if (e.GateTooTallForSpace)
        {
            /*The ordinary diagnosis below would end up saying this gate has to be authored, which is the one
             * thing that cannot happen here - a room tall enough to hold it does not fit in the space.*/
            text.AppendLine($"     out of reach  {e.HeightVerdict()}");
        }
        else if (e.needsGate)
        {
            /*Three different jobs hide behind one failure: author the affordance at all, author it on a
             * door because a traversal path physically cannot gate this route, or author this shape.*/
            var exits = e.ExitsText("/");

            if (e.roomsThatCouldExpressGate == 0)
            {
                text.AppendLine($"     diagnosis     nothing in {e.environment} can express this gate at all - it has to be authored");
            }
            else if (e.EntersAndLeavesSameCell)
            {
                /*The two doors always land on one cell, turn or pass-through alike, so a door facing the
                 * way the path leaves always answers this. Saying which of the two reasons disqualified
                 * the rest is the difference between "author a room" and "add a door to a room that
                 * already exists".*/
                text.AppendLine($"     diagnosis     enters and leaves the same cell, so a door facing {exits} gates this directly.");
                text.AppendLine($"                   {e.environment} has {e.roomsWithGateDoorFacingExit} room(s) with such a door.");
                text.AppendLine($"                   Of the {e.roomsThatCouldExpressGate} that express this gate at all: " +
                                $"{e.roomsExpressingViaTraversalPath} gate on a traversal");
                text.AppendLine($"                   path and {e.roomsExpressingViaDoor} on a door (of which " +
                                $"{e.roomsWithGateDoorFacingExit} face {exits}).");

                /*Whether the door is the ONLY answer - see MissingRoomSpec.GateCarrier, which says the
                 * same thing in the log's wording off the same LargerRoomCouldStraddle.*/
                if (e.LargerRoomCouldStraddle == 0)
                {
                    text.AppendLine($"                   No free space {exits}, so no larger room can straddle the next cell " +
                                    "instead: the");
                    text.AppendLine($"                   {e.roomsExpressingViaTraversalPath} traversal-path room(s) cannot help here " +
                                    "however well their affordance matches.");
                }
                else
                {
                    text.AppendLine($"                   {e.LargerRoomCouldStraddle} free cell(s) {exits} though, so a room covering " +
                                    "the next cell and leaving");
                    text.AppendLine("                   further on could gate on a traversal path instead.");
                }
            }
            else
            {
                text.AppendLine($"     diagnosis     {e.roomsThatCouldExpressGate} room(s) in {e.environment} express this gate " +
                                $"({e.roomsExpressingViaDoor} on a door, {e.roomsExpressingViaTraversalPath} on a");
                text.AppendLine($"                   traversal path; {e.roomsWithGateDoorFacingExit} have a gate door facing {exits}), " +
                                "but none fit this shape and door pair");
            }
        }

        if (group.passwords.Count > 0)
        {
            text.AppendLine($"     seen in       {string.Join(", ", group.passwords.Take(ExamplesPerGroup))}" +
                            (group.passwords.Count > ExamplesPerGroup ? $" (+{group.passwords.Count - ExamplesPerGroup} more)" : ""));
        }

        text.AppendLine();
    }
}
