using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Builds the golden digest used by <see cref="LayoutGeneratorGoldenTests"/>, and owns baseline
/// regeneration.
///
/// Regeneration deliberately lives here rather than in the test fixture: an [Explicit] test still runs when
/// the fixture is selected as a whole (which is what "-testFilter LayoutGeneratorGoldenTests" does), so a
/// regenerate-as-a-test would silently rewrite the baseline on every full run and the comparison could never
/// fail. As a menu item / -executeMethod entry point it can only fire when someone actually asks for it.
///
/// In the editor:  MegaBeast > Layout Generation > Regenerate Golden Baseline
/// </summary>
public static class LayoutGoldenDigest
{
    /// <summary>Normal-mode seeds. Generation runs ~50ms per seed, so this is cheap to widen.</summary>
    public static readonly int[] Seeds =
    {
        1, 2, 3, 7, 11, 42, 99, 128, 1337, 20250827,
        //appended, so the original ten keep their place in the report and stay diffable
        5, 13, 17, 23, 64, 77, 101, 256, 512, 999,
        4242, 8675309, 31337, 60001, 123456, 777777, 2024, 90210, 31415, 271828,
        /*Widened because 30 cases could not resolve the changes being measured against it: a refactor that
         * only reordered the random stream moved one warning count by more than half its value, which is the
         * same size as the effects being chased. Wider sampling is what tells a fix from a lucky roll.*/
        6, 8, 9, 10, 12, 14, 15, 16, 18, 19,
        20, 21, 22, 24, 25, 26, 27, 28, 29, 30,
        31, 32, 33, 34, 35, 36, 37, 38, 39, 40,
        41, 43, 44, 45, 46, 47, 48, 49, 50, 51,
        1111, 2222, 3333, 5555, 6666, 7777, 8888, 9999, 12345, 54321,
        101010, 202020, 303030, 505050, 606060, 808080, 909090, 1000003, 2000003, 3000017,
        424242, 133337, 271829, 314159, 161803, 141421, 173205, 223606, 264575, 282842,
    };

    /// <summary>
    /// Passwords covering the other game modes. A password carries the mode, seed, achievements and item
    /// order together, so it is both the reproducible unit and the form bugs get reported in.
    ///
    /// Modes reach the generator by different entry points and produce structurally different layouts, so
    /// each gets a digest shaped to what it actually populates - see <see cref="DigestForMode"/>.
    /// </summary>
    public static readonly string[] Passwords =
    {
        "BIWFNIHFMTG1111111111111",
        "MB4P93Z2552R5FBU8VGHIDXW",
        "EB4P93Z1892S22J4QOT1G111",
        "AC8Z1M417P5213ZO1U91G111",
        "A6Y2WRY1892OQ9SZ4U91G111",
        "ASZVTRC185CZKMIDQU91G111",
        "A18WXJ617O758HEQSU91G111",
        "AYQKK7O14LR8PY3J1U91G111",
        "AG1AV2B1857M6367FU91G111",
        "AK543TC186KPBZWCMU91G111",
        "A9HF1UD17P3SJ3SFEU91G111",
        "AAUBMTW14N11JX675U91G111",
        /*Minted by generating a layout for a mode/seed/achievement-subset and reading back layout.password,
         * then checked to round-trip through KeyToParameters. These carry partial achievement sets, which
         * the ModeSeeds cases below cannot - those run with everything unlocked.*/
        "A111A3N14MJ618KON1111111",
        "A111J7M17SUC4IUWGA612111",
        "A111SA114OUR5NKO11412111",
        "A11229X17SNWGR5UPFR11111",
        "A112BCE17RWDDGIBTDH15111",
        "A112KEU14KDFQXELI2U11111",
        "41117D214KTSQSV3I1H1A111",
        "411187S17P3IV3SMJ1111111",
        "R11194917P4AEDDYN1T11111",
        "R11197514LRK2FHYR1311111",
        "E111BVI14KP3NNJ9L3312111",
    };

