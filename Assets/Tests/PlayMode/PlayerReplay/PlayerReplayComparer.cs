#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

/// <summary>
/// Compares a digest against its baseline, column by column with per-column tolerances, and checks a recording's
/// expect lines. Always reports whether the match was exact and where the first sub-tolerance drift was.
/// </summary>
public class PlayerReplayComparer
{
    private const int k_ContextBefore = 3;
    private const int k_ContextAfter = 2;

    public bool exact { get; private set; } = true;
    public string drift { get; private set; }
    public string failure { get; private set; }

    public string summary => exact ? "matches its baseline exactly" : "matches its baseline within tolerance; first drift " + drift;

    public static double Tolerance(string column)
    {
        switch (column)
        {
            case "px":
            case "py":
            case "g":
            case "mjv":
            case "spd":
                return 1e-4;
            case "vx":
            case "vy":
                return 1e-3;
        }

        // Animator bools and ints are 0/1 and whole numbers, so this is exact for them.
        return column.StartsWith("a.", StringComparison.Ordinal) ? 1e-3 : 0;
    }

    /// <param name="tolerant">False compares every column exactly.</param>
    public static PlayerReplayComparer Compare(string expectedText, string actualText, PlayerReplayRecording recording,
        string expectedLabel, string actualLabel, bool tolerant = true)
    {
        var result = new PlayerReplayComparer();
        var expected = Table.Parse(expectedText);
        var actual = Table.Parse(actualText);
        var name = recording.name;

        var blessedAgainst = expected.HeaderValue("recording");
        if (blessedAgainst != recording.sha1)
        {
            result.Fail($"{name}.replay.txt changed since its baseline was blessed (baseline recording={blessedAgainst}, " +
                        $"now {recording.sha1}). Re-bless it: MegaBeast > Player Replay > Regenerate Baseline For Selected Recording.");
            return result;
        }

        if (expected.header != actual.header)
        {
            result.Fail($"{name}: digest header changed.\n  expected: {expected.header}\n  actual:   {actual.header}");
            return result;
        }

        // A baseline may carry columns the digest has since dropped; only columns both sides record are compared.
        var columns = actual.columns.Where(c => expected.columns.Contains(c)).ToArray();
        var expectedIndex = columns.Select(c => Array.IndexOf(expected.columns, c)).ToArray();
        var actualIndex = columns.Select(c => Array.IndexOf(actual.columns, c)).ToArray();
        var shared = columns.Length;
        string Cell(string[] row, int index) => index < row.Length ? row[index] : "<missing>";
        string Shared(string[] row, int[] index) => string.Join(" ", index.Select(i => Cell(row, i)));

        var firstBad = -1;
        var badFrames = 0;
        var lastBad = -1;
        var badColumns = new List<string>();
        var rows = Math.Min(expected.rows.Count, actual.rows.Count);

        for (var r = 0; r < rows; r++)
        {
            var e = expected.rows[r];
            var a = actual.rows[r];
            var rowBad = false;
            for (var c = 0; c < shared; c++)
            {
                var ev = Cell(e, expectedIndex[c]);
                var av = Cell(a, actualIndex[c]);
                if (ev == av) continue;

                result.exact = false;
                var column = columns[c];
                var tolerance = tolerant ? Tolerance(column) : 0;
                if (Within(ev, av, tolerance, out var delta))
                {
                    result.drift ??= $"at frame {r}: {column} {ev} vs {av} (delta {Format(delta)}, tolerance {Format(tolerance)})";
                    continue;
                }

                rowBad = true;
                if (firstBad < 0 || firstBad == r)
                {
                    badColumns.Add($"    {column,-8} expected {ev,-14} actual {av,-14}" +
                                   (double.IsNaN(delta) ? "" : $" delta {Format(delta)}") +
                                   (tolerance > 0 ? $" (tolerance {Format(tolerance)})" : ""));
                }
            }

            if (!rowBad) continue;
            if (firstBad < 0) firstBad = r;
            badFrames++;
            lastBad = r;
        }

        var countMismatch = expected.rows.Count != actual.rows.Count;
        if (firstBad < 0 && !countMismatch) return result;

        var sb = new StringBuilder();
        if (firstBad < 0)
        {
            sb.Append($"{name}: {actualLabel} has {actual.rows.Count} frames, {expectedLabel} has {expected.rows.Count}; " +
                      "every shared frame matches.\n");
        }
        else
        {
            sb.Append($"{name} diverged from {expectedLabel} at frame {firstBad} " +
                      $"(t={(firstBad * recording.dt).ToString("0.000", CultureInfo.InvariantCulture)}s), " +
                      $"{badColumns.Count} column(s):\n");
            foreach (var line in badColumns) sb.Append(line).Append('\n');
            sb.Append($"  input at frame {firstBad}: {recording.DescribeInput(firstBad)}");
            if (firstBad > 0) sb.Append($" (frame {firstBad - 1}: {recording.DescribeInput(firstBad - 1)})");
            sb.Append('\n');
            sb.Append($"  frames out of tolerance: {badFrames} of {rows} ({firstBad}..{lastBad})\n");
            sb.Append("  first sub-tolerance drift: " + (result.drift ?? "none") + "\n");
            sb.Append($"  context (- {expectedLabel}, + {actualLabel}):\n");
            sb.Append("      " + string.Join(" ", columns)).Append('\n');
            for (var r = Math.Max(0, firstBad - k_ContextBefore); r <= Math.Min(rows - 1, firstBad + k_ContextAfter); r++)
            {
                var e = Shared(expected.rows[r], expectedIndex);
                var a = Shared(actual.rows[r], actualIndex);
                if (e == a)
                {
                    sb.Append("    " + e).Append('\n');
                    continue;
                }

                sb.Append("  - " + e).Append('\n');
                sb.Append("  + " + a).Append('\n');
            }

            if (countMismatch) sb.Append($"  frame count: expected {expected.rows.Count}, actual {actual.rows.Count}\n");
        }

        result.failure = sb.ToString();
        return result;
    }

