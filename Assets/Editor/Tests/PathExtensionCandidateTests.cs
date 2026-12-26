using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// Unit tests for FindPathExtensionCandidates - the room-shortlisting step AddRoomsToPath runs every time it
/// needs to extend a path by one room. It is the densest run of decisions in the path builder.
///
/// It takes a RoomGrid rather than a RoomLayout precisely so it can be exercised like this: it reads the
/// grid, consumes no random, and adds nothing to the layout - the RoomAbstracts it hands back are trial
/// placements the caller still has to accept.
///
/// The standing scenario: an existing room at (5,5) with its chosen exit facing right, so the new room goes
/// at (6,5) and must enter from its left. The path continues right along y = 5.
/// </summary>
[TestFixture]
public class PathExtensionCandidateTests
{
    private static readonly Int2D NewRoomCell = new Int2D(6, 5);

    private static TraversalCapabilities Caps() => new TraversalCapabilities
    {
        damageTypes = DamageType.Generic,
        baseJumpHeight = Constants.startingMaxJumpHeight,
        jumps = 1,
        environmentalResistance = EnvironmentalEffect.None,
        lastGainedAffordance = new TraversalRequirements(),
    };

    private static ExitLimitations Limit(int localX, int localY, Direction direction) =>
        new ExitLimitations { localGridPosition = new Int2D(localX, localY), direction = direction };

    private static RoomInfo Info(string name, int width = 1, int height = 1,
        IEnumerable<ExitLimitations> possible = null, IEnumerable<ExitLimitations> required = null)
    {
        return new RoomInfo
        {
            sceneName = name,
            size = new Int2D(width, height),
            possibleExits = possible?.ToList() ?? new List<ExitLimitations>(),
            requiredExits = required?.ToList() ?? new List<ExitLimitations>(),
        };
    }

    /// <summary>A 1x1 candidate that can be entered from the left and left again through the right.</summary>
    private static RoomInfo Corridor(string name = "Corridor") =>
        Info(name, possible: new[] { Limit(0, 0, Direction.Left), Limit(0, 0, Direction.Right) });

    private static RoomLists Catalogue(params RoomInfo[] infos) =>
        new RoomLists { generalRoomInfos = infos.ToList() };

    private static RoomLayout LayoutWith(params RoomAbstract[] rooms)
    {
        var layout = new RoomLayout();
        layout.Initialize(RoomLayout.standardWidth, RoomLayout.standardHeight, 0, 0);
        foreach (var room in rooms)
        {
            layout.Add(room, 0);
        }

        return layout;
    }

    private static List<Int2D> PathRight(params int[] xs) => xs.Select(x => new Int2D(x, 5)).ToList();

    /// <summary>The standing scenario, with whatever catalogue and path the test wants to vary.</summary>
    private static List<LayoutPathingExtensions.PathExtensionCandidate> Find(RoomLayout layout, RoomLists catalogue, List<Int2D> path,
        List<RoomAbstract> permittedRooms = null, bool needsLockTowardsEnd = false)
    {
        return layout.grid.FindPathExtensionCandidates(catalogue, path,
            permittedRooms ?? new List<RoomAbstract>(), Caps(), EnvironmentalEffect.None,
            NewRoomCell, Direction.Left, needsLockTowardsEnd);
    }

    private static RoomAbstract ExistingRoom() =>
        new RoomAbstract(Info("Existing"), new Int2D(5, 5));

    // ---- the shortlist itself --------------------------------------------------------------------

    [Test]
    public void ViableRoom_IsReturnedWithItsEntranceExitAndPlacement()
    {
        var layout = LayoutWith(ExistingRoom());

        var candidates = Find(layout, Catalogue(Corridor()), PathRight(6, 7));

        Assert.AreEqual(1, candidates.Count);
        var candidate = candidates[0];
        Assert.AreEqual(NewRoomCell, candidate.room.gridPosition, "placed at the cell the exit targets");
        Assert.AreEqual(Direction.Left, candidate.entrance.direction, "entered facing back the way we came");
        Assert.AreEqual(Direction.Right, candidate.exit.direction, "leaves towards the next path node");
        Assert.IsNull(candidate.traversalPathLock, "no lock was asked for");
    }