    /// <summary>
    /// Modes with no password to hand, run with every achievement unlocked. Pattern0-7 allow Normal,
    /// Spooky, MirrorWorld and TrueCoOp; Exterminator and MegaMap have their own patterns; the two Boss
    /// Rush modes have their own entry points entirely.
    ///
    /// TrueCoOp is deliberately absent: the mode is unfinished and not in the game, so digesting it spends
    /// runtime and baseline churn on layouts no player can reach.
    /// </summary>
    public static readonly (GameMode mode, int seed)[] ModeSeeds =
    {
        (GameMode.Spooky, 1), (GameMode.Spooky, 42),
        (GameMode.MirrorWorld, 1), (GameMode.MirrorWorld, 42),
        (GameMode.Exterminator, 1), (GameMode.Exterminator, 42),
        (GameMode.MegaMap, 1), (GameMode.MegaMap, 42),
        (GameMode.BossRush, 1), (GameMode.BossRush, 42),
        (GameMode.ClassicBossRush, 1), (GameMode.ClassicBossRush, 42),
        //appended for the same sampling reason as the seeds above
        (GameMode.Spooky, 7), (GameMode.Spooky, 99), (GameMode.Spooky, 256),
        (GameMode.MirrorWorld, 7), (GameMode.MirrorWorld, 99), (GameMode.MirrorWorld, 256),
        (GameMode.Exterminator, 7), (GameMode.Exterminator, 99), (GameMode.Exterminator, 256),
        (GameMode.MegaMap, 7), (GameMode.MegaMap, 99),
        (GameMode.BossRush, 7), (GameMode.BossRush, 99),
        (GameMode.ClassicBossRush, 7), (GameMode.ClassicBossRush, 99),
    };

    private static string TestsDirectory => Path.Combine(Application.dataPath, "Editor", "Tests");
    public static string BaselinePath => Path.Combine(TestsDirectory, "LayoutGoldenBaseline.txt");

    /// <summary>
    /// Not part of the baseline comparison - a ranked list of the recoverable Debug.LogError/LogWarning
    /// messages generation emitted, written out as a standing to-do for the generator's rough edges.
    /// </summary>
    private static string LogSummaryPath => Path.Combine(TestsDirectory, "LayoutGoldenLogSummary.txt");

    /// <summary>Every case the report covers.</summary>
    public static int CaseCount => Seeds.Length + Passwords.Length + ModeSeeds.Length;

    /// <summary>
    /// Removes the baseline, which disarms the seed comparison: the test still generates every case and
    /// fails on a crash or an empty layout, it just stops asserting the layouts are unchanged. For periods
    /// of deliberate generation changes, when churning seeds is the point.
    /// </summary>
    [MenuItem("MegaBeast/Layout Generation/Clear Golden Baseline")]
    public static void ClearBaseline()
    {
        if (File.Exists(BaselinePath))
        {
            File.Delete(BaselinePath);
            Debug.Log($"Cleared {BaselinePath}. Seed comparison is now disarmed; the golden test still " +
                      "runs every case as a smoke test. Regenerate to re-arm it.");
            AssetDatabase.Refresh();
        }
        else
        {
            Debug.Log("No golden baseline to clear; seed comparison is already disarmed.");
        }
    }

    [MenuItem("MegaBeast/Layout Generation/Regenerate Golden Baseline")]
    public static void Regenerate()
    {
        var report = BuildReport();
        Directory.CreateDirectory(TestsDirectory);
        File.WriteAllText(BaselinePath, report);
        Debug.Log($"Wrote baseline for {CaseCount} cases to {BaselinePath}");
        AssetDatabase.Refresh();
    }

