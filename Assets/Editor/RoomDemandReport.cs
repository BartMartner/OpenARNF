using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using UnityEditor;
using Debug = UnityEngine.Debug;

/// <summary>
/// What generation asked the catalogue for, keyed the same way <see cref="RoomConfigurationCensus"/> keys
/// what the catalogue supplies - so the two read against each other and the answer falls out: a shape
/// wanted often and supplied only by all-exit rooms is the next room worth authoring.
///
/// The question behind it is "what could I author for greater variety", which neither existing report
/// answers. The room count report measures rooms as they came out, so it says a room repeats without
/// saying what job it was doing. The missing room report only sees picks where supply hit zero, so a
/// demand served by exactly one room looks the same as one served by two hundred.
///
/// Demand is recorded at the pick, in <see cref="RoomDemandSpec"/>, but the doors a room needed are read
/// after the layout finishes: only the entrance is connected when the pick happens, and branches and
/// shortcuts add doors later. What a room ended up using is the cheapest room that would have served.
///
/// Two things this cannot see, both deliberate:
/// - An unused door is not waste. It is what lets a later branch or shortcut reach that room, so a room
///   that used two of its four doors was not necessarily over-authored. What the numbers below support is
///   "a restricted room would have been eligible here", not "the all-exit room was wasted".
/// - Authoring a restricted room also changes what happens after it is placed, since it cannot start a
///   branch. Only running the sweep again with the room in the catalogue settles that.
///
/// Seeds are 1..N so two runs of the same size diff cleanly. Achievements are all unlocked.
///
/// In the editor:  MegaBeast > Layout Generation > Room Demand Report
/// </summary>
public static class RoomDemandReport
{
    private const string OutputFile = "RoomDemandReport.txt";

    /// <summary>Rows past this stop being an authoring queue and start being a data dump.</summary>
    private const int RowsPerTable = 30;

    /// <summary>
    /// Rows per environment in the authoring queue. Short on purpose: the point of splitting by
    /// environment is to be read one environment at a time, and ten is more than a sitting's authoring.
    /// </summary>
    private const int CandidatesPerEnvironment = 10;

    [MenuItem("MegaBeast/Layout Generation/Room Demand Report (100 layouts)")]
    public static void Run100() => Run(100);

    [MenuItem("MegaBeast/Layout Generation/Room Demand Report (1000 layouts)")]
    public static void Run1000() => Run(1000);

    /// <summary>Collects the picks made while one layout generates, and is emptied between layouts.</summary>
    private sealed class DemandObserver : ILayoutObserver
    {
        public readonly List<RoomDemandSpec> specs = new List<RoomDemandSpec>();

        public void OnPathComputed(List<Int2D> path) { }
        public void OnPhase(string description) { }
        public void OnAttemptFailed(string reason, int attempt) { }
        public void OnRoomUnavailable(MissingRoomSpec spec) { }
        public void OnRoomChosen(RoomDemandSpec spec) => specs.Add(spec);
    }

    /// <summary>
    /// One shape wanted, and everything the sweep learned about wanting it. Keyed by environment, size and
    /// the doors that got used - the brief a room would be authored against.
    /// </summary>
    private sealed class Demand
    {
        public EnvironmentType environment;
        public RoomConfiguration used;
        public int count;
        public int gated;
        public int poolSampled;
        public int poolTotal;
        public readonly HashSet<string> rooms = new HashSet<string>();

        /// <summary>
        /// What one more eligible room would have taken off this row: at each placement it would have been
        /// one of pool+1 rooms in the running, so it wins about 1/(pool+1) of them. Summed per placement
        /// rather than computed from the average, because the pool varies a lot across a row and the
        /// average would flatter the shallow picks that matter most.
        ///
        /// First-order only. The pick is weighted by baseWeight rather than uniform, and a room authored
        /// here also becomes eligible for rows it is not the exact shape of - both of which this ignores.
        /// </summary>
        public float marginalShare;

