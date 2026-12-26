using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// The map maker's editing session: edits, undo and redo, the unsaved state, and files.
/// </summary>
[TestFixture]
public class MapMakerSessionTests
{
    private string _tempFile;

    [TearDown]
    public void TearDown()
    {
        if (_tempFile != null && File.Exists(_tempFile)) File.Delete(_tempFile);
        _tempFile = null;
    }

    /// <summary>A 1x1 room with doors on the given sides, every door open to any damage type.</summary>
    private static RoomInfo Info(string name, params Direction[] doors)
    {
        var info = new RoomInfo
        {
            sceneName = name,
            size = new Int2D(1, 1),
            traversalLimitations = new TraversalLimitations(),
        };

        foreach (var direction in doors)
        {
            info.possibleExits.Add(new ExitLimitations { localGridPosition = Int2D.zero, direction = direction });
        }

        return info;
    }

    private static readonly RoomInfo Left = Info("Left", Direction.Right);
    private static readonly RoomInfo Right = Info("Right", Direction.Left);
    private static readonly RoomInfo Lonely = Info("Lonely", Direction.Up);

    private static MapMakerSession Session()
    {
        var session = new MapMakerSession(new[] { Left, Right, Lonely }, new Dictionary<MajorItem, MajorItemInfo>());
        session.NewLayout(8, 8);
        return session;
    }

    private static ExitLimitations DoorOf(RoomAbstract room, Direction direction) =>
        room.assignedRoomInfo.possibleExits.First(d => d.direction == direction);

    [Test]
    public void ANewSessionIsCleanWithNothingToUndo()
    {
        var session = Session();

        Assert.IsFalse(session.dirty);
        Assert.IsFalse(session.canUndo);
        Assert.IsFalse(session.canRedo);
        Assert.IsNull(session.path);
        Assert.AreEqual(0, session.layout.roomAbstracts.Count);
    }

    [Test]
    public void TheFirstRoomPlacedBecomesTheStartAndIsSelected()
    {
        var session = Session();
        var room = session.PlaceRoom(Left, new Int2D(2, 4));

        Assert.IsNotNull(room);
        Assert.AreEqual(room.gridPosition, session.layout.startingPosition);
        Assert.AreSame(room, session.selected);
        Assert.IsTrue(session.dirty);
    }

    [Test]
    public void PlacingWhereARoomAlreadyIsChangesNothing()
    {
        var session = Session();
        session.PlaceRoom(Left, new Int2D(2, 4));
        var version = session.version;

        Assert.IsNull(session.PlaceRoom(Right, new Int2D(2, 4)));
        Assert.AreEqual(1, session.layout.roomAbstracts.Count);
        Assert.AreEqual(version, session.version);
    }

    [Test]
    public void UndoAndRedoStepThroughEdits()
    {
        var session = Session();
        session.PlaceRoom(Left, new Int2D(2, 4));
        session.PlaceRoom(Right, new Int2D(3, 4));

        session.Undo();
        Assert.AreEqual(1, session.layout.roomAbstracts.Count);
        Assert.IsTrue(session.canRedo);

        session.Undo();
        Assert.AreEqual(0, session.layout.roomAbstracts.Count);
        Assert.IsFalse(session.canUndo);

        session.Redo();
        session.Redo();
        Assert.AreEqual(2, session.layout.roomAbstracts.Count);
        Assert.IsFalse(session.canRedo);
    }

    [Test]
    public void UndoneRoomsComeBackBoundToTheCatalogue()
    {
        var session = Session();
        session.PlaceRoom(Left, new Int2D(2, 4));
        session.PlaceRoom(Right, new Int2D(3, 4));
        session.Undo();

        Assert.AreSame(Left, session.layout.roomAbstracts.Single().assignedRoomInfo);
    }

    [Test]
    public void ANewEditClearsRedo()
    {
        var session = Session();
        session.PlaceRoom(Left, new Int2D(2, 4));
        session.Undo();
        session.PlaceRoom(Right, new Int2D(5, 5));

        Assert.IsFalse(session.canRedo);
    }