    public static string BuildReport()
    {
        var generator = new LayoutGenerator();
        var report = new StringBuilder();
        var overall = new LogTally();

        foreach (var seed in Seeds)
        {
            var watch = Stopwatch.StartNew();
            var tally = new LogTally();
            RoomLayout layout;

            // Generation logs a lot of recoverable errors - a pathfind that gets retried, a segment that gets
            // rebuilt. Unity's Test Runner fails a test on any unexpected LogError, and LogAssert.Expect is
            // useless here because the messages carry coordinates and are far too numerous to enumerate.
            // Swapping the log handler stops them reaching the framework at all, and lets us count them.
            using (new LogInterceptor(tally))
            {
                try
                {
                    layout = generator.GenerateStandardLayout(seed);
                }
                catch (Exception e)
                {
                    throw new Exception(
                        $"Generation threw on seed {seed} after {watch.ElapsedMilliseconds}ms: " +
                        $"{e.GetType().Name}: {e.Message}", e);
                }
            }

            if (layout == null)
            {
                throw new Exception($"Generation returned null for seed {seed}.");
            }

            if (layout.roomAbstracts == null || layout.roomAbstracts.Count == 0)
            {
                throw new Exception(
                    $"Generation produced no rooms for seed {seed} (password '{layout.password}'). " +
                    "The generator most likely bailed out rather than completing.");
            }

            overall.Absorb(tally);

            Debug.Log($"[golden] seed {seed}: {layout.roomAbstracts.Count} rooms, " +
                      $"{tally.Errors} recoverable errors, {tally.Warnings} warnings, " +
                      $"{watch.ElapsedMilliseconds}ms");

            report.Append(Digest(layout, tally));
        }

        foreach (var password in Passwords)
        {
            var watch = Stopwatch.StartNew();
            var tally = new LogTally();
            var parameters = SeedHelper.KeyToParameters(password);
            RoomLayout layout;

            using (new LogInterceptor(tally))
            {
                try
                {
                    layout = GenerateForPassword(generator, parameters);
                }
                catch (Exception e)
                {
                    throw new Exception(
                        $"Generation threw on password {password} ({parameters.gameMode}) after " +
                        $"{watch.ElapsedMilliseconds}ms: {e.GetType().Name}: {e.Message}", e);
                }
            }

            if (layout?.roomAbstracts == null || layout.roomAbstracts.Count == 0)
            {
                throw new Exception($"Generation produced no rooms for password {password} " +
                                    $"({parameters.gameMode}).");
            }

            overall.Absorb(tally);

            Debug.Log($"[golden] {password} ({parameters.gameMode}): {layout.roomAbstracts.Count} rooms, " +
                      $"{tally.Errors} recoverable errors, {tally.Warnings} warnings, " +
                      $"{watch.ElapsedMilliseconds}ms");

            report.Append(DigestForMode(parameters.gameMode, layout, tally));
        }

        foreach (var (mode, seed) in ModeSeeds)
        {
            var watch = Stopwatch.StartNew();
            var tally = new LogTally();
            RoomLayout layout;

            using (new LogInterceptor(tally))
            {
                try
                {
                    layout = GenerateForPassword(generator,
                        new SeedParameters { gameMode = mode, seed = seed, achievements = null });
                }
                catch (Exception e)
                {
                    throw new Exception(
                        $"Generation threw on {mode} seed {seed} after {watch.ElapsedMilliseconds}ms: " +
                        $"{e.GetType().Name}: {e.Message}", e);
                }
            }

            if (layout?.roomAbstracts == null || layout.roomAbstracts.Count == 0)
            {
                throw new Exception($"Generation produced no rooms for {mode} seed {seed}.");
            }

            overall.Absorb(tally);

            Debug.Log($"[golden] {mode} seed {seed}: {layout.roomAbstracts.Count} rooms, " +
                      $"{tally.Errors} recoverable errors, {tally.Warnings} warnings, " +
                      $"{watch.ElapsedMilliseconds}ms");

            report.Append(DigestForMode(mode, layout, tally));
        }

        WriteLogSummary(overall);
        return report.ToString();
    }