    /// <summary>
    /// The shortlist is per room, not per placement: a room that fits several ways contributes one entry,
    /// so the caller picks between rooms rather than between arrangements of the same room.
    /// </summary>
    [Test]
    public void EachRoomContributesAtMostOneCandidate()
    {
        var layout = LayoutWith(ExistingRoom());
        var manyWays = Info("ManyWays", possible: new[]
        {
            Limit(0, 0, Direction.Left), Limit(0, 0, Direction.Right), Limit(0, 0, Direction.Up),
        });

        var candidates = Find(layout, Catalogue(manyWays), new List<Int2D>
            { new Int2D(6, 6), new Int2D(6, 5), new Int2D(7, 5) });

        Assert.AreEqual(1, candidates.Count);
    }

    /// <summary>
    /// Best means the exit landing furthest along the remaining path, so the path advances as far as one
    /// room can carry it.
    /// </summary>
    [Test]
    public void PicksTheExitReachingFurthestAlongThePath()
    {
        var layout = LayoutWith(ExistingRoom());
        var manyWays = Info("ManyWays", possible: new[]
        {
            Limit(0, 0, Direction.Left), Limit(0, 0, Direction.Right), Limit(0, 0, Direction.Up),
        });

        //the Up exit lands on path node 0, the Right exit on node 2
        var candidates = Find(layout, Catalogue(manyWays), new List<Int2D>
            { new Int2D(6, 6), new Int2D(6, 5), new Int2D(7, 5) });

        Assert.AreEqual(Direction.Right, candidates[0].exit.direction);
    }

    [Test]
    public void EmptyCatalogue_ReturnsNoCandidates()
    {
        var layout = LayoutWith(ExistingRoom());

        Assert.IsEmpty(Find(layout, Catalogue(), PathRight(6, 7)));
    }

    // ---- why a room gets rejected ----------------------------------------------------------------

    [Test]
    public void RoomWhoseExitLeadsNowhereOnThePath_IsRejected()
    {
        var layout = LayoutWith(ExistingRoom());

        //the corridor's right exit targets {7,5}, which this path does not contain
        var candidates = Find(layout, Catalogue(Corridor()), PathRight(6));

        Assert.IsEmpty(candidates);
    }

    [Test]
    public void RoomWithNoEntranceFacingTheRightWay_IsRejected()
    {
        var layout = LayoutWith(ExistingRoom());
        var wrongWay = Info("WrongWay", possible: new[]
            { Limit(0, 0, Direction.Up), Limit(0, 0, Direction.Right) });

        Assert.IsEmpty(Find(layout, Catalogue(wrongWay), PathRight(6, 7)));
    }

    [Test]
    public void RoomTheCapabilitiesCannotEnter_IsRejected()
    {
        var layout = LayoutWith(ExistingRoom());
        var tooHigh = Corridor("TooHigh");
        tooHigh.traversalLimitations = new TraversalLimitations { requiredJumpHeight = 999f };

        Assert.IsEmpty(Find(layout, Catalogue(tooHigh), PathRight(6, 7)));
    }

    /// <summary>
    /// More than two required exits means more doors than a single path step can wire, and ReplaceRooms
    /// handles those separately.
    /// </summary>
    [Test]
    public void RoomWithMoreThanTwoRequiredExits_IsRejected()
    {
        var layout = LayoutWith(ExistingRoom());
        var required = new[]
        {
            Limit(0, 0, Direction.Left), Limit(0, 0, Direction.Right), Limit(0, 0, Direction.Up),
        };
        var busy = Info("Busy", possible: required, required: required);

        Assert.IsEmpty(Find(layout, Catalogue(busy), PathRight(6, 7)));
    }