        public float AveragePool => poolSampled == 0 ? 0 : poolTotal / (float)poolSampled;
    }

    public static void Run(int tests)
    {
        var watch = Stopwatch.StartNew();
        var observer = new DemandObserver();
        var generator = new LayoutGenerator { observer = observer };
        generator.Initialize(null);

        var demands = new Dictionary<string, Demand>();
        var channelCounts = new Dictionary<RoomDemandSpec.Channel, int>();
        var generated = 0;
        var threw = 0;
        var placements = 0;
        var roomsPlaced = 0;
        var placementsByEnvironment = new Dictionary<EnvironmentType, int>();
        var doorsUsed = new Dictionary<int, int>();

        for (var seed = 1; seed <= tests; seed++)
        {
            observer.specs.Clear();

            /*Generation is noisy by design and most of what it logs is recoverable. Silencing it keeps the
             * console usable across a thousand runs; the specs come back through the observer regardless.*/
            var previousEnabled = Debug.unityLogger.logEnabled;
            Debug.unityLogger.logEnabled = false;

            try
            {
                //counted so the report can say what share of a layout it actually speaks for
                roomsPlaced += generator.GenerateStandardLayout(seed).roomAbstracts.Count;
                generated++;
            }
            catch (Exception e)
            {
                threw++;
                Debug.unityLogger.logEnabled = previousEnabled;
                Debug.LogWarning($"[room-demand] seed {seed} threw {e.GetType().Name}: {e.Message}");
                continue;
            }
            finally
            {
                Debug.unityLogger.logEnabled = previousEnabled;
            }

            /*Folded here, while the layout the specs point into is still alive - see RoomDemandSpec. Held
             * to the end of the sweep instead, a thousand layouts would be held with them.*/
            foreach (var spec in observer.specs)
            {
                placements++;
                channelCounts.TryGetValue(spec.channel, out var seen);
                channelCounts[spec.channel] = seen + 1;

                var used = spec.Used();
                var doors = RoomConfiguration.sides.Sum(s => used.DoorsOn(s));
                doorsUsed.TryGetValue(doors, out var atCount);
                doorsUsed[doors] = atCount + 1;

                if (spec.channel != RoomDemandSpec.Channel.PathExtension) continue;

                placementsByEnvironment.TryGetValue(spec.environment, out var placed);
                placementsByEnvironment[spec.environment] = placed + 1;

                var key = $"{spec.environment}|{used}";
                if (!demands.TryGetValue(key, out var demand))
                {
                    demand = new Demand { environment = spec.environment, used = used };
                    demands[key] = demand;
                }

                demand.count++;
                if (spec.needsGate) demand.gated++;
                demand.rooms.Add(spec.room.assignedRoomInfo.sceneName);

                if (!spec.CandidatesMeasured) continue;
                demand.poolSampled++;
                demand.poolTotal += spec.candidates;
                demand.marginalShare += 1f / (spec.candidates + 1);
            }
        }

        var catalogue = RoomCatalog.Load(null);
        var report = Compose(tests, generated, threw, placements, roomsPlaced, channelCounts, doorsUsed,
            demands, placementsByEnvironment, catalogue, watch.ElapsedMilliseconds);

        LayoutInfo.Write(OutputFile, report);

        Debug.Log($"[room-demand] {placements} placements over {generated} layouts, " +
                  $"{demands.Count} distinct shapes wanted -> {LayoutInfo.Describe(OutputFile)}");
    }

    /// <summary>
    /// Rooms in an environment that could serve a demand: same size, and a door on every cell the
    /// placement used one on. Positions are compared, not just counts - a door a row away from the one
    /// wanted reaches a different room.
    /// </summary>
    private static List<RoomInfo> Serving(IReadOnlyDictionary<EnvironmentType, RoomLists> catalogue,
        EnvironmentType environment, RoomConfiguration used)
    {
        if (!catalogue.TryGetValue(environment, out var lists)) return new List<RoomInfo>();

        return lists.generalRoomInfos.Where(info => RoomConfiguration.Of(info).Covers(used)).ToList();
    }