    [Test]
    public void UndoKeepsOnlyTheMostRecentSteps()
    {
        var session = Session();
        var room = session.PlaceRoom(Left, new Int2D(0, 0));
        for (var i = 0; i < MapMakerSession.MaxUndo + 5; i++)
        {
            session.MoveRoom(room, new Int2D(i % 2 == 0 ? 1 : 0, 0));
        }

        var undone = 0;
        while (session.canUndo)
        {
            session.Undo();
            undone++;
        }

        Assert.AreEqual(MapMakerSession.MaxUndo, undone);
    }

    [Test]
    public void ClickingAnOpenDoorJoinsItToTheDoorFacingIt()
    {
        var session = Session();
        var left = session.PlaceRoom(Left, new Int2D(2, 4));
        var right = session.PlaceRoom(Right, new Int2D(3, 4));

        Assert.IsTrue(session.ClickDoor(left, DoorOf(left, Direction.Right), out var reason), reason);
        Assert.AreEqual(1, left.exits.Count);
        Assert.AreEqual(1, right.exits.Count);
        Assert.AreSame(left.exits[0], session.selectedExit);

        session.Undo();
        Assert.AreEqual(0, session.layout.roomAbstracts.Sum(r => r.exits.Count), "joining is one undo step");
    }

    [Test]
    public void ClickingAJoinedDoorSelectsItWithoutAnEdit()
    {
        var session = Session();
        var left = session.PlaceRoom(Left, new Int2D(2, 4));
        session.PlaceRoom(Right, new Int2D(3, 4));
        session.ClickDoor(left, DoorOf(left, Direction.Right), out _);
        session.selectedExit = null;
        var version = session.version;

        Assert.IsTrue(session.ClickDoor(left, DoorOf(left, Direction.Right), out _));
        Assert.AreSame(left.exits[0], session.selectedExit);
        Assert.AreEqual(version, session.version);
    }

    [Test]
    public void ClickingADoorWithNothingFacingItSaysWhyAndChangesNothing()
    {
        var session = Session();
        var lonely = session.PlaceRoom(Lonely, new Int2D(2, 4));
        var version = session.version;

        Assert.IsFalse(session.ClickDoor(lonely, DoorOf(lonely, Direction.Up), out var reason));
        Assert.IsFalse(string.IsNullOrEmpty(reason));
        Assert.AreEqual(version, session.version);

        session.Undo();
        Assert.AreEqual(0, session.layout.roomAbstracts.Count, "the only undo step is the placement");
    }

    [Test]
    public void DeletingTheSelectedRoomClearsTheSelection()
    {
        var session = Session();
        var room = session.PlaceRoom(Left, new Int2D(2, 4));
        session.DeleteRoom(room);

        Assert.IsNull(session.selected);
        Assert.AreEqual(0, session.layout.roomAbstracts.Count);
    }

    [Test]
    public void MovingOntoAnotherRoomIsRefused()
    {
        var session = Session();
        var left = session.PlaceRoom(Left, new Int2D(2, 4));
        session.PlaceRoom(Right, new Int2D(3, 4));

        Assert.IsFalse(session.MoveRoom(left, new Int2D(3, 4)));
        Assert.AreEqual(new Int2D(2, 4), left.gridPosition);
        Assert.IsTrue(session.MoveRoom(left, new Int2D(2, 5)));
    }

    [Test]
    public void ConnectingARoomToItselfLeavesTheLayoutAsItWas()
    {
        var session = Session();
        var room = session.PlaceRoom(Left, new Int2D(2, 4));
        var before = MapMakerSession.Serialize(session.layout);

        var result = session.Connect(room, room, 1);

        Assert.AreEqual(LayoutPathFilling.ConnectResult.AlreadyConnected, result);
        Assert.AreEqual(before, MapMakerSession.Serialize(session.layout));
    }

