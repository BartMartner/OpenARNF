using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Answers "would authoring these rooms actually help?" by putting them in the catalogue without authoring
/// them: a phantom room is a RoomInfo with a size and doors and no scene behind it. Generation only ever
/// reads the RoomInfo, so a sweep cannot tell the difference; a build very much could, which is why these
/// exist for the length of one sweep and are never written to Resources.
///
/// The demand report estimates what a new room would be worth by assuming it wins its share of the pool it
/// lands in. That ignores baseWeight, ignores that a restricted room cannot start a branch, and ignores
/// everything a room changes after it is placed. This settles those by measurement: run the same seeds
/// twice, once with the phantoms and once without, and compare what came out.
///
/// Read the result as aggregate only. Adding a room to a list changes every weighted draw that follows it,
/// so seed 1 does not produce "the same layout with one room swapped" - it produces a different layout.
/// Per-seed diffs mean nothing here; the repeat rate over a hundred of them means what it says.
///
/// Phantoms are calibrated to a typical authored room rather than to a permissive one - a 6-high jump to
/// cross, doors needing no jump and passing every damage type but Velocity, which is what 90% of the
/// catalogue does. A phantom with no requirements at all would be eligible in places a real room would not
/// and would flatter the result.
///
/// Rooms to try are read from PhantomRooms.txt next to this report, one per line, in the spelling the
/// demand report prints in its "room to author" column, so a row can be copied straight across:
///
///     BuriedCity 1x1 R1 D1 L1 x5
///     Cave 2x1 all exits
///     ForestSlums 1x2 U1 R1 D1        # trailing comment
///
/// In the editor:  MegaBeast > Layout Generation > Phantom Room Trial
/// </summary>
public static class PhantomRoomTrial
{
    private const string OutputFile = "PhantomRoomTrial.txt";

    /// <summary>The rooms to try, beside the report rather than in it - see <see cref="PhantomSpec"/>.</summary>
    public const string SpecFile = "PhantomRooms.txt";

    /// <summary>Marks a room as having no scene behind it, in logs and in the report.</summary>
    private const string Prefix = "PHANTOM";

    [MenuItem("MegaBeast/Layout Generation/Phantom Room Trial (100 layouts)")]
    public static void Run100() => Run(100);

    /// <summary>
    /// Ten times the sample for rarer effects. A phantom expected once every few runs moves the repeat rate
    /// by less than a hundred seeds can separate from noise.
    /// </summary>
    [MenuItem("MegaBeast/Layout Generation/Phantom Room Trial (1000 layouts)")]
    public static void Run1000() => Run(1000);

    /// <summary>A spec and the rooms built from it, which live only as long as the sweep does.</summary>
    private sealed class Phantom
    {
        public PhantomSpec spec;
        public readonly List<RoomInfo> rooms = new List<RoomInfo>();

        public string Label => spec.Label();
    }

    /// <summary>What one sweep measured, which is everything the two sweeps are compared on.</summary>
    private sealed class Sweep
    {
        public int layouts;
        public int rooms;
        public int repeats;
        public int missingRoomFailures;
        public readonly Dictionary<EnvironmentType, int> roomsByEnvironment = new Dictionary<EnvironmentType, int>();
        public readonly Dictionary<EnvironmentType, int> repeatsByEnvironment = new Dictionary<EnvironmentType, int>();
        public readonly Dictionary<EnvironmentType, HashSet<string>> distinctByEnvironment =
            new Dictionary<EnvironmentType, HashSet<string>>();
        public readonly Dictionary<string, int> phantomPlacements = new Dictionary<string, int>();

        /// <summary>
        /// Of those, the ones that arrived by ReplaceRooms rather than by being placed on a path. The two
        /// are different answers: placed means generation wanted the room where it was building, replaced
        /// means it only got in by standing in for a room already there. A room that can only arrive the
        /// second way - anything past MaxRequiredForPathExtension, for instance - reads as barely used
        /// unless the two are told apart.
        /// </summary>
        public readonly Dictionary<string, int> phantomReplacements = new Dictionary<string, int>();

        public float RepeatRate => rooms == 0 ? 0 : repeats * 100f / rooms;
    }

    /// <summary>Counts the shortfalls, so the trial can say whether the phantoms removed any.</summary>
    private sealed class FailureCounter : ILayoutObserver
    {
        public int failures;

        public void OnPathComputed(List<Int2D> path) { }
        public void OnPhase(string description) { }
        public void OnAttemptFailed(string reason, int attempt) { }
        public void OnRoomChosen(RoomDemandSpec spec) { }
        public void OnRoomUnavailable(MissingRoomSpec spec) => failures++;
    }