    private static string Compose(int requested, int generated, int threw, int placements, int roomsPlaced,
        IReadOnlyDictionary<RoomDemandSpec.Channel, int> channelCounts, Dictionary<int, int> doorsUsed,
        Dictionary<string, Demand> demands, IReadOnlyDictionary<EnvironmentType, int> placementsByEnvironment,
        Dictionary<EnvironmentType, RoomLists> catalogue, long ms)
    {
        var text = new StringBuilder();

        channelCounts.TryGetValue(RoomDemandSpec.Channel.PathExtension, out var pathPicks);
        channelCounts.TryGetValue(RoomDemandSpec.Channel.BranchRoom, out var branchPicks);

        text.AppendLine("What generation asked the catalogue for, by size and doors. Generated by");
        text.AppendLine("MegaBeast > Layout Generation > Room Demand Report. Read against the configuration");
        text.AppendLine("census, which counts the same shapes on the supply side.");
        text.AppendLine();
        text.AppendLine($"{generated} layouts generated ({requested} requested, {threw} threw) in {ms}ms,");
        text.AppendLine($"holding {roomsPlaced} rooms between them.");
        text.AppendLine();
        text.AppendLine($"{placements} of those ({Percent(placements, roomsPlaced)}) were chosen from the general pool by the two rules");
        text.AppendLine("below, and are the only ones this report speaks for. The rest are item, boss, save,");
        text.AppendLine("shop, starting and transition rooms - chosen by type from their own pools, where the");
        text.AppendLine("shape is not what decides the pick - plus whatever the shortcut and replacement");
        text.AppendLine("passes placed afterwards.");
        text.AppendLine();

        text.AppendLine("--- which rule the pick ran under ---");
        text.AppendLine($"  {pathPicks,7}  ({Percent(pathPicks, placements),4}) carrying a path forward - needs an entrance door and an");
        text.AppendLine("                  exit door and nothing else, so a restricted room is fully eligible");
        text.AppendLine($"  {branchPicks,7}  ({Percent(branchPicks, placements),4}) starting a branch - SuitableBranchingRoom demands every door");
        text.AppendLine("                  its size allows, so no restricted room can ever serve these");
        text.AppendLine();
        text.AppendLine("That second number is the ceiling on this whole line of work. Restricted rooms can");
        text.AppendLine("answer the first channel and never the second; moving that share is a change to");
        text.AppendLine("SuitableBranchingRoom, not to the catalogue.");
        text.AppendLine();

        text.AppendLine("--- doors actually used, across every placement ---");
        foreach (var pair in doorsUsed.OrderBy(p => p.Key))
        {
            text.AppendLine($"  {pair.Key} door(s) {pair.Value,8}  ({Percent(pair.Value, placements)})");
        }

        text.AppendLine();

        var rows = demands.Values
            .Select(demand =>
            {
                var serving = Serving(catalogue, demand.environment, demand.used);
                var restricted = serving.Count(info => !RoomConfiguration.Of(info).IsAllExit);
                return new { demand, serving = serving.Count, restricted };
            })
            .ToList();

        var allExitOnly = rows.Where(r => r.restricted == 0).ToList();
        var servedByAllExit = allExitOnly.Sum(r => r.demand.count);

        text.AppendLine("--- the shapes with no restricted room to serve them ---");
        text.AppendLine($"{servedByAllExit} path placements ({Percent(servedByAllExit, pathPicks)} of that channel) wanted a shape that only");
        text.AppendLine("all-exit rooms supply. Each row is a room that could be authored to the doors named");
        text.AppendLine("and no others, and the demand it would be eligible for from the day it lands.");
        text.AppendLine();
        AppendTable(text, allExitOnly.OrderByDescending(r => r.demand.count)
            .Select(r => (r.demand, r.serving, r.restricted)), requested);

        text.AppendLine("--- every shape wanted, by how often ---");
        AppendTable(text, rows.OrderByDescending(r => r.demand.count)
            .Select(r => (r.demand, r.serving, r.restricted)), requested);

        AppendCandidates(text, demands.Values, placementsByEnvironment, catalogue, requested);

        text.AppendLine("--- the same demand, ignoring which environment wanted it ---");
        text.AppendLine("A shape wanted everywhere is worth authoring once per environment; one wanted in a");
        text.AppendLine("single environment is a smaller job with a smaller payoff.");
        text.AppendLine();
        text.AppendLine("    demand  shape                 environments wanting it");

        var byShape = rows
            .GroupBy(r => r.demand.used.ToString())
            .OrderByDescending(g => g.Sum(r => r.demand.count))
            .Take(RowsPerTable);

        foreach (var group in byShape)
        {
            var spread = group.OrderByDescending(r => r.demand.count)
                .Select(r => $"{r.demand.environment} {r.demand.count / (float)requested:0.0}" +
                             (r.restricted == 0 ? "*" : ""));
            text.AppendLine($"  {group.Sum(r => r.demand.count) / (float)requested,8:0.0}  " +
                            $"{group.Key,-20}  {string.Join(", ", spread)}");
        }

        text.AppendLine();
        text.AppendLine("  * no restricted room in that environment serves this shape today.");

        return text.ToString();
    }