    /// <summary>
    /// With two required exits one of them has to serve as the entrance, so a room whose required exits all
    /// face the wrong way cannot be used here however many optional doors it has.
    /// </summary>
    [Test]
    public void RoomWithTwoRequiredExitsAndNoneFacingTheEntrance_IsRejected()
    {
        var layout = LayoutWith(ExistingRoom());
        var required = new[] { Limit(0, 0, Direction.Up), Limit(0, 0, Direction.Down) };
        var tunnel = Info("VerticalTunnel",
            possible: new[]
            {
                Limit(0, 0, Direction.Up), Limit(0, 0, Direction.Down),
                Limit(0, 0, Direction.Left), Limit(0, 0, Direction.Right),
            },
            required: required);

        Assert.IsEmpty(Find(layout, Catalogue(tunnel), PathRight(6, 7)));
    }

    [Test]
    public void PlacementBlockedByAnExistingRoom_IsRejected()
    {
        //something already occupies the cell the new room would take
        var layout = LayoutWith(ExistingRoom(), new RoomAbstract(Info("Blocker"), NewRoomCell));

        Assert.IsEmpty(Find(layout, Catalogue(Corridor()), PathRight(6, 7)));
    }

    /// <summary>
    /// The exit may land on a cell that already holds a room, but only if the caller listed that room as one
    /// the path is allowed to join onto.
    /// </summary>
    [Test]
    public void ExitOntoAnUnpermittedRoom_IsRejected()
    {
        var occupant = new RoomAbstract(Info("Occupant", possible: new[] { Limit(0, 0, Direction.Left) }),
            new Int2D(7, 5));
        var layout = LayoutWith(ExistingRoom(), occupant);

        var candidates = Find(layout, Catalogue(Corridor()), PathRight(6, 7));

        Assert.IsEmpty(candidates, "{7,5} is occupied and permittedRooms is empty");
    }

    [Test]
    public void ExitOntoAPermittedRoomThatCanReceiveIt_IsAccepted()
    {
        var occupant = new RoomAbstract(Info("Occupant", possible: new[] { Limit(0, 0, Direction.Left) }),
            new Int2D(7, 5));
        var layout = LayoutWith(ExistingRoom(), occupant);

        var candidates = Find(layout, Catalogue(Corridor()), PathRight(6, 7),
            permittedRooms: new List<RoomAbstract> { occupant });

        Assert.AreEqual(1, candidates.Count);
        Assert.AreEqual(Direction.Right, candidates[0].exit.direction);
    }

    /// <summary>
    /// Permitted is not enough on its own - the room on the far side has to have an authored door facing
    /// back, or there would be nothing to connect to.
    /// </summary>
    [Test]
    public void ExitOntoAPermittedRoomWithNoDoorFacingBack_IsRejected()
    {
        var occupant = new RoomAbstract(Info("Sealed", possible: new[] { Limit(0, 0, Direction.Up) }),
            new Int2D(7, 5));
        var layout = LayoutWith(ExistingRoom(), occupant);

        var candidates = Find(layout, Catalogue(Corridor()), PathRight(6, 7),
            permittedRooms: new List<RoomAbstract> { occupant });

        Assert.IsEmpty(candidates);
    }

    // ---- it only looks ---------------------------------------------------------------------------

    /// <summary>
    /// The whole point of taking a RoomGrid: shortlisting is a read. The trial placements come back as
    /// candidates and the grid is untouched until the caller commits to one.
    /// </summary>
    [Test]
    public void DoesNotPlaceAnythingOnTheGrid()
    {
        var layout = LayoutWith(ExistingRoom());
        var roomsBefore = layout.roomAbstracts.Count;

        var candidates = Find(layout, Catalogue(Corridor()), PathRight(6, 7));

        Assert.AreEqual(1, candidates.Count);
        Assert.AreEqual(roomsBefore, layout.roomAbstracts.Count, "no room was added");
        Assert.IsNull(layout.grid.RoomAt(NewRoomCell), "the candidate's cell is still empty");
    }

    [Test]
    public void DoesNotMutateThePathItWasGiven()
    {
        var layout = LayoutWith(ExistingRoom());
        var path = PathRight(6, 7);
        var before = path.ToList();

        Find(layout, Catalogue(Corridor()), path);

        CollectionAssert.AreEqual(before, path);
    }
}
