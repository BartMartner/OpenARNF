using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// The maps that ship in StreamingAssets/Maps, and the ids that name them.
/// </summary>
[TestFixture]
public class BuiltInMapTests
{
    [Test]
    public void ABuiltInIdNamesAFileInTheBuiltInFolder()
    {
        const string id = CustomMaps.BuiltInPrefix + "Loop v1.2";

        Assert.IsTrue(CustomMaps.IsBuiltIn(id));
        Assert.AreEqual("Loop v1.2", CustomMaps.DisplayName(id));
        Assert.AreEqual(Path.Combine(CustomMaps.BuiltInFolder, "Loop v1.2.json"), CustomMaps.FilePath(id));
    }

    [Test]
    public void APlayerMapIsItsOwnPath()
    {
        var path = CustomMaps.Folder + "/Loop.json";

        Assert.IsFalse(CustomMaps.IsBuiltIn(path));
        Assert.AreEqual("Loop", CustomMaps.DisplayName(path));
        Assert.AreEqual(path, CustomMaps.FilePath(path));
    }

    [Test]
    public void EveryBuiltInMapLoadsAndIsPlayableWithTheCurrentRooms()
    {
        var maps = CustomMaps.BuiltInIds();
        if (maps.Count == 0) Assert.Pass("No built-in maps.");

        var session = MapMakerSession.FromResources();
        var problems = new List<string>();
        foreach (var map in maps) problems.AddRange(Problems(session, map));

        Assert.IsEmpty(problems, string.Join("\n", problems));
    }

    private static IEnumerable<string> Problems(MapMakerSession session, string map)
    {
        var name = CustomMaps.DisplayName(map);
        if (CustomMaps.Load(map) == null) return new[] { $"{name}: does not load" };
        if (!session.Load(CustomMaps.FilePath(map), out var missing, out var error)) return new[] { $"{name}: {error}" };

        var problems = session.issues.Where(i => i.severity == LayoutIssueSeverity.Error).Select(i => $"{name}: {i}").ToList();
        if (missing > 0) problems.Add($"{name}: {missing} rooms no longer exist");
        return problems;
    }
}