    /// <summary>
    /// What one new room would be worth, which is the question the tables above only circle: they rank
    /// what generation wants, and wanting something the catalogue already answers forty ways is not a
    /// reason to author a forty-first.
    ///
    /// Each row is a room that could be authored, and how often it would show up in a run. Two versions of
    /// it are priced: one built to exactly the doors that got used, and an all-exit room of the same size
    /// in the same environment. The all-exit room is worth more - it is eligible for every shape of its
    /// size rather than one - and the gap between the two columns is what that extra authoring buys.
    /// </summary>
    /// <summary>
    /// What one new room would be worth, per environment: the question the ranked tables only circle,
    /// since they rank what generation wants and wanting something the catalogue already answers forty
    /// ways is not a reason to author a forty-first.
    ///
    /// Split by environment because ranked together it says the same thing every time - that Glitch and
    /// BeastGuts have the fewest rooms - and buries every other environment under them. That ranking is
    /// also not the one to author by: environments are not worth the same per room. Glitch is optional and
    /// BeastGuts is the last area reached, so a room in either is seen by fewer players than a Surface
    /// room, and no weighting for that is applied here. Pick the environment first, on what players
    /// actually see; read the rows to pick the room.
    ///
    /// Each row prices two versions of the same room: one built to exactly the doors that got used, and an
    /// all-exit room of the same size. The all-exit one is worth more - it is eligible for every shape of
    /// its size rather than one - and the gap between the columns is what the extra authoring buys.
    /// </summary>
    private static void AppendCandidates(StringBuilder text, IEnumerable<Demand> demands,
        IReadOnlyDictionary<EnvironmentType, int> placementsByEnvironment,
        IReadOnlyDictionary<EnvironmentType, RoomLists> catalogue, int layouts)
    {
        var rows = new List<(EnvironmentType env, RoomConfiguration doors, float value, float allExit,
            int serving, bool exists)>();

        foreach (var group in demands.GroupBy(d => new { d.environment, d.used.size }))
        {
            /*What an all-exit room of this size would be eligible for: every shape of its size, since a
             * room with every door serves every demand that fits inside it.*/
            var allExitValue = group.Sum(d => d.marginalShare);

            foreach (var candidate in group.Select(d => d.used).Distinct())
            {
                //rows this candidate could take: every door those placements used, this room has
                var value = group.Where(d => candidate.Covers(d.used)).Sum(d => d.marginalShare);

                var serving = Serving(catalogue, group.Key.environment, candidate);
                /*Exactly these doors, not merely enough of them: the question is whether authoring this
                 * room adds a shape or another copy of one.*/
                var exists = serving.Any(info => RoomConfiguration.Of(info).ToString() == candidate.ToString());
                rows.Add((group.Key.environment, candidate, value, allExitValue, serving.Count, exists));
            }
        }

        text.AppendLine("--- what one new room would be worth, by environment ---");
        text.AppendLine("Expected appearances per run for a room authored to the doors named, against an");
        text.AppendLine("all-exit room of the same size. Ranked within each environment, never across them:");
        text.AppendLine("how much a run of a given environment is worth authoring for is your call, not a");
        text.AppendLine("number this report has. Glitch is optional and BeastGuts is reached last, so their");
        text.AppendLine("rooms reach fewer players than their pool depth alone suggests.");
        text.AppendLine();

        foreach (var environment in Enum.GetValues(typeof(EnvironmentType)).Cast<EnvironmentType>())
        {
            var forEnvironment = rows.Where(r => r.env == environment).ToList();
            if (forEnvironment.Count == 0) continue;

            placementsByEnvironment.TryGetValue(environment, out var placed);
            var authored = catalogue.TryGetValue(environment, out var lists) ? lists.generalRoomInfos.Count : 0;
            var perRun = placed / (float)layouts;

            text.AppendLine($"  {environment}");
            /*The draw is what sets every number below it: an environment that puts most of its catalogue on
             * screen every run repeats whatever it is authored, and one more room there is worth more than
             * one more room anywhere deeper.*/
            /*Path rooms, not every room: branch rooms and the special pools are placed by other rules and
             * are outside what this section prices. It reads lower than the room count report's total for
             * the same environment, and should.*/
            text.AppendLine($"    {perRun:0.0} path rooms a run drawn from {authored} authored" +
                            $" ({(authored == 0 ? 0 : perRun / authored * 100):0}% of the environment, every run)");
            text.AppendLine("    per run  vs all-exit  room to author        serving  exists");

            foreach (var row in forEnvironment.OrderByDescending(r => r.value).Take(CandidatesPerEnvironment))
            {
                var ratio = row.allExit <= 0 ? "-" : $"{row.value / row.allExit * 100:0}%";
                text.AppendLine(
                    $"    {row.value / layouts,7:0.00}  {ratio,11}  {row.doors,-20}  " +
                    $"{row.serving,7}  {(row.exists ? "yes" : "NO"),6}");
            }

            text.AppendLine();
        }

        text.AppendLine("  per run     times this room would be placed per run, once authored");
        text.AppendLine("  vs all-exit that as a share of what an all-exit room of the same size would get,");
        text.AppendLine("              which is the cheaper room's value as a fraction of the dearer one");
        text.AppendLine("  serving     rooms that already take this work, all-exit ones included");
        text.AppendLine("  exists      whether a room with exactly these doors exists there today");
        text.AppendLine();
    }

    private static void AppendTable(StringBuilder text,
        IEnumerable<(Demand demand, int serving, int restricted)> rows, int layouts)
    {
        text.AppendLine("  per run  environment      shape                 serving  restricted  pool  rooms  gated");

        foreach (var (demand, serving, restricted) in rows.Take(RowsPerTable))
        {
            var pool = demand.poolSampled == 0 ? "-" : $"{demand.AveragePool:0}";
            text.AppendLine(
                $"  {demand.count / (float)layouts,7:0.0}  {demand.environment,-15}  {demand.used,-20}  " +
                $"{serving,7}  {restricted,10}  {pool,4}  {demand.rooms.Count,5}  {Percent(demand.gated, demand.count),5}");
        }

        text.AppendLine();
        text.AppendLine("  serving    rooms in that environment that could take the placement");
        text.AppendLine("  restricted of those, how many are not all-exit rooms");
        text.AppendLine("  pool       rooms the generator actually had to choose between, averaged");
        text.AppendLine("  rooms      distinct rooms that took the placement across the sweep");
        text.AppendLine("  gated      share of these placements that had to carry a gate");
        text.AppendLine();
    }

    private static string Percent(int part, int whole) => whole == 0 ? "0%" : $"{part * 100f / whole:0}%";
}
