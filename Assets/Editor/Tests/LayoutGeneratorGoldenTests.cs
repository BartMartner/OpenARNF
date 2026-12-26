using System;
using System.IO;
using NUnit.Framework;

/// <summary>
/// Behaviour lock for LayoutGenerator refactors. Generates a fixed set of seeds, reduces each layout to a
/// text digest (see <see cref="LayoutGoldenDigest"/>) and compares the result against a checked-in baseline.
///
/// This is not a correctness test - it says nothing about whether a layout is *good*. It only says that a
/// change was behaviour-preserving, which is exactly what a pure code-motion refactor needs to prove. Because
/// generation is driven by a seeded MicrosoftRandom, any change to the *order* in which randomness is consumed
/// shows up here immediately, even when the code still compiles and still produces a playable layout.
///
/// Workflow when refactoring:
///   1. On the unmodified code, regenerate the baseline once:
///      MegaBeast > Layout Generation > Regenerate Golden Baseline. Commit LayoutGoldenBaseline.txt.
///   2. Make the refactor.
///   3. Run this test. A failure names the first seed that diverged and dumps the full actual output.
///
/// Note the baseline is only as stable as the room catalog: Initialize builds it from Resources.LoadAll,
/// whose ordering is not guaranteed across machines or reimports. Regenerate after adding or removing room
/// data - that is a content change, not a behaviour regression.
/// </summary>
[TestFixture]
public class LayoutGeneratorGoldenTests
{
    [Test]
    public void LayoutsMatchBaseline()
    {
        var baselinePath = LayoutGoldenDigest.BaselinePath;

        /* No baseline means seed comparison is deliberately disarmed - see
         * LayoutGoldenDigest.ClearBaseline. Still generate every case: a crash or an empty layout is a
         * failure whether or not seeds are expected to hold, and that coverage is worth keeping while
         * generation is being changed on purpose. */
        if (!File.Exists(baselinePath))
        {
            LayoutGoldenDigest.BuildReport();
            Assert.Pass($"Seed comparison disarmed (no baseline). Generated all " +
                        $"{LayoutGoldenDigest.CaseCount} cases as a smoke test. " +
                        "MegaBeast > Layout Generation > Regenerate Golden Baseline to re-arm it.");
        }

        var expected = File.ReadAllText(baselinePath).Replace("\r\n", "\n").TrimEnd();
        var actual = LayoutGoldenDigest.BuildReport().Replace("\r\n", "\n").TrimEnd();

        if (expected == actual)
        {
            Assert.Pass($"All {LayoutGoldenDigest.CaseCount} cases match the baseline.");
        }

        var expectedLines = expected.Split('\n');
        var actualLines = actual.Split('\n');
        var firstDiff = "(no line-level difference found - lengths differ)";
        for (var i = 0; i < Math.Min(expectedLines.Length, actualLines.Length); i++)
        {
            if (expectedLines[i] == actualLines[i]) continue;
            firstDiff = $"line {i + 1}:\n  expected: {expectedLines[i]}\n  actual:   {actualLines[i]}";
            break;
        }

        var dump = Path.Combine(Path.GetTempPath(), "LayoutGoldenActual.txt");
        File.WriteAllText(dump, actual);

        Assert.Fail($"Generated layouts diverged from the baseline.\n{firstDiff}\n\n" +
                    $"Full actual output written to {dump}\nBaseline: {baselinePath}");
    }
}