    /// <summary>Checks "@frame column=value ..." expectations, with the comparer's tolerances.</summary>
    public static List<string> CheckExpectations(PlayerReplayRecording recording, string digest)
    {
        var unmet = new List<string>();
        var table = Table.Parse(digest);

        foreach (var expect in recording.expects)
        {
            var tokens = expect.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2 || !tokens[0].StartsWith("@") ||
                !int.TryParse(tokens[0].Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var frame))
            {
                unmet.Add($"malformed expect line: expect {expect}");
                continue;
            }

            if (frame < 0 || frame >= table.rows.Count)
            {
                unmet.Add($"expect @{frame}: the digest has {table.rows.Count} frames");
                continue;
            }

            for (var i = 1; i < tokens.Length; i++)
            {
                var equals = tokens[i].IndexOf('=');
                var column = equals > 0 ? tokens[i].Substring(0, equals) : tokens[i];
                var index = Array.IndexOf(table.columns, column);
                if (equals <= 0)
                {
                    unmet.Add($"expect @{frame}: missing value in '{tokens[i]}'");
                    continue;
                }

                // Expectations on columns the digest no longer records are not checked.
                if (index < 0) continue;

                var want = tokens[i].Substring(equals + 1);
                var row = table.rows[frame];
                var got = index < row.Length ? row[index] : "<missing>";
                if (want != got && !Within(want, got, Tolerance(column), out _))
                {
                    unmet.Add($"expect @{frame} {column}={want}, got {got} (input: {recording.DescribeInput(frame)})");
                }
            }
        }

        return unmet;
    }

    private void Fail(string message)
    {
        exact = false;
        failure = message;
    }

    private static bool Within(string expected, string actual, double tolerance, out double delta)
    {
        delta = double.NaN;
        if (!double.TryParse(expected, NumberStyles.Float, CultureInfo.InvariantCulture, out var e) ||
            !double.TryParse(actual, NumberStyles.Float, CultureInfo.InvariantCulture, out var a))
        {
            return false;
        }

        delta = Math.Abs(e - a);
        return delta <= tolerance;
    }

    private static string Format(double value) => value.ToString("G3", CultureInfo.InvariantCulture);

    private class Table
    {
        public string header;
        public string[] columns;
        public readonly List<string[]> rows = new();

        public static Table Parse(string text)
        {
            var lines = text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            var table = new Table
            {
                header = lines[0],
                columns = lines.Length > 1 ? lines[1].Split(' ') : Array.Empty<string>()
            };
            for (var i = 2; i < lines.Length; i++) table.rows.Add(lines[i].Split(' '));
            return table;
        }

        public string HeaderValue(string key)
        {
            var prefix = key + "=";
            var token = header.Split(' ').FirstOrDefault(t => t.StartsWith(prefix, StringComparison.Ordinal));
            return token?.Substring(prefix.Length);
        }
    }
}
#endif
