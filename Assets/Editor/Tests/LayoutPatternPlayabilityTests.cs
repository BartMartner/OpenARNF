using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Forces generation onto one pattern at a time and checks every seed comes out playable.
///
/// Random pattern selection means a new pattern gets only a share of the seeds the reachability suite
/// walks, and which share shifts whenever a pattern is added, so a pattern that fails for its own geometry
/// can go unexercised. Pinning the pattern gives each one the same full set of seeds.
/// </summary>
[TestFixture]
public class LayoutPatternPlayabilityTests
{
    private static IEnumerable<int> Seeds => Enumerable.Range(1, 30);

    /// <summary>
    /// Pattern4 and Pattern5 are the existing column-and-stack layouts the newer ones were derived from, so
    /// they give the attempt counts a baseline to be read against.
    /// </summary>
    private static IEnumerable<string> Patterns => new[] { "Pattern4", "Pattern5", "Pattern8", "Pattern9" };

    [Test]
    public void EverySeedIsPlayable([ValueSource(nameof(Patterns))] string patternName,
        [ValueSource(nameof(Seeds))] int seed)
    {
        var pattern = Resources.Load<LayoutPattern>("LayoutPatterns/" + patternName);
        Assert.IsNotNull(pattern, $"no pattern named {patternName}");

        var generator = new LayoutGenerator();
        var layout = new RoomLayout { gameMode = GameMode.Normal };

        var previous = Debug.unityLogger.logEnabled;
        try
        {
            Debug.unityLogger.logEnabled = false;
            generator.PopulateLayout(seed, layout, null, chosenPattern: pattern, glitchChance: 1)
                .RunToCompletion();
        }
        catch (LayoutGenerationException e)
        {
            Assert.Fail($"{patternName} seed {seed}: gave up after {e.attempts} attempts: {e.reason}");
        }
        finally
        {
            Debug.unityLogger.logEnabled = previous;
        }

        TestContext.Out.WriteLine($"{patternName} seed {seed}: {generator.populateAttempts} attempts, " +
                                  $"{layout.roomAbstracts.Count} rooms");
        LayoutReachabilityTests.AssertPlayable(layout, $"{patternName} seed {seed}");
    }
}