    /// <summary>
    /// Drives the generator the way LayoutDebug does for each mode: Boss Rush variants have their own entry
    /// points, everything else goes through PopulateLayout with the password's item order.
    /// </summary>
    private static RoomLayout GenerateForPassword(LayoutGenerator generator, SeedParameters parameters)
    {
        var layout = new RoomLayout { gameMode = parameters.gameMode };

        switch (parameters.gameMode)
        {
            case GameMode.BossRush:
                generator.BossRush(parameters.seed, layout, parameters.achievements).RunToCompletion();
                break;
            case GameMode.ClassicBossRush:
                generator.ClassicBossRush(parameters.seed, layout, parameters.achievements).RunToCompletion();
                break;
            default:
                generator.PopulateLayout(parameters.seed, layout, parameters.achievements,
                    parameters.traversalItems, null, null, 1).RunToCompletion();
                break;
        }

        return layout;
    }

    private static string DigestForMode(GameMode gameMode, RoomLayout layout, LogTally tally)
    {
        switch (gameMode)
        {
            case GameMode.BossRush:
            case GameMode.ClassicBossRush:
                return DigestBossRush(layout, tally);
            default:
                return Digest(layout, tally);
        }
    }

    /// <summary>
    /// Boss Rush layouts have no item order, no shops and no minor items, so the standard digest would be
    /// mostly empty fields. What matters instead is which bosses were drawn and how the run is laid out
    /// around them.
    /// </summary>
    private static string DigestBossRush(RoomLayout layout, LogTally tally)
    {
        var startRoom = layout.roomAbstracts.FirstOrDefault(r => r.isStartingRoom);

        var sb = new StringBuilder();
        sb.AppendLine($"=== seed {layout.seed} ({layout.gameMode}) ===");
        sb.AppendLine($"password         {layout.password}");
        sb.AppendLine($"rooms            {layout.roomAbstracts.Count}");
        sb.AppendLine($"startRoom        {SceneNameOf(startRoom)}");
        sb.AppendLine($"envOrder         {Join(layout.environmentOrder)}");
        sb.AppendLine($"bosses           {Join(layout.bossesAdded)}");
        sb.AppendLine($"bossRooms        {Join(RoomsOfType(layout, RoomType.BossRoom))}");
        sb.AppendLine($"shrines          {Join(RoomsOfType(layout, RoomType.Shrine))}");
        sb.AppendLine($"teleporters      {Join(RoomsOfType(layout, RoomType.Teleporter))}");
        sb.AppendLine($"otherSpecial     {Join(RoomsOfType(layout, RoomType.OtherSpecial))}");
        sb.AppendLine($"travPathRooms    {TraversalPathRoomCount(layout)}");
        sb.AppendLine($"orphanExits      {OrphanExitCount(layout)}");
        sb.AppendLine($"recoverableErrs  {tally.Errors}");
        sb.AppendLine($"warnings         {tally.Warnings}");
        sb.AppendLine($"roomsHash        {RoomsHash(layout)}");
        sb.AppendLine();
        return sb.ToString();
    }

    /// <summary>Scene names of every room of a type, in grid order so the list is placement-stable.</summary>
    private static List<string> RoomsOfType(RoomLayout layout, RoomType roomType) =>
        layout.roomAbstracts
            .Where(r => r.assignedRoomInfo != null && r.assignedRoomInfo.roomType == roomType)
            .OrderBy(r => r.gridPosition.x)
            .ThenBy(r => r.gridPosition.y)
            .Select(r => r.assignedRoomInfo.sceneName)
            .ToList();

    private static string SceneNameOf(RoomAbstract room) =>
        room?.assignedRoomInfo != null ? room.assignedRoomInfo.sceneName : "<none>";

