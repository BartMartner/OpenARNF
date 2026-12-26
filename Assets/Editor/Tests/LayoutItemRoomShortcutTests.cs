using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Covers the shortcut step generation runs last: a room hung off a traversal item room, locked with the
/// ability that item grants, reaching back to somewhere the player has already been.
///
/// The step is allowed to find nothing, so the assertion that matters most here is that it finds
/// <em>something</em> across the corpus. A predicate that quietly answers "no candidate" every time
/// compiles, generates identical layouts and passes every other fixture in this project - that has
/// happened before on this code, and only a test written against the new behaviour caught it.
///
/// What the shortcut must not break - reachability, ordering, soft locks - is
/// <see cref="LayoutReachabilityTests"/>'s job and is not duplicated. This fixture re-walks the layouts it
/// generates anyway, because it has them in hand and a shortcut is exactly the kind of new door that
/// would show up there.
/// </summary>
[TestFixture]
public class LayoutItemRoomShortcutTests
{
    /// <summary>
    /// The password Matt reported the PhaseShell and ViridianShell dead ends in, plus the spread
    /// <see cref="LayoutReachabilityTests"/> uses, so the two fixtures disagree on the same layouts when
    /// they disagree at all.
    /// </summary>
    private static IEnumerable<string> Passwords => new[]
    {
        "A1111MG184QET3G6LU91G111",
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

    private sealed class Generated
    {
        public RoomLayout layout;
        public int shortcuts;
        public List<string> report;
    }

    private static readonly Dictionary<string, Generated> Cache = new Dictionary<string, Generated>();

    /// <summary>
    /// Generation logs freely on paths it recovers from and the Test Runner fails a test on any unexpected
    /// LogError, so the logger is off for the duration - same reason as in <see cref="LayoutReachabilityTests"/>.
    /// </summary>
    private static Generated Generate(string password)
    {
        if (Cache.TryGetValue(password, out var cached)) return cached;

        var previous = Debug.unityLogger.logEnabled;
        try
        {
            Debug.unityLogger.logEnabled = false;

            var parameters = SeedHelper.KeyToParameters(password);
            var generator = new LayoutGenerator();
            var layout = new RoomLayout { gameMode = parameters.gameMode };
            generator.PopulateLayout(parameters.seed, layout, parameters.achievements,
                parameters.traversalItems, null, null, 1).RunToCompletion();

            var result = new Generated
            {
                layout = layout,
                shortcuts = generator.itemRoomShortcutsAdded,
                report = new List<string>(generator.itemRoomShortcutReport),
            };
            Cache[password] = result;
            return result;
        }
        finally
        {
            Debug.unityLogger.logEnabled = previous;
        }
    }

    /// <summary>
    /// One per item at most, which is the rule the step is written to - anything above the item count means
    /// an item room got a second shortcut.
    /// </summary>
    [Test]
    public void AtMostOneShortcutPerTraversalItem([ValueSource(nameof(Passwords))] string password)
    {
        var generated = Generate(password);
        var itemCount = generated.layout.itemOrder?.Count ?? 0;

        Assert.That(generated.shortcuts, Is.InRange(0, itemCount),
            $"{password}: {generated.shortcuts} shortcuts for {itemCount} traversal items");
    }

    /// <summary>
    /// The inertness guard. Not per-password, because any single layout may legitimately have no item room
    /// with a qualifying room one cell away; a whole corpus with none means the step never fires.
    /// </summary>
    [Test]
    public void ShortcutsAreFoundAcrossTheCorpus()
    {
        var generated = Passwords.ToDictionary(p => p, Generate);
        var total = generated.Values.Sum(g => g.shortcuts);

        /*The per-item reasons, not just the counts: a zero here is a content fact as often as it is a bug,
         * and the reasons are what tell the two apart without another run.*/
        Assert.That(total, Is.GreaterThan(0),
            "No item room shortcut was wired in any of the corpus layouts - the step is inert.\n" +
            string.Join("\n", generated.Select(kvp =>
                $"{kvp.Key} ({kvp.Value.shortcuts}):\n    " + string.Join("\n    ", kvp.Value.report))));
    }

    /// <summary>
    /// Not an assertion - the per-item reasons for every layout in the corpus, so the reach of the step can
    /// be read off a run rather than reasoned about. Passes always; the output is the point.
    /// </summary>
    [Test]
    public void ReportShortcutReach()
    {
        var generated = Passwords.ToDictionary(p => p, Generate);
        var total = generated.Values.Sum(g => g.shortcuts);
        var items = generated.Values.Sum(g => g.layout.itemOrder?.Count ?? 0);

        TestContext.WriteLine($"{total} shortcuts across {items} traversal items in {generated.Count} layouts");
        foreach (var kvp in generated)
        {
            TestContext.WriteLine($"\n{kvp.Key} ({kvp.Value.shortcuts} wired)");
            foreach (var line in kvp.Value.report) TestContext.WriteLine("  " + line);
        }
    }

    /// <summary>
    /// A shortcut adds doors to rooms the rest of generation has already finished with, so the walk is
    /// worth repeating on exactly these layouts even though the same properties are checked elsewhere.
    /// </summary>
    [Test]
    public void ShortcutsLeaveTheLayoutPlayable([ValueSource(nameof(Passwords))] string password)
    {
        var layout = Generate(password).layout;
        var reachability = layout.Explore();
        var failures = new List<string>();

        Assert.IsTrue(reachability.hadStartingRoom, $"{password}: no starting room to explore from");

        if (reachability.unreachableRooms.Count > 0)
        {
            failures.Add($"{reachability.unreachableRooms.Count} unreachable rooms, e.g. " +
                         string.Join(", ", reachability.unreachableRooms.Take(3).Select(Describe)));
        }

        var itemCount = layout.itemOrder?.Count ?? 0;
        if (reachability.finalCapabilityIndex != itemCount)
        {
            failures.Add($"only {reachability.finalCapabilityIndex}/{itemCount} traversal items collectable");
        }

        if (reachability.itemsReachableOutOfOrder.Count > 0)
        {
            failures.Add("items reachable out of order: " +
                         string.Join(", ", reachability.itemsReachableOutOfOrder));
        }

        if (reachability.softLocks.Count > 0)
        {
            failures.Add($"{reachability.softLocks.Count} soft locks, e.g. " +
                         string.Join(" | ", reachability.softLocks.Take(3).Select(s => s.ToString())));
        }

        //the shortcut's own claim: the connector opens up no earlier than the item room it hangs off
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
            Assert.Fail($"{password}:\n  " + string.Join("\n  ", failures));
        }
    }

    private static string Describe(RoomAbstract room) =>
        $"{room.assignedRoomInfo?.sceneName} {room.gridPosition} (exits {room.exits.Count})";
}
