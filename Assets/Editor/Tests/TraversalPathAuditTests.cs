using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// Guards the authored traversal path data against a path whose two sides are the same space.
///
/// A traversal path gates by separating a room into a side you enter from and a side you leave by, and
/// generation leans on that: FindPathExtensionCandidates only accepts a room when the entrance is on one
/// side and the exit on the other. A path whose sides coincide can never satisfy that, so the room is
/// silently unusable as a gate - it stays in the catalogue, matches on affordance, and is rejected every
/// time. Nothing logs it, which is what makes it worth a test rather than a warning.
///
/// The last case runs over the real room data and expects silence. That one is the canary: it fails when a
/// room is exported with a degenerate path, which is the edit this exists to catch.
/// </summary>
[TestFixture]
public class TraversalPathAuditTests
{
    /// <summary>One thing wrong with one authored traversal path.</summary>
    private readonly struct Finding
    {
        private readonly string _room;
        private readonly int _index;
        private readonly string _problem;

        public Finding(string room, int index, string problem)
        {
            _room = room;
            _index = index;
            _problem = problem;
        }

        public override string ToString() => $"{_room} traversal path #{_index}: {_problem}";
    }

    /// <summary>
    /// Every authored path whose sides do not actually separate anything. Overlap counts, not just exact
    /// equality: a cell present on both sides is on neither side of the barrier, and a route through it
    /// crosses nothing.
    /// </summary>
    private static List<Finding> DegeneratePaths(IEnumerable<RoomInfo> rooms)
    {
        var findings = new List<Finding>();

        foreach (var room in rooms)
        {
            for (var i = 0; i < room.traversalPaths.Count; i++)
            {
                var path = room.traversalPaths[i];

                if (path.from == null || path.to == null)
                {
                    findings.Add(new Finding(room.sceneName, i, "one side is missing entirely"));
                    continue;
                }

                var from = path.from.AllGridPositions();
                var to = path.to.AllGridPositions();
                var shared = from.Intersect(to).ToList();

                if (shared.Count == 0) continue;

                findings.Add(shared.Count == from.Count && shared.Count == to.Count
                    ? new Finding(room.sceneName, i,
                        $"from and to are the same space ({Describe(path.from)}), so the path separates nothing")
                    : new Finding(room.sceneName, i,
                        $"from ({Describe(path.from)}) and to ({Describe(path.to)}) overlap at " +
                        $"{string.Join(", ", shared)}, so those cells are on neither side"));
            }
        }

        return findings;
    }

    private static string Describe(TraversalPathPoint point) =>
        point.minGridPosition == point.maxGridPosition
            ? point.minGridPosition.ToString()
            : $"{point.minGridPosition}..{point.maxGridPosition}";

    private static TraversalPathPoint Side(int minX, int minY, int maxX, int maxY) =>
        new TraversalPathPoint
        {
            minGridPosition = new Int2D(minX, minY),
            maxGridPosition = new Int2D(maxX, maxY),
        };

    private static RoomInfo RoomWith(params TraversalPath[] paths) =>
        new RoomInfo
        {
            sceneName = "TestRoom",
            size = new Int2D(2, 2),
            traversalPaths = paths.ToList(),
        };

    private static TraversalPath Path(TraversalPathPoint from, TraversalPathPoint to) =>
        new TraversalPath { from = from, to = to, limitations = new TraversalLimitations() };

    // ---- the shapes that are fine ----------------------------------------------------------------

    /// <summary>A 2x1 room split left from right - the shape every authored horizontal gate uses.</summary>
    [Test]
    public void HorizontalSplit_IsNotDegenerate()
    {
        var room = RoomWith(Path(Side(0, 0, 0, 0), Side(1, 0, 1, 0)));

        Assert.IsEmpty(DegeneratePaths(new[] { room }));
    }

    /// <summary>A 1x2 room split bottom from top - the shape the water jump rooms needed.</summary>
    [Test]
    public void VerticalSplit_IsNotDegenerate()
    {
        var room = RoomWith(Path(Side(0, 0, 0, 0), Side(0, 1, 0, 1)));

        Assert.IsEmpty(DegeneratePaths(new[] { room }));
    }

    [Test]
    public void RoomWithNoTraversalPaths_IsNotDegenerate()
    {
        Assert.IsEmpty(DegeneratePaths(new[] { RoomWith() }));
    }

    // ---- the mistake this exists to catch --------------------------------------------------------

    [Test]
    public void FromAndToTheSameSingleCell_IsDegenerate()
    {
        var room = RoomWith(Path(Side(0, 0, 0, 0), Side(0, 0, 0, 0)));

        var findings = DegeneratePaths(new[] { room });

        Assert.AreEqual(1, findings.Count);
        StringAssert.Contains("separates nothing", findings[0].ToString());
    }

    [Test]
    public void FromAndToTheSameMultiCellRange_IsDegenerate()
    {
        var room = RoomWith(Path(Side(0, 0, 1, 1), Side(0, 0, 1, 1)));

        var findings = DegeneratePaths(new[] { room });

        Assert.AreEqual(1, findings.Count);
        StringAssert.Contains("separates nothing", findings[0].ToString());
    }

    /// <summary>
    /// Sides that merely share a cell are just as broken as identical ones, and easier to author by
    /// accident: the ranges look different, so nothing about them reads as wrong.
    /// </summary>
    [Test]
    public void PartiallyOverlappingSides_AreDegenerate()
    {
        var room = RoomWith(Path(Side(0, 0, 1, 0), Side(1, 0, 1, 1)));

        var findings = DegeneratePaths(new[] { room });

        Assert.AreEqual(1, findings.Count);
        StringAssert.Contains("overlap", findings[0].ToString());
    }

    [Test]
    public void EveryPathInARoomIsChecked()
    {
        var room = RoomWith(
            Path(Side(0, 0, 0, 0), Side(1, 0, 1, 0)),
            Path(Side(0, 1, 0, 1), Side(0, 1, 0, 1)));

        Assert.AreEqual(1, DegeneratePaths(new[] { room }).Count);
    }

    // ---- the real data ---------------------------------------------------------------------------

    /// <summary>
    /// The canary. A degenerate path costs nothing at export and produces no warning at generation - the
    /// room just never gets picked to carry a gate - so this is the only thing that would say so.
    /// </summary>
    [Test]
    public void NoRoomInTheProjectHasATraversalPathThatSeparatesNothing()
    {
        var rooms = RoomCatalog.Load(null).Values.SelectMany(lists => lists.AllRoomInfos()).ToList();

        var findings = DegeneratePaths(rooms);

        Assert.IsEmpty(findings, "degenerate traversal paths:\n    " +
                                 string.Join("\n    ", findings.Select(f => f.ToString())));
    }
}