    /// <summary>
    /// A stable, human-readable reduction of a layout: the headline scalars, the item order, and a hash over
    /// every room. Rooms are sorted by grid position so the digest does not depend on insertion order, and
    /// the per-room fields are the ones a placement or pathing change would perturb.
    /// </summary>
    private static string Digest(RoomLayout layout, LogTally tally)
    {
        var sb = new StringBuilder();
        //Normal runs keep the bare header they have always had, so their section stays byte-comparable.
        sb.AppendLine(layout.gameMode == GameMode.Normal
            ? $"=== seed {layout.seed} ==="
            : $"=== seed {layout.seed} ({layout.gameMode}) ===");
        sb.AppendLine($"password         {layout.password}");
        sb.AppendLine($"patternID        {layout.patternID}");
        sb.AppendLine($"hasGlitchWorld   {layout.hasGlitchWorld}");
        sb.AppendLine($"startingPosition {layout.startingPosition}");
        sb.AppendLine($"rooms            {layout.roomAbstracts.Count}");
        sb.AppendLine($"pathInfos        {layout.pathInfos.Count}");
        sb.AppendLine($"itemOrder        {Join(layout.itemOrder)}");
        sb.AppendLine($"bosses           {Join(layout.bossesAdded)}");
        sb.AppendLine($"nonTraversal     {Join(layout.allNonTraversalItemsAdded)}");
        sb.AppendLine($"minorItems       {Join(layout.minorItemsAdded)}");
        sb.AppendLine($"shopItems        {Join(layout.shopItemsAdded)}");
        sb.AppendLine($"bonusItems       {Join(layout.bonusItemsAdded)}");
        sb.AppendLine($"envOrder         {Join(layout.environmentOrder)}");
        // Deterministic for a given seed, so it locks too - and gives the generator's rough edges a number
        // that should go down over time rather than silently drifting up.
        sb.AppendLine($"travPathRooms    {TraversalPathRoomCount(layout)}");
        sb.AppendLine($"orphanExits      {OrphanExitCount(layout)}");
        sb.AppendLine($"recoverableErrs  {tally.Errors}");
        sb.AppendLine($"warnings         {tally.Warnings}");
        sb.AppendLine($"roomsHash        {RoomsHash(layout)}");
        sb.AppendLine();
        return sb.ToString();
    }

    /// <summary>
    /// How many placed rooms are split by a traversal path. Recorded so it is visible whether these
    /// layouts exercise the gated-room logic at all, rather than assumed.
    /// </summary>
    private static int TraversalPathRoomCount(RoomLayout layout) =>
        layout.roomAbstracts.Count(r => r.assignedRoomInfo?.traversalPaths is { Count: > 0 });

    /// <summary>
    /// Exits with no door facing back from the room beyond. Doors are two-sided, so this should be zero;
    /// recorded rather than assumed, because a layout validator has to decide whether to treat such an
    /// exit as passable.
    /// </summary>
    private static int OrphanExitCount(RoomLayout layout) =>
        layout.roomAbstracts.Sum(r => r.exits.Count(e => layout.GetConnectedExit(e) == null));