    [Test]
    public void SavingThenLoadingRoundTripsTheMap()
    {
        _tempFile = Path.Combine(Path.GetTempPath(), "MapMakerSessionTests.json");
        var session = Session();
        session.PlaceRoom(Left, new Int2D(2, 4));
        session.PlaceRoom(Right, new Int2D(3, 4));

        session.Save(_tempFile);
        Assert.IsFalse(session.dirty);
        Assert.AreEqual(_tempFile, session.path);

        var reopened = Session();
        Assert.IsTrue(reopened.Load(_tempFile, out var missing, out var error), error);
        Assert.AreEqual(0, missing);
        Assert.IsFalse(reopened.dirty);
        Assert.IsFalse(reopened.canUndo);
        CollectionAssert.AreEquivalent(new[] { Left, Right },
            reopened.layout.roomAbstracts.Select(r => r.assignedRoomInfo));
    }

    [Test]
    public void LoadingCountsRoomsTheCatalogueNoLongerHas()
    {
        _tempFile = Path.Combine(Path.GetTempPath(), "MapMakerSessionTests.json");
        var session = Session();
        session.PlaceRoom(Left, new Int2D(2, 4));
        session.Save(_tempFile);

        var withoutLeft = new MapMakerSession(new[] { Right }, new Dictionary<MajorItem, MajorItemInfo>());
        Assert.IsTrue(withoutLeft.Load(_tempFile, out var missing, out _));
        Assert.AreEqual(1, missing);
    }

    [Test]
    public void ALoadThatFailsKeepsTheCurrentMap()
    {
        _tempFile = Path.Combine(Path.GetTempPath(), "MapMakerSessionTests.json");
        File.WriteAllText(_tempFile, "not json");
        var session = Session();
        session.PlaceRoom(Left, new Int2D(2, 4));

        Assert.IsFalse(session.Load(_tempFile, out _, out var error));
        Assert.IsNotNull(error);
        Assert.AreEqual(1, session.layout.roomAbstracts.Count);
    }

    [Test]
    public void ReplacingAPlacedItemSwapsItInItsRoom()
    {
        var session = Session();
        var room = session.PlaceRoom(Left, new Int2D(2, 4));
        session.Edit(() => room.majorItem = MajorItem.Dash);
        session.EditItemOrder(o => o.AddRange(new[] { MajorItem.Dash, MajorItem.Slide }));

        session.ReplaceOrderItem(0, MajorItem.UpDog);

        CollectionAssert.AreEqual(new[] { MajorItem.UpDog, MajorItem.Slide }, session.layout.itemOrder);
        Assert.AreEqual(MajorItem.UpDog, room.majorItem);
    }

    [Test]
    public void ReplacingWithAnItemAlreadyInTheOrderSwapsBothSlotsAndRooms()
    {
        var session = Session();
        var dashRoom = session.PlaceRoom(Left, new Int2D(2, 4));
        var slideRoom = session.PlaceRoom(Right, new Int2D(5, 4));
        session.Edit(() =>
        {
            dashRoom.majorItem = MajorItem.Dash;
            slideRoom.majorItem = MajorItem.Slide;
        });
        session.EditItemOrder(o => o.AddRange(new[] { MajorItem.Dash, MajorItem.Slide }));

        session.ReplaceOrderItem(0, MajorItem.Slide);

        CollectionAssert.AreEqual(new[] { MajorItem.Slide, MajorItem.Dash }, session.layout.itemOrder);
        Assert.AreEqual(MajorItem.Slide, dashRoom.majorItem);
        Assert.AreEqual(MajorItem.Dash, slideRoom.majorItem);

        session.Undo();
        CollectionAssert.AreEqual(new[] { MajorItem.Dash, MajorItem.Slide }, session.layout.itemOrder);
        Assert.AreEqual(MajorItem.Dash, session.layout.roomAbstracts.First(r => r.gridPosition == new Int2D(2, 4)).majorItem);
    }

    [Test]
    public void ReplacingAnUnplacedItemTouchesNoRoom()
    {
        var session = Session();
        var room = session.PlaceRoom(Left, new Int2D(2, 4));
        session.EditItemOrder(o => o.Add(MajorItem.Dash));

        session.ReplaceOrderItem(0, MajorItem.Slide);

        CollectionAssert.AreEqual(new[] { MajorItem.Slide }, session.layout.itemOrder);
        Assert.AreEqual(MajorItem.None, room.majorItem);
    }
}
