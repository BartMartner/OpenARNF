using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The layout validator's assertions: walk each generated layout the way a player would and check that
/// what the generator promised actually holds.
///
/// This is a different question from the golden test. That one asks "did generation change"; this one asks
/// "is what generation produced playable". A layout can be perfectly stable seed to seed and still be
/// unfinishable.
/// </summary>
[TestFixture]
public class LayoutReachabilityTests
{
    /// <summary>
    /// Sequential rather than scattered, so widening the range is a one-number change and the seeds that
    /// get covered are obvious. Generation plus exploration runs a few hundred milliseconds per seed.
    /// </summary>
    private static IEnumerable<int> NormalSeeds => Enumerable.Range(1, 60);

    /// <summary>Modes that go through PopulateLayout and so carry a traversal item order.</summary>
    private static IEnumerable<string> Passwords => new[]
    {
        "MB4P93Z2552R5FBU8VGHIDXW", // Mega Map
        "EB4P93Z1892S22J4QOT1G111", // Exterminator
        "AC8Z1M417P5213ZO1U91G111",
        "A6Y2WRY1892OQ9SZ4U91G111",
        "ASZVTRC185CZKMIDQU91G111",
        "A18WXJ617O758HEQSU91G111",
        "AYQKK7O14LR8PY3J1U91G111",
        "AG1AV2B1857M6367FU91G111",
        "AK543TC186KPBZWCMU91G111",
        "A9HF1UD17P3SJ3SFEU91G111",
        "AAUBMTW14N11JX675U91G111",
    };

    private static readonly Dictionary<string, RoomLayout> Cache = new Dictionary<string, RoomLayout>();

    /// <summary>
    /// Generation logs a great deal on paths it recovers from, and the Test Runner fails a test on any
    /// unexpected LogError. Silencing the logger stops those reaching the framework.
    /// </summary>
    private static RoomLayout Generate(string key, Func<LayoutGenerator, RoomLayout> generate)
    {
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var previous = Debug.unityLogger.logEnabled;
        try
        {
            Debug.unityLogger.logEnabled = false;
            var layout = generate(new LayoutGenerator());
            Cache[key] = layout;
            return layout;
        }
        finally
        {
            Debug.unityLogger.logEnabled = previous;
        }
    }

    [Test]
    public void EveryNormalSeedIsPlayable([ValueSource(nameof(NormalSeeds))] int seed)
    {
        var layout = Generate($"normal:{seed}", g => g.GenerateStandardLayout(seed));
        AssertPlayable(layout, $"seed {seed}");
    }

    [Test]
    public void EveryPasswordIsPlayable([ValueSource(nameof(Passwords))] string password)
    {
        var layout = Generate($"pw:{password}", g =>
        {
            var parameters = SeedHelper.KeyToParameters(password);
            var result = new RoomLayout { gameMode = parameters.gameMode };
            g.PopulateLayout(parameters.seed, result, parameters.achievements, parameters.traversalItems,
                null, null, 1).RunToCompletion();
            return result;
        });

        AssertPlayable(layout, password);
    }

    /// <summary>
    /// The four things that have to hold of a finished layout, checked together so one failure reports
    /// everything wrong with that seed rather than only the first thing found.
    /// </summary>
    internal static void AssertPlayable(RoomLayout layout, string label)
    {
        var reachability = layout.Explore();
        var failures = new List<string>();

        Assert.IsTrue(reachability.hadStartingRoom, $"{label}: no starting room to explore from");

        //1. everything the player is meant to walk to, they can walk to
        if (reachability.unreachableRooms.Count > 0)
        {
            failures.Add($"{reachability.unreachableRooms.Count} unreachable rooms, e.g. " +
                         Describe(reachability.unreachableRooms.Take(3)));
        }

        //2. the run can actually be finished
        var itemCount = layout.itemOrder?.Count ?? 0;
        if (reachability.finalCapabilityIndex != itemCount)
        {
            var stuckOn = reachability.finalCapabilityIndex < itemCount
                ? layout.itemOrder[reachability.finalCapabilityIndex].ToString()
                : "<none>";
            failures.Add($"only {reachability.finalCapabilityIndex}/{itemCount} traversal items " +
                         $"collectable; first unreachable is {stuckOn}");
        }

        //3. no ability is obtainable before the layout expects it
        if (reachability.itemsReachableOutOfOrder.Count > 0)
        {
            failures.Add("items reachable out of order: " +
                         string.Join(", ", reachability.itemsReachableOutOfOrder));
        }

        //4. nowhere the player can enter and no longer finish from
        if (reachability.softLocks.Count > 0)
        {
            failures.Add($"{reachability.softLocks.Count} soft locks, e.g. " +
                         string.Join(" | ", reachability.softLocks.Take(3).Select(s => s.ToString())));
        }

        //5. and generation's own claim about when each room opens up must match the walk
        var early = layout.roomAbstracts
            .Select(room => new { room, at = reachability.FirstReachedAt(room) })
            .Where(x => x.at >= 0 && x.at < x.room.expectedCapabilitiesIndex)
            .ToList();

        if (early.Count > 0)
        {
            failures.Add($"{early.Count} rooms reachable earlier than expected, e.g. " +
                         string.Join(", ", early.Take(3).Select(x =>
                             $"{x.room.assignedRoomInfo?.sceneName} {x.room.gridPosition} " +
                             $"reached@{x.at} expected@{x.room.expectedCapabilitiesIndex}")));
        }

        if (failures.Count > 0)
        {
            Assert.Fail($"{label} [{layout.password}]:\n  " + string.Join("\n  ", failures));
        }
    }

    private static string Describe(IEnumerable<RoomAbstract> rooms) =>
        string.Join(", ", rooms.Select(r =>
            $"{r.assignedRoomInfo?.sceneName} {r.gridPosition} (exits {r.exits.Count})"));
}