    private static string RoomsHash(RoomLayout layout)
    {
        var rooms = layout.roomAbstracts
            .OrderBy(r => r.gridPosition.x)
            .ThenBy(r => r.gridPosition.y)
            .Select(RoomLine);

        var joined = string.Join("\n", rooms);
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(joined));
        return BitConverter.ToString(bytes, 0, 8).Replace("-", string.Empty);
    }

    private static string RoomLine(RoomAbstract r)
    {
        var exits = string.Join(",", r.exits
            .OrderBy(e => e.localGridPosition.x)
            .ThenBy(e => e.localGridPosition.y)
            .ThenBy(e => (int)e.direction)
            .Select(e => $"{e.localGridPosition}{e.direction}"));

        return string.Join("|",
            r.gridPosition.ToString(),
            r.assignedRoomInfo != null ? r.assignedRoomInfo.sceneName : "<null>",
            r.majorItem.ToString(),
            r.environmentalEffect.ToString(),
            r.expectedCapabilitiesIndex.ToString(),
            r.parentPath.ToString(),
            r.branchRoom ? "branch" : "-",
            r.altPalette.ToString(),
            r.useAltTileset ? "alt" : "-",
            exits);
    }

    private static void WriteLogSummary(LogTally tally)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Recoverable log messages emitted while generating the golden seeds.");
        sb.AppendLine("Coordinates, sizes and scene names are normalised away so messages group.");
        sb.AppendLine("Not part of the baseline comparison - this is a to-do list, not an assertion.");
        sb.AppendLine();
        sb.AppendLine($"{tally.Errors} errors, {tally.Warnings} warnings over {CaseCount} cases.");
        sb.AppendLine();

        foreach (var kv in tally.ByMessage.OrderByDescending(kv => kv.Value))
        {
            sb.AppendLine($"{kv.Value,6}  {kv.Key}");
        }

        try
        {
            Directory.CreateDirectory(TestsDirectory);
            File.WriteAllText(LogSummaryPath, sb.ToString());
            Debug.Log($"[golden] log summary written to {LogSummaryPath}");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[golden] could not write log summary: {e.Message}");
        }
    }

    private static string Join<T>(IEnumerable<T> items) =>
        items == null ? "<null>" : string.Join(",", items.Select(i => i.ToString()));

    /// <summary>Counts log messages, grouping them by a normalised form of their text.</summary>
    private sealed class LogTally
    {
        public int Errors;
        public int Warnings;
        public readonly Dictionary<string, int> ByMessage = new Dictionary<string, int>();

        public void Record(LogType type, string message)
        {
            switch (type)
            {
                case LogType.Error:
                case LogType.Exception:
                case LogType.Assert:
                    Errors++;
                    break;
                case LogType.Warning:
                    Warnings++;
                    break;
                default:
                    return; // plain logs are not interesting here
            }

            var key = $"[{type}] {Normalise(message)}";
            ByMessage.TryGetValue(key, out var n);
            ByMessage[key] = n + 1;
        }

        public void Absorb(LogTally other)
        {
            Errors += other.Errors;
            Warnings += other.Warnings;
            foreach (var kv in other.ByMessage)
            {
                ByMessage.TryGetValue(kv.Key, out var n);
                ByMessage[kv.Key] = n + kv.Value;
            }
        }

        /// <summary>
        /// Collapses the varying parts of a message - grid positions, numbers, and the multi-line path dumps -
        /// so that the same underlying complaint groups into one row.
        /// </summary>
        private static string Normalise(string message)
        {
            if (string.IsNullOrEmpty(message)) return "<empty>";
            var s = message.Split('\n')[0];
            s = Regex.Replace(s, @"\{[^}]*\}", "{}");
            s = Regex.Replace(s, @"\d+", "#");
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s.Length > 160 ? s.Substring(0, 160) + "..." : s;
        }
    }

    /// <summary>
    /// Swaps Debug's log handler for the duration of a block so generation's chatter never reaches the Test
    /// Runner (which fails a test on any unexpected LogError), tallying it on the way past. Restores the
    /// original handler on dispose, including when the block throws.
    /// </summary>
    private sealed class LogInterceptor : IDisposable
    {
        private readonly ILogHandler _previous;
        private readonly bool _previousEnabled;

        public LogInterceptor(LogTally tally)
        {
            _previous = Debug.unityLogger.logHandler;
            _previousEnabled = Debug.unityLogger.logEnabled;
            Debug.unityLogger.logHandler = new Handler(tally);
            Debug.unityLogger.logEnabled = true;
        }

        public void Dispose()
        {
            Debug.unityLogger.logHandler = _previous;
            Debug.unityLogger.logEnabled = _previousEnabled;
        }

        private sealed class Handler : ILogHandler
        {
            private readonly LogTally _tally;

            public Handler(LogTally tally) => _tally = tally;

            public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args)
            {
                string message;
                try
                {
                    message = args is { Length: > 0 } ? string.Format(format, args) : format;
                }
                catch (FormatException)
                {
                    message = format;
                }

                _tally.Record(logType, message);
            }

            public void LogException(Exception exception, UnityEngine.Object context) =>
                _tally.Record(LogType.Exception, exception?.Message ?? "<null exception>");
        }
    }
}
