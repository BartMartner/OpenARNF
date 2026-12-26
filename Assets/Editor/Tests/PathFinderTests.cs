using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MegaBeast.Tests.LayoutGeneration
{
    /// <summary>
    /// EditMode tests for <see cref="PathFinder"/>.
    ///
    /// Tests whose name ends in "CurrentBehaviour" pin down behaviour that looks unintended
    /// (crashes on out-of-range input, an unreachable movement-cost branch). They are here so the
    /// behaviour is visible and so a deliberate fix shows up as a failing test rather than a
    /// silent change.
    /// </summary>
    [TestFixture]
    public class PathFinderTests
    {
        private const float Tolerance = 0.0001f;
        private static readonly float Diagonal = Mathf.Sqrt(2f);

        private static readonly Func<RoomAbstract, Int2D, bool> AllowAll = (room, position) => true;

        #region Helpers

        private static RoomLayout NewLayout(int width = 10, int height = 10)
        {
            var layout = new RoomLayout();
            layout.Initialize(width, height, 0, 0);
            return layout;
        }

        /// <summary>
        /// Adds a room whose exits all sit on local position (0,0). For a 1x1 room that means each
        /// exit targets <paramref name="gridPosition"/> offset one step in its direction.
        /// </summary>
        private static RoomAbstract AddRoom(RoomLayout layout, Int2D gridPosition, params Direction[] exitDirections)
        {
            return AddRoom(layout, gridPosition, new Int2D(1, 1), exitDirections);
        }

        private static RoomAbstract AddRoom(RoomLayout layout, Int2D gridPosition, Int2D size,
            params Direction[] exitDirections)
        {
            var roomInfo = new RoomInfo
            {
                sceneName = "TestRoom" + gridPosition,
                size = size,
            };

            foreach (var direction in exitDirections)
            {
                roomInfo.possibleExits.Add(new ExitLimitations
                {
                    localGridPosition = new Int2D(0, 0),
                    direction = direction,
                });
            }

            return layout.Add(new RoomAbstract(roomInfo, gridPosition), 0);
        }

        /// <summary>Fills a whole column with exitless 1x1 rooms, skipping <paramref name="gapYs"/>.</summary>
        private static void AddWallOfRooms(RoomLayout layout, int x, params int[] gapYs)
        {
            for (var y = 0; y < layout.height; y++)
            {
                if (gapYs.Contains(y)) continue;
                AddRoom(layout, new Int2D(x, y));
            }
        }

        /// <summary>Mirrors the node map GetPath builds internally.</summary>
        private static AStarNode[,] BuildNodeMap(RoomLayout layout, Func<RoomAbstract, Int2D, bool> validate)
        {
            var nodeMap = new AStarNode[layout.width, layout.height];

            for (var y = 0; y < layout.height; y++)
            {
                for (var x = 0; x < layout.width; x++)
                {
                    var gridPosition = new Int2D(x, y);
                    var room = layout.GetRoomAtPositon(gridPosition);
                    nodeMap[x, y] = new AStarNode
                    {
                        position = gridPosition,
                        traversable = room == null || (validate != null && validate(room, gridPosition)),
                    };
                }
            }

            return nodeMap;
        }

        /// <summary>
        /// PathFinder caches the layout and the in/out modifier in private fields that only GetPath
        /// assigns, so ProcessAdjacentNodes and CompareNode can only be called after a GetPath call.
        /// A search whose start equals its end returns on the first loop iteration, so this is cheap.
        /// </summary>
        private static PathFinder PrimedPathFinder(RoomLayout layout, float inOrOutMod = 1f)
        {
            var emptyPosition = new Int2D(1, 1);
            Assert.IsNull(layout.GetRoomAtPositon(emptyPosition),
                "priming position must be free of rooms so the priming search cannot fail");

            var pathFinder = new PathFinder();
            var primingPath = pathFinder.GetPath(layout, emptyPosition, emptyPosition, AllowAll, inOrOutMod);
            Assert.IsNotNull(primingPath, "priming GetPath call did not return a path");

            return pathFinder;
        }

        private static Int2D[] PositionsOf(IEnumerable<AStarNode> nodes)
        {
            return nodes.Select(n => n.position).ToArray();
        }

        /// <summary>
        /// Every step of a returned path must be a single orthogonal move: GetPath inserts a corner
        /// whenever two consecutive nodes are diagonal neighbours.
        /// </summary>
        private static void AssertOrthogonallyContiguous(List<Int2D> path)
        {
            for (var i = 1; i < path.Count; i++)
            {
                Assert.AreEqual(1, Int2D.ManhattanDistance(path[i - 1], path[i]),
                    "step " + path[i - 1] + " -> " + path[i] + " is not a single orthogonal move");
            }
        }

        #endregion

        #region GetPath - open layout

        [Test]
        public void GetPath_StartEqualsEnd_ReturnsSinglePosition()
        {
            var layout = NewLayout();
            var position = new Int2D(3, 3);

            var path = new PathFinder().GetPath(layout, position, position, null);

            CollectionAssert.AreEqual(new[] { position }, path);
        }

        [Test]
        public void GetPath_StraightCorridor_ReturnsShortestPath()
        {
            var layout = NewLayout();

            var path = new PathFinder().GetPath(layout, new Int2D(2, 2), new Int2D(5, 2), null);

            CollectionAssert.AreEqual(
                new[] { new Int2D(2, 2), new Int2D(3, 2), new Int2D(4, 2), new Int2D(5, 2) },
                path);
        }

        [Test]
        public void GetPath_DiagonalTarget_ReturnsContiguousPathWithCornersFilledIn()
        {
            var layout = NewLayout();
            var start = new Int2D(2, 2);
            var end = new Int2D(7, 7);

            var path = new PathFinder().GetPath(layout, start, end, null);

            Assert.IsNotNull(path);
            Assert.AreEqual(start, path.First());
            Assert.AreEqual(end, path.Last());
            AssertOrthogonallyContiguous(path);
        }

        // Every cell of the grid is searchable, including all four edges and corners.
        [TestCase(9, 5, TestName = "GetPath_ReachesRightHandColumn")]
        [TestCase(0, 5, TestName = "GetPath_ReachesLeftHandColumn")]
        [TestCase(5, 0, TestName = "GetPath_ReachesBottomRow")]
        [TestCase(5, 9, TestName = "GetPath_ReachesTopRow")]
        [TestCase(0, 0, TestName = "GetPath_ReachesBottomLeftCorner")]
        [TestCase(9, 9, TestName = "GetPath_ReachesTopRightCorner")]
        public void GetPath_ReachesDestinationsOnTheGridEdges(int endX, int endY)
        {
            var layout = NewLayout();
            var start = new Int2D(2, 5);
            var end = new Int2D(endX, endY);

            var path = new PathFinder().GetPath(layout, start, end, null);

            Assert.IsNotNull(path);
            Assert.AreEqual(start, path.First());
            Assert.AreEqual(end, path.Last());
            AssertOrthogonallyContiguous(path);
        }

        [Test]
        public void GetPath_ThrowsWhenEndIsOutsideTheLayout_CurrentBehaviour()
        {
            var layout = NewLayout();

            Assert.Throws<NullReferenceException>(
                () => new PathFinder().GetPath(layout, new Int2D(2, 2), new Int2D(20, 20), null));
        }

        [Test]
        public void GetPath_ThrowsWhenStartIsOutsideTheLayout_CurrentBehaviour()
        {
            var layout = NewLayout();

            Assert.Throws<NullReferenceException>(
                () => new PathFinder().GetPath(layout, new Int2D(20, 20), new Int2D(2, 2), null));
        }

        #endregion

        #region GetPath - rooms as obstacles

        [Test]
        public void GetPath_ReturnsNull_WhenEndIsWalledOff()
        {
            var layout = NewLayout();
            AddWallOfRooms(layout, 5);

            var path = new PathFinder().GetPath(layout, new Int2D(2, 5), new Int2D(8, 5), null);

            Assert.IsNull(path);
        }

        [Test]
        public void GetPath_RoutesThroughTheOnlyGapInAWall()
        {
            var layout = NewLayout();
            var gap = new Int2D(5, 3);
            AddWallOfRooms(layout, gap.x, gap.y);
            var start = new Int2D(2, 5);
            var end = new Int2D(8, 5);

            var path = new PathFinder().GetPath(layout, start, end, null);

            Assert.IsNotNull(path);
            Assert.AreEqual(start, path.First());
            Assert.AreEqual(end, path.Last());
            CollectionAssert.Contains(path, gap);
            AssertOrthogonallyContiguous(path);
        }

        [Test]
        public void GetPath_NullValidate_TreatsEveryRoomAsBlocked()
        {
            var layout = NewLayout();
            var roomPosition = new Int2D(5, 5);
            AddRoom(layout, roomPosition, Direction.Left, Direction.Right);

            var path = new PathFinder().GetPath(layout, new Int2D(2, 5), new Int2D(8, 5), null);

            Assert.IsNotNull(path);
            CollectionAssert.DoesNotContain(path, roomPosition);
            foreach (var position in path)
            {
                Assert.IsNull(layout.GetRoomAtPositon(position),
                    "path stepped onto room position " + position);
            }
        }

        [Test]
        public void GetPath_ValidatedRoomWithMatchingExits_IsRoutedThrough()
        {
            var layout = NewLayout();
            AddRoom(layout, new Int2D(5, 5), Direction.Left, Direction.Right);

            var path = new PathFinder().GetPath(layout, new Int2D(2, 5), new Int2D(8, 5), AllowAll);

            CollectionAssert.AreEqual(
                new[]
                {
                    new Int2D(2, 5), new Int2D(3, 5), new Int2D(4, 5), new Int2D(5, 5),
                    new Int2D(6, 5), new Int2D(7, 5), new Int2D(8, 5)
                },
                path);
        }

        [Test]
        public void GetPath_HighInOrOutMod_RoutesAroundRoomInsteadOfThroughIt()
        {
            var layout = NewLayout();
            var roomPosition = new Int2D(5, 5);
            AddRoom(layout, roomPosition, Direction.Left, Direction.Right);
            var start = new Int2D(2, 5);
            var end = new Int2D(8, 5);

            var path = new PathFinder().GetPath(layout, start, end, AllowAll, 10f);

            Assert.IsNotNull(path);
            Assert.AreEqual(start, path.First());
            Assert.AreEqual(end, path.Last());
            CollectionAssert.DoesNotContain(path, roomPosition);
            AssertOrthogonallyContiguous(path);
        }

        [Test]
        public void GetPath_RoomWithoutAnExitTowardsTheCorridor_IsNotRoutedThrough()
        {
            var layout = NewLayout();
            var roomPosition = new Int2D(5, 5);
            AddRoom(layout, roomPosition, Direction.Up);

            var path = new PathFinder().GetPath(layout, new Int2D(2, 5), new Int2D(8, 5), AllowAll);

            Assert.IsNotNull(path);
            CollectionAssert.DoesNotContain(path, roomPosition);
        }

        [Test]
        public void GetPath_InvokesValidateOnceForEveryGridPositionCoveredByARoom()
        {
            var layout = NewLayout();
            var room = AddRoom(layout, new Int2D(5, 6), new Int2D(2, 2));
            var calls = new List<KeyValuePair<RoomAbstract, Int2D>>();

            new PathFinder().GetPath(layout, new Int2D(2, 2), new Int2D(3, 2), (r, p) =>
            {
                calls.Add(new KeyValuePair<RoomAbstract, Int2D>(r, p));
                return true;
            });

            CollectionAssert.AreEquivalent(
                new[] { new Int2D(5, 6), new Int2D(6, 6), new Int2D(5, 5), new Int2D(6, 5) },
                calls.Select(c => c.Value).ToArray());
            Assert.IsTrue(calls.All(c => ReferenceEquals(c.Key, room)),
                "validate should always receive the room occupying the position");
        }

        #endregion

        #region ProcessAdjacentNodes

        [Test]
        public void ProcessAdjacentNodes_AddsAllEightNeighbours_WhenNothingBlocks()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[5, 5];
            parent.closed = true; // GetPath closes the current node before expanding it
            var openList = new HashSet<AStarNode>();

            pathFinder.ProcessAdjacentNodes(nodeMap, parent, openList);

            CollectionAssert.AreEquivalent(
                new[]
                {
                    new Int2D(4, 4), new Int2D(5, 4), new Int2D(6, 4),
                    new Int2D(4, 5), new Int2D(6, 5),
                    new Int2D(4, 6), new Int2D(5, 6), new Int2D(6, 6)
                },
                PositionsOf(openList));
        }

        [Test]
        public void ProcessAdjacentNodes_SkipsNonTraversableNeighbours()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[5, 5];
            parent.closed = true;
            nodeMap[6, 5].traversable = false;
            var openList = new HashSet<AStarNode>();

            pathFinder.ProcessAdjacentNodes(nodeMap, parent, openList);

            CollectionAssert.DoesNotContain(PositionsOf(openList), new Int2D(6, 5));
            // (6,4) and (6,6) are diagonals whose shared corner (6,5) is now blocked.
            CollectionAssert.AreEquivalent(
                new[] { new Int2D(4, 4), new Int2D(5, 4), new Int2D(4, 5), new Int2D(4, 6), new Int2D(5, 6) },
                PositionsOf(openList));
        }

        [Test]
        public void ProcessAdjacentNodes_DoesNotReAddOrRewriteNodesAlreadyInTheOpenList()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[5, 5];
            parent.closed = true;

            var alreadyOpen = nodeMap[6, 5];
            var existingParent = nodeMap[7, 7];
            alreadyOpen.parent = existingParent;
            alreadyOpen.generatedMovementCost = 0.5f; // already cheaper than going via parent
            var openList = new HashSet<AStarNode> { alreadyOpen };

            pathFinder.ProcessAdjacentNodes(nodeMap, parent, openList);

            Assert.AreEqual(8, openList.Count, "the already-open node should not be added twice");
            Assert.AreSame(existingParent, alreadyOpen.parent);
            Assert.AreEqual(0.5f, alreadyOpen.generatedMovementCost, Tolerance);
        }

        [Test]
        public void ProcessAdjacentNodes_ExpandsIntoRowZero()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[5, 1];
            parent.closed = true;
            var openList = new HashSet<AStarNode>();

            pathFinder.ProcessAdjacentNodes(nodeMap, parent, openList);

            CollectionAssert.AreEquivalent(
                new[]
                {
                    new Int2D(4, 0), new Int2D(5, 0), new Int2D(6, 0),
                    new Int2D(4, 1), new Int2D(6, 1),
                    new Int2D(4, 2), new Int2D(5, 2), new Int2D(6, 2)
                },
                PositionsOf(openList));
        }

        [Test]
        public void ProcessAdjacentNodes_ExpandsIntoColumnZero()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[1, 5];
            parent.closed = true;
            var openList = new HashSet<AStarNode>();

            pathFinder.ProcessAdjacentNodes(nodeMap, parent, openList);

            CollectionAssert.AreEquivalent(
                new[]
                {
                    new Int2D(0, 4), new Int2D(0, 5), new Int2D(0, 6),
                    new Int2D(1, 4), new Int2D(1, 6),
                    new Int2D(2, 4), new Int2D(2, 5), new Int2D(2, 6)
                },
                PositionsOf(openList));
        }

        [Test]
        public void ProcessAdjacentNodes_ExpandsIntoTheLastRowAndLastColumn()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[8, 8];
            parent.closed = true;
            var openList = new HashSet<AStarNode>();

            pathFinder.ProcessAdjacentNodes(nodeMap, parent, openList);

            CollectionAssert.AreEquivalent(
                new[]
                {
                    new Int2D(7, 7), new Int2D(8, 7), new Int2D(9, 7),
                    new Int2D(7, 8), new Int2D(9, 8),
                    new Int2D(7, 9), new Int2D(8, 9), new Int2D(9, 9)
                },
                PositionsOf(openList));
        }

        [Test]
        public void ProcessAdjacentNodes_ClampsToTheGridAtTheBottomLeftCorner()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[0, 0];
            parent.closed = true;
            var openList = new HashSet<AStarNode>();

            pathFinder.ProcessAdjacentNodes(nodeMap, parent, openList);

            CollectionAssert.AreEquivalent(
                new[] { new Int2D(1, 0), new Int2D(0, 1), new Int2D(1, 1) },
                PositionsOf(openList));
        }

        [Test]
        public void ProcessAdjacentNodes_ClampsToTheGridAtTheTopRightCorner()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[layout.width - 1, layout.height - 1];
            parent.closed = true;
            var openList = new HashSet<AStarNode>();

            pathFinder.ProcessAdjacentNodes(nodeMap, parent, openList);

            CollectionAssert.AreEquivalent(
                new[] { new Int2D(8, 8), new Int2D(9, 8), new Int2D(8, 9) },
                PositionsOf(openList));
        }

        #endregion

        #region CompareNode - traversability and corners

        [Test]
        public void CompareNode_ReturnsFalse_WhenNodeIsNotTraversable()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var node = nodeMap[6, 5];
            node.traversable = false;

            Assert.IsFalse(pathFinder.CompareNode(nodeMap, nodeMap[5, 5], node, false));
            Assert.IsNull(node.parent);
        }

        [Test]
        public void CompareNode_ReturnsFalse_WhenNodeIsClosed()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var node = nodeMap[6, 5];
            node.closed = true;

            Assert.IsFalse(pathFinder.CompareNode(nodeMap, nodeMap[5, 5], node, false));
            Assert.IsNull(node.parent);
        }

        [TestCase(6, 5, TestName = "CompareNode_DiagonalBlockedByHorizontalCorner")]
        [TestCase(5, 6, TestName = "CompareNode_DiagonalBlockedByVerticalCorner")]
        public void CompareNode_ReturnsFalse_WhenADiagonalCornerIsNotTraversable(int cornerX, int cornerY)
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            nodeMap[cornerX, cornerY].traversable = false;

            Assert.IsFalse(pathFinder.CompareNode(nodeMap, nodeMap[5, 5], nodeMap[6, 6], false));
        }

        [Test]
        public void CompareNode_ReturnsFalse_WhenADiagonalCornerIsOccupiedByARoom()
        {
            var layout = NewLayout();
            // Fully connected room, so exits cannot be the reason the move is rejected.
            AddRoom(layout, new Int2D(6, 5), Direction.Up, Direction.Down, Direction.Left, Direction.Right);
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, AllowAll);

            Assert.IsTrue(nodeMap[6, 5].traversable, "validate should have made the room traversable");
            Assert.IsFalse(pathFinder.CompareNode(nodeMap, nodeMap[5, 5], nodeMap[6, 6], false));
        }

        #endregion

        #region CompareNode - room exits

        [Test]
        public void CompareNode_ReturnsFalse_WhenLeavingARoomWithNoExitTowardsTheNode()
        {
            var layout = NewLayout();
            AddRoom(layout, new Int2D(5, 5), Direction.Up);
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, AllowAll);

            Assert.IsFalse(pathFinder.CompareNode(nodeMap, nodeMap[5, 5], nodeMap[6, 5], false));
        }

        [Test]
        public void CompareNode_ReturnsTrue_WhenLeavingARoomThroughAMatchingExit()
        {
            var layout = NewLayout();
            AddRoom(layout, new Int2D(5, 5), Direction.Right);
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, AllowAll);
            var parent = nodeMap[5, 5];
            var node = nodeMap[6, 5];

            Assert.IsTrue(pathFinder.CompareNode(nodeMap, parent, node, false));
            Assert.AreSame(parent, node.parent);
            Assert.AreEqual(1f, node.generatedMovementCost, Tolerance,
                "leaving a room is not discounted or modified");
        }

        [Test]
        public void CompareNode_ReturnsFalse_WhenEnteringARoomWithNoExitTowardsTheParent()
        {
            var layout = NewLayout();
            AddRoom(layout, new Int2D(6, 5), Direction.Up);
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, AllowAll);

            Assert.IsFalse(pathFinder.CompareNode(nodeMap, nodeMap[5, 5], nodeMap[6, 5], false));
        }

        [Test]
        public void CompareNode_ReturnsFalse_WhenOnlyOneOfTwoAdjacentRoomsHasAMatchingExit()
        {
            var layout = NewLayout();
            AddRoom(layout, new Int2D(5, 5), Direction.Right); // targets (6,5)
            AddRoom(layout, new Int2D(6, 5), Direction.Up);    // does not target (5,5)
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, AllowAll);

            Assert.IsFalse(pathFinder.CompareNode(nodeMap, nodeMap[5, 5], nodeMap[6, 5], false));
        }

        [Test]
        public void CompareNode_ReturnsTrue_WhenBothAdjacentRoomsHaveMatchingExits()
        {
            var layout = NewLayout();
            AddRoom(layout, new Int2D(5, 5), Direction.Right); // targets (6,5)
            AddRoom(layout, new Int2D(6, 5), Direction.Left);  // targets (5,5)
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, AllowAll);
            var parent = nodeMap[5, 5];
            var node = nodeMap[6, 5];

            Assert.IsTrue(pathFinder.CompareNode(nodeMap, parent, node, false));
            Assert.AreSame(parent, node.parent);
        }

        #endregion

        #region CompareNode - movement cost

        [Test]
        public void CompareNode_SetsParentAndCosts_OnFirstVisit()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[5, 5];
            parent.generatedMovementCost = 2f;
            var node = nodeMap[6, 5];
            node.heuristicMovementCost = 3;

            Assert.IsTrue(pathFinder.CompareNode(nodeMap, parent, node, false));
            Assert.AreSame(parent, node.parent);
            Assert.AreEqual(3f, node.generatedMovementCost, Tolerance);
            Assert.AreEqual(6f, node.fullCost, Tolerance);
        }

        [Test]
        public void CompareNode_UsesEuclideanDistance_ForDiagonalMoves()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var node = nodeMap[6, 6];

            Assert.IsTrue(pathFinder.CompareNode(nodeMap, nodeMap[5, 5], node, false));
            Assert.AreEqual(Diagonal, node.generatedMovementCost, Tolerance);
        }

        [Test]
        public void CompareNode_MultipliesCostByInOrOutMod_WhenEnteringARoom()
        {
            var layout = NewLayout();
            AddRoom(layout, new Int2D(6, 5), Direction.Left); // targets (5,5)
            var pathFinder = PrimedPathFinder(layout, 3f);
            var nodeMap = BuildNodeMap(layout, AllowAll);
            var node = nodeMap[6, 5];

            Assert.IsTrue(pathFinder.CompareNode(nodeMap, nodeMap[5, 5], node, false));
            Assert.AreEqual(3f, node.generatedMovementCost, Tolerance);
        }

        [Test]
        public void CompareNode_DiscountsOrthogonalMovementWithinTheSameRoom()
        {
            var layout = NewLayout();
            AddRoom(layout, new Int2D(5, 6), new Int2D(2, 2)); // covers (5,6) (6,6) (5,5) (6,5)
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, AllowAll);
            var parent = nodeMap[5, 5];
            var node = nodeMap[6, 5];

            Assert.AreSame(layout.GetRoomAtPositon(parent.position), layout.GetRoomAtPositon(node.position));
            Assert.IsTrue(pathFinder.CompareNode(nodeMap, parent, node, false));
            Assert.AreEqual(0.8f, node.generatedMovementCost, Tolerance);
        }

        // The diagonal branch of the same-room discount (0.5f) is unreachable: a diagonal move inside
        // a room always has both corners inside that room, and the corner check rejects any corner
        // that contains a room.
        [Test]
        public void CompareNode_RejectsDiagonalMovementWithinTheSameRoom_CurrentBehaviour()
        {
            var layout = NewLayout();
            AddRoom(layout, new Int2D(5, 6), new Int2D(2, 2)); // covers (5,6) (6,6) (5,5) (6,5)
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, AllowAll);

            Assert.IsFalse(pathFinder.CompareNode(nodeMap, nodeMap[5, 6], nodeMap[6, 5], false));
        }

        [Test]
        public void CompareNode_KeepsExistingCost_WhenNodeIsInOpenListWithACheaperRoute()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[5, 5];
            parent.generatedMovementCost = 5f;

            var node = nodeMap[6, 5];
            var existingParent = nodeMap[7, 7];
            node.parent = existingParent;
            node.generatedMovementCost = 1f;
            node.fullCost = 1f;

            Assert.IsTrue(pathFinder.CompareNode(nodeMap, parent, node, true));
            Assert.AreSame(existingParent, node.parent);
            Assert.AreEqual(1f, node.generatedMovementCost, Tolerance);
            Assert.AreEqual(1f, node.fullCost, Tolerance);
        }

        [Test]
        public void CompareNode_RewritesParent_WhenNodeIsInOpenListWithAWorseRoute()
        {
            var layout = NewLayout();
            var pathFinder = PrimedPathFinder(layout);
            var nodeMap = BuildNodeMap(layout, null);
            var parent = nodeMap[5, 5];
            parent.generatedMovementCost = 1f;

            var node = nodeMap[6, 5];
            node.parent = nodeMap[7, 7];
            node.generatedMovementCost = 10f;
            node.heuristicMovementCost = 4;

            Assert.IsTrue(pathFinder.CompareNode(nodeMap, parent, node, true));
            Assert.AreSame(parent, node.parent);
            Assert.AreEqual(2f, node.generatedMovementCost, Tolerance);
            Assert.AreEqual(6f, node.fullCost, Tolerance);
        }

        #endregion
    }
}