    public static void Run(int tests)
    {
        var phantoms = ReadSpec();
        if (phantoms == null) return;

        if (phantoms.Count == 0)
        {
            Debug.LogWarning($"[phantom] no rooms listed in {LayoutInfo.Describe(SpecFile)} - nothing to try.");
            return;
        }

        var watch = Stopwatch.StartNew();
        var baseline = Measure(tests, null, "baseline");
        if (baseline == null) return;

        var treatment = Measure(tests, phantoms, "with phantoms");
        if (treatment == null) return;

        var report = Compose(tests, phantoms, baseline, treatment, watch.ElapsedMilliseconds);
        LayoutInfo.Write(OutputFile, report);

        Debug.Log($"[phantom] {phantoms.Sum(p => p.spec.copies)} rooms tried over {tests} layouts: repeats " +
                  $"{baseline.RepeatRate:0.0}% -> {treatment.RepeatRate:0.0}% -> {LayoutInfo.Describe(OutputFile)}");
    }

    /// <summary>
    /// One sweep of the same seeds, with the phantoms in the catalogue or without them. Seeds are 1..N in
    /// both, which is what makes the two comparable at all - though only in aggregate, since the phantoms
    /// shift every weighted draw that follows them.
    /// </summary>
    private static Sweep Measure(int tests, List<Phantom> phantoms, string label)
    {
        var counter = new FailureCounter();
        var generator = new LayoutGenerator { observer = counter };
        generator.Initialize(null);

        if (phantoms != null)
        {
            foreach (var phantom in phantoms)
            {
                /*Appended rather than inserted. Order is load-bearing - generation draws by weighted index -
                 * so where these go decides which seeds change, and the end is the one place that leaves the
                 * existing catalogue's order to itself.*/
                generator.roomInfos[phantom.spec.environment].generalRoomInfos.AddRange(phantom.rooms);
            }
        }

        var sweep = new Sweep { layouts = tests };

        try
        {
            return RunSweep(tests, label, generator, counter, sweep);
        }
        finally
        {
            if (!Application.isBatchMode) EditorUtility.ClearProgressBar();
        }
    }

    /// <summary>
    /// The sweep itself, in its own method so the progress bar it puts up is cleared on every way out - including
    /// the cancel, which is the one that matters. A thousand layouts is two and a half minutes with the
    /// editor's main thread blocked solid; without a way to stop it, the only way out is killing the editor
    /// and losing whatever was unsaved.
    /// </summary>
    private static Sweep RunSweep(int tests, string label, LayoutGenerator generator, FailureCounter counter,
        Sweep sweep)
    {
        for (var seed = 1; seed <= tests; seed++)
        {
            //every tenth, because drawing it is not free and a thousand of them is its own delay
            if (!Application.isBatchMode && seed % 10 == 1 && EditorUtility.DisplayCancelableProgressBar(
                    "Phantom Room Trial", $"{label}: layout {seed} of {tests}", (seed - 1) / (float)tests))
            {
                Debug.LogWarning($"[phantom] cancelled during the {label} sweep; no report written.");
                return null;
            }

            var previousEnabled = Debug.unityLogger.logEnabled;
            Debug.unityLogger.logEnabled = false;
            RoomLayout layout;

            try
            {
                layout = generator.GenerateStandardLayout(seed);
            }
            catch (Exception)
            {
                continue;
            }
            finally
            {
                Debug.unityLogger.logEnabled = previousEnabled;
            }

            var seen = new HashSet<string>();

            foreach (var room in layout.roomAbstracts)
            {
                var info = room.assignedRoomInfo;
                var environment = info.environmentType;
                var name = info.sceneName;

                sweep.rooms++;
                sweep.roomsByEnvironment.TryGetValue(environment, out var roomCount);
                sweep.roomsByEnvironment[environment] = roomCount + 1;

                if (!sweep.distinctByEnvironment.TryGetValue(environment, out var distinct))
                {
                    distinct = new HashSet<string>();
                    sweep.distinctByEnvironment[environment] = distinct;
                }

                distinct.Add(name);

                if (!seen.Add(name))
                {
                    sweep.repeats++;
                    sweep.repeatsByEnvironment.TryGetValue(environment, out var repeatCount);
                    sweep.repeatsByEnvironment[environment] = repeatCount + 1;
                }

                if (!name.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                sweep.phantomPlacements.TryGetValue(name, out var placed);
                sweep.phantomPlacements[name] = placed + 1;

                /*ReplaceRooms swaps assignedRoomInfo on the abstract it is replacing and marks it, so a
                 * phantom sitting on a marked abstract got in that way rather than by being placed.*/
                if (!room.wasReplaced) continue;
                sweep.phantomReplacements.TryGetValue(name, out var replaced);
                sweep.phantomReplacements[name] = replaced + 1;
            }
        }

        sweep.missingRoomFailures = counter.failures;
        return sweep;
    }

    /// <summary>
    /// A room with no scene behind it, built to the shape asked for and calibrated to a typical authored
    /// room: a 6-high jump to cross, doors needing none and passing everything but Velocity. Those are the
    /// values 90% of the catalogue carries - see the class comment for why not simply a permissive room.
    ///
    /// traversalLimitations must not be null. ReplaceRooms reads it without checking, and a null there
    /// takes down the sweep somewhere far from here.
    /// </summary>
    private static RoomInfo BuildRoom(PhantomSpec spec, string name)
    {
        var environment = spec.environment;
        var configuration = spec.Configuration();
        var path = spec.PathLimitations();
        var room = new RoomInfo
        {
            sceneName = name,
            environmentType = environment,
            size = configuration.size,
            roomType = RoomType.None,
            baseWeight = 1f,
            traversalLimitations = new TraversalLimitations
            {
                supportedDamageTypes = DamageType.Generic,
                requiredJumpHeight = 6f,
            },
        };

        foreach (var side in RoomConfiguration.sides)
        {
            foreach (var cell in configuration.DoorsAlong(side))
            {
                room.possibleExits.Add(new ExitLimitations
                {
                    direction = side,
                    localGridPosition = DoorPosition(side, configuration.size, cell),
                    toExit = new TraversalLimitations
                    {
                        supportedDamageTypes = ~DamageType.Velocity,
                        requiredJumpHeight = 0f,
                    },
                });
            }
        }

        /*Required exits mark doors the room already offers rather than adding new ones - every one of the
         * catalogue's 138 does the same. Matching is by position and direction, so these are separate
         * objects naming the same doors, which is how the authored json expresses it too.*/
        foreach (var (side, cell) in spec.RequiredDoors())
        {
            room.requiredExits.Add(new ExitLimitations
            {
                direction = side,
                localGridPosition = DoorPosition(side, configuration.size, cell),
                toExit = new TraversalLimitations
                {
                    supportedDamageTypes = ~DamageType.Velocity,
                    requiredJumpHeight = 0f,
                },
            });
        }

        if (path != null) AddTraversalPath(room, configuration.size, path);

        return room;
    }

    /// <summary>
    /// Splits the room in two with an obstacle between the halves, the way an authored traversal path
    /// does: along the wider axis, so a 2x1 is cut left from right and a 1x2 bottom from top.
    ///
    /// Reciprocal, because 111 of the catalogue's 121 authored paths are - the ability is spent crossing
    /// either way rather than one. A 1x1 is refused before it reaches here: one cell cannot be split, and
    /// no 1x1 in the catalogue has a path.
    /// </summary>
    private static void AddTraversalPath(RoomInfo room, Int2D size, TraversalLimitations limitations)
    {
        TraversalPathPoint from, to;

        if (size.x > 1)
        {
            var cut = size.x / 2;
            from = Region(0, 0, cut - 1, size.y - 1);
            to = Region(cut, 0, size.x - 1, size.y - 1);
        }
        else
        {
            var cut = size.y / 2;
            from = Region(0, 0, size.x - 1, cut - 1);
            to = Region(0, cut, size.x - 1, size.y - 1);
        }

        room.traversalPaths.Add(new TraversalPath
        {
            from = from,
            to = to,
            limitations = limitations,
            reciprocal = true,
        });
    }

    private static TraversalPathPoint Region(int minX, int minY, int maxX, int maxY) =>
        new TraversalPathPoint
        {
            minGridPosition = new Int2D(minX, minY),
            maxGridPosition = new Int2D(maxX, maxY),
        };

    /// <summary>
    /// The local cell a door sits on, from its index along its side. Local (0,0) is the bottom left, so
    /// row 0 is the bottom row and the top side is the last row. The index comes from the spec.
    /// </summary>
    private static Int2D DoorPosition(Direction side, Int2D size, int index)
    {
        switch (side)
        {
            case Direction.Up: return new Int2D(Math.Min(index, size.x - 1), size.y - 1);
            case Direction.Down: return new Int2D(Math.Min(index, size.x - 1), 0);
            case Direction.Left: return new Int2D(0, Math.Min(index, size.y - 1));
            default: return new Int2D(size.x - 1, Math.Min(index, size.y - 1));
        }
    }

    /// <summary>Reads the spec file, writing a template first if there is not one. Null means stop.</summary>
    private static List<Phantom> ReadSpec()
    {
        var specPath = LayoutInfo.PathTo(SpecFile);

        if (!File.Exists(specPath))
        {
            LayoutInfo.Write(SpecFile, Template());
            Debug.LogWarning($"[phantom] wrote a template to {LayoutInfo.Describe(SpecFile)} - list the rooms to try there, " +
                             "or open MegaBeast > Layout Generation > Phantom Rooms, then run this again.");
            return null;
        }

        var phantoms = new List<Phantom>();
        var line = 0;

        foreach (var raw in File.ReadAllLines(specPath))
        {
            line++;
            var text = StripComment(raw);
            if (text.Length == 0) continue;

            if (!PhantomSpec.TryParse(text, out var spec))
            {
                Debug.LogError($"[phantom] {LayoutInfo.Describe(SpecFile)} line {line} could not be read: \"{raw.Trim()}\"");
                return null;
            }

            if (spec.RequiredDoors().Count() > PhantomSpec.MaxRequiredForPathExtension)
            {
                Debug.LogWarning($"[phantom] {spec.Label()} has more than " +
                                 $"{PhantomSpec.MaxRequiredForPathExtension} required doors, so " +
                                 "FindPathExtensionCandidates refuses it and ReplaceRooms is the only way " +
                                 "in - read its count against the replaced column rather than as demand.");
            }

            phantoms.Add(Build(spec));
        }

        return phantoms;
    }

    /// <summary>Everything on a line before a #, trimmed. Blank when the line was only a comment.</summary>
    public static string StripComment(string raw)
    {
        var text = raw;
        var comment = text.IndexOf('#');
        if (comment >= 0) text = text.Substring(0, comment);
        return text.Trim();
    }

    /// <summary>
    /// The RoomInfos one spec stands for. Copies are separate rooms with separate names rather than one
    /// room weighted higher: the generator penalises a room each time it is used, so five copies and one
    /// room used five times are not the same experiment.
    /// </summary>
    private static Phantom Build(PhantomSpec spec)
    {
        var phantom = new Phantom { spec = spec };
        var configuration = spec.Configuration();
        var pathLabel = spec.PathLabel();

        for (var copy = 0; copy < spec.copies; copy++)
        {
            var name = $"{Prefix}_{spec.environment}_{configuration.SizeLabel()}_" +
                       $"{spec.DoorLabel().Replace(" ", "")}" +
                       (pathLabel.Length > 0 ? $"_{pathLabel.Replace(":", "")}" : "") +
                       $"_{copy + 1:00}";
            phantom.rooms.Add(BuildRoom(spec, name));
        }

        return phantom;
    }

    private static string Template()
    {
        var text = new StringBuilder();
        text.AppendLine("# Rooms to try without authoring them, one per line, read by MegaBeast > Layout");
        text.AppendLine("# Generation > Phantom Room Trial. Nothing here is a real room - there is no scene");
        text.AppendLine("# behind any of it, and none of it is ever written to Resources.");
        text.AppendLine("#");
        text.AppendLine("# Format:  <Environment> <WxH> <doors> [xCopies]");
        text.AppendLine("# Doors is either \"all exits\" or a count per side, spelled the way the demand");
        text.AppendLine("# report prints them, so a row of its authoring queue can be copied straight here.");
        text.AppendLine("#");
        text.AppendLine("#   BuriedCity 1x1 R1 D1 L1 x5");
        text.AppendLine("#   Cave 2x1 all exits");
        text.AppendLine("#   ForestSlums 1x2 U1 R1 D1 x3");
        return text.ToString();
    }

    private static string Compose(int tests, IReadOnlyCollection<Phantom> phantoms, Sweep baseline,
        Sweep treatment, long ms)
    {
        var text = new StringBuilder();
        var added = phantoms.Sum(p => p.spec.copies);

        text.AppendLine("What changed when these rooms were added to the catalogue without being authored.");
        text.AppendLine("Generated by MegaBeast > Layout Generation > Phantom Room Trial.");
        text.AppendLine();
        text.AppendLine($"{added} phantom rooms, {tests} layouts each way, {ms}ms:");

        foreach (var phantom in phantoms) text.AppendLine($"  {phantom.Label}");

        text.AppendLine();
        text.AppendLine("Aggregate only. Adding a room shifts every weighted draw after it, so the same seed");
        text.AppendLine("does not produce the same layout with one room swapped - it produces a different");
        text.AppendLine("layout. Nothing here is safe to read one seed at a time.");
        text.AppendLine();

        text.AppendLine("--- what changed ---");
        text.AppendLine("                            before     after    change");
        Row(text, "rooms per run", baseline.rooms / (float)tests, treatment.rooms / (float)tests);
        Row(text, "rooms repeated in a run", baseline.RepeatRate, treatment.RepeatRate, "%");
        Row(text, "unavailable-room failures", baseline.missingRoomFailures / (float)tests,
            treatment.missingRoomFailures / (float)tests);
        text.AppendLine();

        /*Environments nobody added a room to are the control. They should not move at all, and they do -
         * the phantoms shift every draw after them, so an untouched environment gets a different but
         * equally valid set of rooms. Whatever they swing by is the noise floor for the whole table, and
         * without it a change smaller than that reads as a result.*/
        var touched = phantoms.Select(p => p.spec.environment).ToHashSet();
        var noise = 0f;

        text.AppendLine("--- repeats by environment ---");
        text.AppendLine("  environment       before     after    change   distinct rooms seen");

        foreach (var environment in Enum.GetValues(typeof(EnvironmentType)).Cast<EnvironmentType>())
        {
            if (!baseline.roomsByEnvironment.TryGetValue(environment, out var before) || before == 0) continue;

            treatment.roomsByEnvironment.TryGetValue(environment, out var after);
            baseline.repeatsByEnvironment.TryGetValue(environment, out var beforeRepeats);
            treatment.repeatsByEnvironment.TryGetValue(environment, out var afterRepeats);

            var beforeRate = beforeRepeats * 100f / before;
            var afterRate = after == 0 ? 0 : afterRepeats * 100f / after;

            baseline.distinctByEnvironment.TryGetValue(environment, out var beforeDistinct);
            treatment.distinctByEnvironment.TryGetValue(environment, out var afterDistinct);

            var change = afterRate - beforeRate;
            if (!touched.Contains(environment)) noise = Math.Max(noise, Math.Abs(change));

            text.AppendLine($"  {environment,-15}  {beforeRate,7:0.0}%  {afterRate,7:0.0}%  " +
                            $"{change,+8:+0.0;-0.0;0.0}%   " +
                            $"{beforeDistinct?.Count ?? 0} -> {afterDistinct?.Count ?? 0}" +
                            (touched.Contains(environment) ? "   <- phantoms added here" : ""));
        }

        text.AppendLine();
        text.AppendLine($"  The environments with no phantoms added moved by up to {noise:0.0}% anyway, which");
        text.AppendLine("  is this sweep's noise floor: they got no new rooms, only a different shuffle of the");
        text.AppendLine("  ones they had. A change smaller than that is not a result yet - run more layouts.");
        text.AppendLine();
        text.AppendLine("--- were the phantoms used? ---");
        text.AppendLine("Compare each against the per-run figure the demand report predicted for it. They");
        text.AppendLine("should be close; where they are not, the demand report's assumption that a new room");
        text.AppendLine("wins an even share of its pool is what broke, and this number is the true one.");
        text.AppendLine();
        text.AppendLine("\"replaced\" is how many of those arrived by ReplaceRooms standing this room in for one");
        text.AppendLine("already placed, rather than by generation putting it on a path. A room whose count is");
        text.AppendLine("mostly replacements is not being chosen where layouts are built - it is filling in.");
        text.AppendLine();
        text.AppendLine("  per run  replaced  room");

        foreach (var phantom in phantoms)
        {
            var placed = phantom.rooms.Sum(room =>
                treatment.phantomPlacements.TryGetValue(room.sceneName, out var count) ? count : 0);
            var replaced = phantom.rooms.Sum(room =>
                treatment.phantomReplacements.TryGetValue(room.sceneName, out var count) ? count : 0);

            text.AppendLine($"  {placed / (float)tests,7:0.00}  {Percent(replaced, placed),8}  {phantom.Label}" +
                            (phantom.spec.copies > 1 ? $"  ({placed / (float)tests / phantom.spec.copies:0.00} each)" : ""));
        }

        return text.ToString();
    }

    private static string Percent(int part, int whole) => whole == 0 ? "-" : $"{part * 100f / whole:0}%";

    private static void Row(StringBuilder text, string label, float before, float after, string unit = "")
    {
        text.AppendLine($"  {label,-25}  {before,7:0.0}{unit,-1}  {after,7:0.0}{unit,-1}  " +
                        $"{after - before,+8:+0.0;-0.0;0.0}{unit}");
    }
}
