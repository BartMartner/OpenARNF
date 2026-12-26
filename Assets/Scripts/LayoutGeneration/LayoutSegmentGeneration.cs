using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Runtime.CompilerServices;

/// <summary>
/// Builds one environment's segment of a layout - its hub path, branch rooms, spokes, linking paths and
/// save room - and connects segments to each other.
/// </summary>
public static class LayoutSegmentGeneration
{
    public static IEnumerable<bool> ConnectSegments(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer, SegmentConnection connection)
    {
        var segments = layout.pattern.segments;
        var segment1 = segments[connection.from];
        var segment2 = segments[connection.to];

        var s1Key = segment1.id + segment2.environmentType.ToString();
        var s2Key = segment2.id + segment1.environmentType.ToString();

        var startRoom = layout.roomAbstracts[layout.connectorBranches[s1Key]];
        var endRoom = layout.roomAbstracts[layout.connectorBranches[s2Key]];
        var connectCapabilities = layout.traversalCapabilities[segment2.minCapabilitiesIndex];
        var roomsToConnect = new List<RoomAbstract> { startRoom };
        var validEnvs = new HashSet<EnvironmentType>
            { startRoom.assignedRoomInfo.environmentType, endRoom.assignedRoomInfo.environmentType };

        //code for transition rooms
        var transitionRooms = roomInfos[segment1.environmentType].transitionRoomInfos.FindAll(r =>
            r.transitionsTo == segment2.environmentType && r.transitionStartDirection == connection.direction);
        if (transitionRooms.Count == 0) //check for the inverse
        {
            transitionRooms = roomInfos[segment2.environmentType].transitionRoomInfos.FindAll(r =>
                r.transitionsTo == segment1.environmentType &&
                r.transitionStartDirection == connection.direction.Opposite());
        }

        var transitionRoomFound = false;

        if (transitionRooms.Count > 0)
        {
            var pathFinder = new PathFinder();
            var s = startRoom.GetClosestGlobalPositionWithExit(endRoom.gridCenter);
            var e = endRoom.GetClosestGlobalPositionWithExit(startRoom.gridCenter);
            var fullPath = pathFinder.GetPath(layout, s, e,
                (room, pos) => room.PathValidate(pos, layout.grid, startRoom, endRoom) &&
                               validEnvs.Contains(room.assignedRoomInfo.environmentType), 1.5f);

            if (fullPath == null || fullPath.Count == 0)
            {
                layout.LogError("Path Finder could path between start " + startRoom.gridPosition + " and end " +
                                endRoom.gridPosition + " to place transition room! Restarting!");
                yield return false;
                yield break;
            }

            var position = fullPath[(int)Mathf.Lerp(0, fullPath.Count, 0.5f)];
            var info = random.Pick(transitionRooms);

            var direction = (endRoom.gridCenter - startRoom.gridCenter).Vector2().normalized;
            //var direction = info.transitionStartDirection.ToVector2();
            //var vertical = Mathf.Abs(direction.y) > Mathf.Abs(direction.x);
            var vertical = !info.transitionStartDirection.isHorizontal();

            var boundary = new Rect();
            var startBounds = startRoom.gridBounds;
            var endBounds = endRoom.gridBounds;
            if (vertical)
            {
                boundary.xMin = layout.environmentLimits[segment1.environmentType].xMin;
                boundary.xMax = layout.environmentLimits[segment1.environmentType].xMax;
                boundary.yMin = startBounds.yMin < endBounds.yMin ? startBounds.yMin : endBounds.yMin;
                boundary.yMax = startBounds.yMax > endBounds.yMax ? startBounds.yMax : endBounds.yMax;
            }
            else
            {
                boundary.xMin = startBounds.xMin < endBounds.xMin ? startBounds.xMin : endBounds.xMin;
                boundary.xMax = startBounds.xMax > endBounds.xMax ? startBounds.xMax : endBounds.xMax;
                boundary.yMin = layout.environmentLimits[segment1.environmentType].yMin;
                boundary.yMax = layout.environmentLimits[segment1.environmentType].yMax;
            }

            var buffer = Buffer2D.zero;
            if (connectCapabilities.lastGainedAffordance.minEffectiveJumpHeight > Constants.startingMaxJumpHeight)
            {
                if (vertical)
                {
                    if (startRoom.gridPosition.y > endRoom.gridPosition.y)
                    {
                        buffer.top = 2;
                    }
                    else
                    {
                        buffer.bottom = 2;
                    }
                }
                else if (startRoom.gridPosition.x < endRoom.gridPosition.x)
                {
                    buffer.left = 1;
                }
                else
                {
                    buffer.right = 1;
                }
            }

            var rect = info.GetRectAtGridPosition(position);
            if (layout.MovePositionAwayFromRooms(ref rect, buffer, direction, boundary))
            {
                position = Int2D.GetRoomPosFromRect(rect);
            }

            if (!layout.ValidRoomPlacement(position, info.size))
            {
                layout.LogError("ConnectSegments couldn't place transition room! Restarting!");
                yield return false;
                yield break;
            }

            var transitionRoom = layout.Add(new RoomAbstract(info, position), random.ZeroToMaxInt());
            transitionRoom.expectedCapabilitiesIndex = segment2.minCapabilitiesIndex;
            roomsToConnect.Add(transitionRoom);
            transitionRoomFound = true;
            yield return true;
        }

        roomsToConnect.Add(endRoom);

        yield return true;

        for (var r = 0; r < roomsToConnect.Count - 1; r++)
        {
            var start = roomsToConnect[r];
            var end = roomsToConnect[r + 1];
            var startPathWithLock = layout.traversalItemsAdded > 0 && start == startRoom;
            var env = transitionRoomFound ? end.assignedRoomInfo.environmentType : segment1.environmentType;
            var pathfinder = new PathFinder();
            var endToRight = end.gridPosition.x > start.gridPosition.x;

            Int2D s;
            if (start.assignedRoomInfo.roomType == RoomType.TransitionRoom &&
                end.assignedRoomInfo.transitionStartDirection == Direction.Down)
            {
                var b = start.gridBounds;
                s = start.GetClosestGlobalPositionWithExit(new Int2D((int)(endToRight ? b.max.x : b.min.x),
                    (int)b.min.y));
            }
            else
            {
                s = start.GetClosestGlobalPositionWithExit(end.gridCenter);
            }

            Int2D e;
            if (end.assignedRoomInfo.roomType == RoomType.TransitionRoom &&
                end.assignedRoomInfo.transitionStartDirection == Direction.Down)
            {
                var b = end.gridBounds;
                e = end.GetClosestGlobalPositionWithExit(new Int2D((int)(endToRight ? b.min.x : b.max.x),
                    (int)b.max.y));
            }
            else
            {
                e = end.GetClosestGlobalPositionWithExit(s);
            }

            //Don't allow the path to cross back through the pre transition room environment.
            var validEnv =
                r == 0 ? startRoom.assignedRoomInfo.environmentType : endRoom.assignedRoomInfo.environmentType;

            var path = pathfinder.GetPath(layout, s, e, (room, pos) =>
                room.PathValidate(pos, layout.grid, start, end) &&
                (room == start || room == end ||
                 room.assignedRoomInfo.environmentType ==
                 validEnv));
            observer.OnPathComputed(path);
            if (path == null || path.Count == 0)
            {
                layout.LogError("PathFinder failed to find path between " + start.roomID + " and " + end.roomID);
                yield return false;
                yield break;
            }

            yield return true;

            layout.grid.ConvolutePath(random, path, layout.environmentLimits[env]);
            yield return true;

            foreach (var step in LayoutPathFilling.AddRoomsToPath(layout, random, roomInfos, observer, path, env, connectCapabilities, startPathWithLock))
            {
                if (step != PathStep.Continue)
                {
                    layout.LogError("AddRoomsToPath failed." + LayoutPathFilling.Explain(step));
                    yield return false;
                    yield break;
                }

                yield return true;
            }
        }
    }

    public static void SetupLayoutGenerationSegment(MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, string password, LayoutGenerationSegment segment,
        LayoutGenerationSegment lastSegment, TraversalCapabilities startingAbilities)
    {
        if (segment.sourcePosition != Int2D.negOne)
        {
            RoomInfo sourceInfo;
            if (segment.sourceIsEnvironmentStart || segment.sourceIsStartingRoom)
            {
                var list = roomInfos[segment.environmentType].startingRoomInfos
                    .Where(r => r.transitionStartDirection == segment.startingRoomDirection).ToList();
                if (list.Count == 0)
                {
                    Debug.LogError(
                        "Env type " + segment.environmentType + " had no starting rooms: " + password);
                }

                sourceInfo = random.Pick(list);
            }
            else
            {
                var list = roomInfos[segment.environmentType].generalRoomInfos.Where(r =>
                    r.SuitableBranchingRoom(startingAbilities) &&
                    r.transitionStartDirection == segment.startingRoomDirection).ToList();
                sourceInfo = random.Pick(list);
            }

            segment.sourceRoom = new RoomAbstract(sourceInfo, segment.sourcePosition)
            {
                isEnvironmentStart = segment.sourceIsEnvironmentStart,
                isStartingRoom = segment.sourceIsStartingRoom
            };
        }

        if (segment.branchRoomsNeeded < 0)
        {
            segment.CalculateBranchesNeeded();
        }

        if (segment.sourceRoom == null && lastSegment != null)
        {
            segment.sourceRoom = lastSegment.finalBranch;
        }
    }

    /// <summary>
    /// Carries the environment start room back out of <see cref="PlaceEnvironmentStartRoom"/>.
    /// </summary>
    private sealed class EnvironmentStartResult
    {
        public RoomAbstract room;
    }

    /// <summary>
    /// Places the room a new environment starts in, as close to the previous environment as its bounds
    /// allow, and paths to it from the segment's source room.
    /// </summary>
    /// <returns>
    /// One value per step; a single false means the start room could not be placed or reached, and the
    /// segment cannot continue.
    /// </returns>
    private static IEnumerable<bool> PlaceEnvironmentStartRoom(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer, LayoutGenerationSegment segment,
        RoomLists roomList,
        TraversalCapabilities currentCapabilities, RoomAbstract currentPathStart, EnvironmentStartResult result)
    {
        if (segment.hubDirectionDeviation != 0)
        {
            segment.hubDirection = random.ZAngle(-segment.hubDirectionDeviation, segment.hubDirectionDeviation) *
                                   segment.hubDirection;
        }

        var entranceCapabilities = layout.traversalCapabilities.Last();

        RoomAbstract newStart;

        //place the starting room in the closest space that is in the appropriate environment.
        var startingEnv = currentPathStart.assignedRoomInfo.environmentType;
        var oldEnvBounds = layout.environmentLimits[startingEnv];
        var newEnvBounds = layout.environmentLimits[segment.environmentType];

        //find the closest point in the new environment to the currentPath Start
        var closestPointInBounds = currentPathStart.GetClosestGridPositionInBounds(newEnvBounds);

        var validStarts = roomList.startingRoomInfos.Where(r => r.transitionsTo == startingEnv).ToList();
        var roomInfo = random.Pick(validStarts);
        var rect = roomInfo.GetRectAtGridPosition(closestPointInBounds);
        if (!layout.MovePositionAwayFromRooms(ref rect, Buffer2D.zero,
                (newEnvBounds.center - oldEnvBounds.center).normalized,
                layout.environmentLimits[segment.environmentType]))
        {
            layout.LogError(segment.environmentType +
                            " Starting Room position could not be placed far enough from other rooms!");
            yield return false;
            yield break;
        }

        closestPointInBounds = Int2D.GetRoomPosFromRect(rect);

        //create starting room and add it to layout at closest position
        if (layout.ValidRoomPlacement(closestPointInBounds, roomInfo.size))
        {
            newStart = layout.Add(new RoomAbstract(roomInfo, closestPointInBounds), random.ZeroToMaxInt());
            newStart.expectedCapabilitiesIndex = layout.traversalCapabilities.IndexOf(currentCapabilities);
        }
        else
        {
            layout.LogError("Couldn't place starting room! (layout.ValidRoomPlacement failed)");
            layout.LogError("Starting room could not be placed at" + closestPointInBounds);
            yield return false;
            yield break;
        }

        var pathFinder = new PathFinder();
        var newStartEntrance =
            newStart.assignedRoomInfo.possibleExits.First(ex =>
                ex.toExit.CapabilitesSufficient(entranceCapabilities));
        var e = newStart.GetGridPosition(newStartEntrance.localGridPosition);
        var s = currentPathStart.GetClosestGlobalPositionWithExit(e);

        var start = currentPathStart;

        bool Validate(RoomAbstract r, Int2D pos)
        {
            var acceptableRoomTypes = new HashSet<RoomType> { RoomType.None, RoomType.BossRoom };
            var expected = r.GetExpectedCapabilitiesIndex(r.GetLocalPosition(pos));
            var ecIndexValid = expected == start.expectedCapabilitiesIndex;
            return r == start || r == newStart ||
                   (ecIndexValid && acceptableRoomTypes.Contains(r.assignedRoomInfo.roomType));
        }

        var path = pathFinder.GetPath(layout, s, e, Validate);
        observer.OnPathComputed(path);

        if (path == null || path.Count == 0)
        {
            layout.LogError("Couldn't find path from " + currentPathStart.gridPosition + " to at " +
                            newStart.gridPosition);
            yield return false;
            yield break;
        }

        //path between the rooms.
        foreach (var step in LayoutPathFilling.AddRoomsToPath(layout, random, roomInfos, observer, path, startingEnv, currentCapabilities, false))
        {
            if (step != PathStep.Continue)
            {
                layout.LogError("Couldn't path from " + currentPathStart.gridPosition + " to at " +
                                newStart.gridPosition + LayoutPathFilling.Explain(step));
                yield return false;
                yield break;
            }

            yield return true;
        }

        if (newStart.assignedRoomInfo.requiredExits.Count > 0)
        {
            var actualExit = newStart.exits.First();
            var reqExit = newStart.assignedRoomInfo.requiredExits.First();
            if (actualExit.direction != reqExit.direction ||
                actualExit.localGridPosition != reqExit.localGridPosition)
            {
                layout.LogError("Linked up to bad starting room exit.");
                yield return false;
                yield break;
            }
        }

        newStart.isStartingRoom = layout.roomAbstracts.Count == 0;
        newStart.isEnvironmentStart = true;
        if (segment.environmentType == EnvironmentType.Cave)
        {
            newStart.altPalette = random.Range(0, 4);
            newStart.useAltTileset = random.value > 0.5f;
        }
        else if (segment.environmentType == EnvironmentType.CoolantSewers)
        {
            newStart.altPalette = random.Range(0, 2);
        }

        newStart.TryCorrectPathDirection(layout, segment.hubDirection, segment.environmentType, false,
            out var correctedStartDirection);
        segment.hubDirection = correctedStartDirection;

        result.room = newStart;
    }

    private static MajorItemInfo PickItemForPathEnd(RoomLayout layout, MicrosoftRandom random,
        List<MajorItemInfo> availableNonTraversalItems, LayoutGenerationSegment segment,
        Dictionary<MajorItem, MajorItemInfo> traversalItemInfos, int currentSegmentPath, bool isBossPath,
        bool deadEnd, bool specificRoom, out bool claimsNonTraversalItem)
    {
        claimsNonTraversalItem = false;

        if (deadEnd || specificRoom || segment.numberOfItems <= 0) return null;
        if (!segment.itemAtEndOfHubPath && currentSegmentPath <= 0) return null;
        if (segment.noItemsAfterBosses && isBossPath) return null;

        var specificItems = segment.specificItems
            ?.Where(i => !layout.allNonTraversalItemsAdded.Contains(i)).ToArray();

        if (specificItems is { Length: > 0 })
        {
            claimsNonTraversalItem = true;
            return ItemManager.items[specificItems[random.Range(0, specificItems.Length)]];
        }

        if (!segment.noTraversalItems)
        {
            return traversalItemInfos[layout.itemOrder[layout.traversalItemsAdded]];
        }
        
        var possibleItems = availableNonTraversalItems.FindAll(i =>
            !layout.allNonTraversalItemsAdded.Contains(i.type));
        claimsNonTraversalItem = true;
        return possibleItems[random.Range(0, possibleItems.Count)];
    }

    /// <summary>
    /// How long this path should run. The hub gets the segment's fixed length; a spoke gets a random one,
    /// unless the capability it gates on is an environmental resistance, which gets the full spoke length.
    /// </summary>
    private static int GetSegmentPathLength(MicrosoftRandom random, LayoutGenerationSegment segment, TraversalCapabilities currentCapabilities,
        int currentSegmentPath)
    {
        if (currentSegmentPath == 0) return segment.hubPathLength;

        return currentCapabilities.lastGainedAffordance.requiredEnvironmentalResistance != EnvironmentalEffect.None
            ? segment.maxSpokeLength
            : segment.GetRandomBranchPathLength(random);
    }

    /// <summary>
    /// Spaces the hub path's branch rooms along it, and decides which one carries over to the next segment.
    /// Only the hub path (index 0) has branches; spokes hang off the ones created here.
    ///
    /// Rooms with more than six exits count as two branches.
    /// </summary>
    /// <param name="layout"></param>
    /// <param name="segment"></param>
    /// <param name="currentPathStart"></param>
    /// <param name="endRoom"></param>
    /// <param name="pathEndPosition"></param>
    /// <param name="roomList"></param>
    /// <param name="currentCapabilities"></param>
    /// <param name="branchRooms">cleared and refilled with the branches spokes may start from</param>
    /// <param name="roomsToConnect">each new branch is appended, so the path threads through them in order</param>
    /// <returns>false when a branch room could not be placed and the segment has to be retried</returns>
    private static bool CreateHubBranchRooms(RoomLayout layout, MicrosoftRandom random, ILayoutObserver observer,
        LayoutGenerationSegment segment, RoomAbstract currentPathStart,
        RoomAbstract endRoom, Int2D pathEndPosition, RoomLists roomList,
        TraversalCapabilities currentCapabilities, List<RoomAbstract> branchRooms,
        List<RoomAbstract> roomsToConnect)
    {
        var endRoomIsBranchRoom = !segment.itemAtEndOfHubPath && (!segment.noItemsAfterBosses ||
                                                                  endRoom.assignedRoomInfo.roomType ==
                                                                  RoomType.None);

        if (segment.branchRoomsNeeded <= 0)
        {
            if (segment.saveLastBranchForNextSegment && endRoomIsBranchRoom)
            {
                segment.finalBranch = endRoom;
            }

            return true;
        }

        branchRooms.Clear();
        var branchRoomsToCreate = segment.branchRoomsNeeded;

        if (segment.sourceIsBranchRoom)
        {
            currentPathStart.branchRoom = true;
            branchRooms.Add(currentPathStart);
            branchRoomsToCreate -= currentPathStart.assignedRoomInfo.possibleExits.Count > 6 ? 2 : 1;
        }

        //if there's no item at the end of the hub path, the end room will be a branch room (added below loop so its last in list)
        if (endRoomIsBranchRoom)
        {
            branchRoomsToCreate -= endRoom.assignedRoomInfo.possibleExits.Count > 6 ? 2 : 1;
        }

        var closestGridPosition = currentPathStart.GetClosestGlobalGridPosition(endRoom.gridPosition);

        for (var j = 0; j < branchRoomsToCreate; j++)
        {
            var t = 1f / (branchRoomsToCreate + 1) * (j + 1);
            //for t(groupCount, j)
            //t(1, 0) = 0.5f
            //t(2, 0) = 0.33f and t(2, 1) = 0.66f
            //t(3, 0) = 0.25f and t(3, 1) = 0.5f, t(3, 2) = 0.75

            var branchRoom = layout.TryPlaceBranchRoom(random, closestGridPosition, pathEndPosition,
                t, roomList,
                currentCapabilities);

            if (branchRoom == null)
            {
                Debug.LogError("Layout could not find a valid branch room");
                return false;
            }

            //count rooms with more that 6 exits as two branches (anything larger than 1x2 or 2x1)
            if (branchRoom.assignedRoomInfo.possibleExits.Count > 6)
            {
                j++;
            }

            branchRooms.Add(branchRoom);
            layout.Add(branchRoom, random.ZeroToMaxInt());
            roomsToConnect.Add(branchRoom);

            observer.OnRoomChosen(new RoomDemandSpec
            {
                channel = RoomDemandSpec.Channel.BranchRoom,
                environment = branchRoom.assignedRoomInfo.environmentType,
                room = branchRoom,
                candidates = RoomDemandSpec.notMeasured,
                calledBy = nameof(CreateHubBranchRooms),
                environmentalEffect = branchRoom.environmentalEffect,
            });
        }

        if (endRoomIsBranchRoom)
        {
            endRoom.branchRoom = true;
            branchRooms.Add(endRoom);
        }

        if (segment.neededConnectorBranches is { Count: > 0 })
        {
            foreach (var env in segment.neededConnectorBranches)
            {
                if (branchRooms.Count == 0)
                {
                    Debug.LogError(
                        "The closest branch room was the same for two environments... but there are no branch rooms!");
                    return false;
                }

                var target = layout.environmentLimits[env].center;
                var closest = GetClosestRoom(branchRooms, target);

                var connectorKey = segment.id + env.ToString();
                //don't let this branch room be counted as a connector twice AND used in the normal branch rooms
                if (closest.assignedRoomInfo.possibleExits.Count <= 6 ||
                    layout.connectorBranches.Values.Contains(closest.index))
                {
                    branchRooms.Remove(closest);
                }

                layout.connectorBranches[connectorKey] = closest.index;
            }
        }

        if (segment.saveLastBranchForNextSegment)
        {
            if (branchRooms.Count == 0)
            {
                Debug.LogWarning("Segment " + segment.environmentType + " " + segment.id +
                                 " has no branch rooms, or all branch rooms were claimed as connectorBranches.");
                throw new Exception("Unhandled Exception! Segment " + segment.id +
                                    " has saveLastBranchForNextSegment but has no branches left in branchRooms!");
            }

            segment.finalBranch = branchRooms.Last();
            //don't let any spokes use the final branch
            if (segment.finalBranch.assignedRoomInfo.possibleExits.Count <= 6)
            {
                branchRooms.Remove(segment.finalBranch);
            }
        }
        else if (branchRooms.Count > 0)
        {
            segment.finalBranch = random.Pick(branchRooms);
        }
        else
        {
            segment.finalBranch = null;
            Debug.LogWarning("Segment " + segment.environmentType + " " + segment.id +
                             " has no branch rooms, or all branch rooms were claimed as connectorBranches. segment.finalBranch will be null!");
        }

        return true;
    }

    private static RoomAbstract GetClosestRoom(IEnumerable<RoomAbstract> rooms, Vector2 target)
    {
        RoomAbstract closest = null;
        var closestDistance = 0f;
        foreach (var room in rooms)
        {
            var distance = Vector2.Distance(room.gridPosition.Vector2(), target);
            if (closest == null || distance < closestDistance)
            {
                closest = room;
                closestDistance = distance;
            }
        }

        return closest;
    }

    /// <summary>
    /// What placing the end of a segment path produced.
    /// </summary>
    private sealed class SegmentPathEnd
    {
        /// <summary>The room the path terminates in - the item room, branch end, or post-boss room.</summary>
        public RoomAbstract endRoom;

        /// <summary>
        /// The room the path should actually connect to. Same as endRoom normally, but on a boss path it is
        /// the boss (or pre-boss) room, so the path arrives at the boss rather than past it.
        /// </summary>
        public RoomAbstract connectRoom;

        public Int2D pathEndPosition;

        /// <summary>The direction after correction.</summary>
        public Vector2 direction;

        /// <summary>Set only when a boss path wants its save room hung off the path start.</summary>
        public RoomAbstract saveRoomBranch;
    }

    /// <summary>
    /// Chooses where a segment path ends and places the rooms there: picks a direction (perpendicular to the
    /// hub for a spoke), finds a free end position that far out, then places either an item/branch room or a
    /// boss chain.
    /// </summary>
    /// <returns>false when no valid end could be placed and the path must be retried</returns>
    private static bool TryPlaceSegmentPathEnd(RoomLayout layout, MicrosoftRandom random,
        LayoutGenerationSegment segment, RoomLists roomList,
        TraversalCapabilities currentCapabilities, RoomAbstract currentPathStart, MajorItemInfo item,
        int currentSegmentPath, int totalPathsInSegment, int specificStartRoomIndex, bool isBossPath,
        bool deadEnd, bool specificRoom, int pathLength, Vector2 hubDirection, Vector2 direction,
        SegmentPathEnd result)
    {
        //if this path is a spoke, set the direction perpendicular to the hub
        if (currentSegmentPath != 0)
        {
            direction = Vector3.Cross(hubDirection, Vector3.forward).normalized;
            direction = (Quaternion.Euler(0, 0, random.Range(-15, 15)) * direction).normalized;
            if (random.value > 0.5f)
            {
                direction *= -1;
            }

            if (!currentPathStart.TryCorrectPathDirection(layout, direction, segment.environmentType, true,
                    out var correctedDirection))
            {
                layout.LogError("Branch Room has no usable exits! Restarting Generation!");
                return false;
            }

            direction = correctedDirection;
        }

        //Find all usable exits that fit the specified direction and lead to the same environment
        var usableExits = currentPathStart.GetUsableUnusedExits(layout.grid, null,
            e => e.FitsDirection(direction));

        if (usableExits is not { Count: > 0 })
        {
            layout.LogWarning("currentPathStart (" + currentPathStart.assignedRoomInfo.sceneName +
                              ") had no usable exits that fit direction " + direction + "!");
            Debug.LogWarning("Trying to use any usable exit");
            usableExits = currentPathStart.GetUsableUnusedExits(layout.grid, null, null);

            if (usableExits == null || usableExits.Count <= 0)
            {
                layout.LogError("currentPathStart (" + currentPathStart.assignedRoomInfo.sceneName +
                                ") had no usable exits!");
                return false;
            }
        }

        var startRoomBranchPos = currentPathStart.GetGridPosition(random.Pick(usableExits).localGridPosition);

        //if this is the hub path in the first area, reduce the path length by the distance between the top-left gridPosition
        //and the branch position chosen in the room.
        if (currentSegmentPath == 0 && segment.finalTraversalStart)
        {
            pathLength =
                Mathf.Clamp(pathLength - (int)Int2D.Distance(currentPathStart.gridPosition, startRoomBranchPos),
                    2, pathLength);
        }

        RoomAbstract connectRoom = null;
        RoomAbstract endRoom = null; //the room at the end of the hub
        List<RoomInfo> endRoomInfos = null;

        //get a path end position;
        if (!LayoutPlacementExtensions.GetValidPathEndPosition(out var pathEndPosition,
                startRoomBranchPos.Vector2(), pathLength, ref direction,
                layout.environmentLimits[segment.environmentType]))
        {
            layout.LogWarning("A valid path end position could not be placed!");
            return false;
        }

        //Pick a Room
        if (!segment.noItemsAfterBosses || totalPathsInSegment > 0)
        {
            if (item != null)
            {
                endRoomInfos = roomList.majorItemRoomInfos.FindAll(r =>
                    r.itemRoomLimitations.Count == 0 || r.itemRoomLimitations.Contains(item.type));
            }
            else if (specificRoom && segment.specificBranchEnds != null)
            {
                var list = roomList.GetList(segment.specificBranchEnds[specificStartRoomIndex].type);
                var validRooms = segment.specificBranchEnds[specificStartRoomIndex].sceneNames;
                endRoomInfos = list.FindAll(r => validRooms.Contains(r.sceneName));
            }
            else
            {
                endRoomInfos =
                    roomList.generalRoomInfos.FindAll(r => r.SuitableBranchingRoom(currentCapabilities));
            }
        }

        if (endRoomInfos == null)
        {
            layout.LogError("No end room infos were selected at all - segment " + segment.id +
                            " has noItemsAfterBosses with no paths.");
            return false;
        }

        endRoomInfos = endRoomInfos.Where(r => r.traversalPaths.Count == 0).ToList();

        if (endRoomInfos.Count == 0)
        {
            layout.LogError("No Valid End Room Infos could be found.");
            return false;
        }

        RoomInfo preBossRoomInfo = null;
        RoomInfo bossRoomInfo = null;
        RoomInfo endRoomInfo = null;
        Rect rect;
        if (isBossPath)
        {
            bossRoomInfo = random.Pick(roomList.bossRoomInfos.FindAll(r => !layout.bossesAdded.Contains(r.boss)));
            if (!string.IsNullOrEmpty(segment.preBossRoom))
            {
                preBossRoomInfo = roomList.otherSpecialRoomsInfos.First(r => r.sceneName == segment.preBossRoom);
                rect = preBossRoomInfo.GetRectAtGridPosition(pathEndPosition);
            }
            else
            {
                rect = bossRoomInfo.GetRectAtGridPosition(pathEndPosition);
            }
        }
        else
        {
            endRoomInfo = random.Pick(endRoomInfos);
            rect = endRoomInfo.GetRectAtGridPosition(pathEndPosition);
        }

        //Move it away from other rooms
        var buffer = Buffer2D.one;

        if (segment.environmentType == EnvironmentType.BeastGuts)
        {
            buffer.bottom = direction.y > 0 ? 1 : 0;
            buffer.top = direction.y < 0 ? 1 : 0;
            buffer.left = direction.x > 0 ? 1 : 0;
            buffer.right = direction.x < 0 ? 1 : 0;
        }

        if (!layout.MovePositionAwayFromRooms(ref rect, buffer, direction,
                layout.environmentLimits[segment.environmentType]))
        {
            layout.LogWarning("Path end position could not be placed far enough from other rooms!");
            return false;
        }

        pathEndPosition = Int2D.GetRoomPosFromRect(rect);
        direction = Int2D.Direction(startRoomBranchPos, pathEndPosition);

        if (bossRoomInfo != null)
        {
            layout.bossesAdded.Add(bossRoomInfo.boss);
            RoomAbstract bossRoom;

            if (preBossRoomInfo != null)
            {
                var preBossRoom = new RoomAbstract(preBossRoomInfo, pathEndPosition)
                {
                    expectedCapabilitiesIndex = layout.traversalItemsAdded
                };
                layout.Add(preBossRoom, random.ZeroToMaxInt());
                bossRoom = layout.TryPlaceOffExistingRoom(random, preBossRoom, direction,
                    new List<RoomInfo> { bossRoomInfo },
                    currentCapabilities, currentCapabilities);
                connectRoom = preBossRoom;
            }
            else
            {
                bossRoom = new RoomAbstract(bossRoomInfo, pathEndPosition);
                connectRoom = bossRoom;
            }

            bossRoom.expectedCapabilitiesIndex = layout.traversalItemsAdded;

            if (segment.noItemsAfterBosses)
            {
                endRoom = bossRoom;
            }
            else
            {
                layout.Add(bossRoom, random.ZeroToMaxInt());
                var potentialRooms =
                    endRoomInfos.Where(r => r.size.y == 1)
                        .ToList();
                endRoom = layout.TryPlaceOffExistingRoom(random, bossRoom, direction, potentialRooms,
                    currentCapabilities,
                    currentCapabilities);
                if (segment.hasSaveRoom)
                {
                    result.saveRoomBranch = currentPathStart;
                }
            }
        }
        else if (endRoomInfos.Count > 0)
        {
            endRoom = new RoomAbstract(endRoomInfo, pathEndPosition);
        }

        if (endRoom == null)
        {
            layout.LogError("End Room was null.");
            return false;
        }

        endRoom.expectedCapabilitiesIndex =
            deadEnd ? currentPathStart.expectedCapabilitiesIndex : layout.traversalItemsAdded;

        if (item != null)
        {
            endRoom.majorItem = item.type;
        }

        layout.Add(endRoom, random.ZeroToMaxInt());

        result.endRoom = endRoom;
        result.connectRoom = connectRoom;
        result.pathEndPosition = pathEndPosition;
        result.direction = direction;
        return true;
    }

    public static IEnumerable<bool> CreateLayoutGenerationSegment(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer, List<MajorItemInfo> availableNonTraversalItems,
        LayoutGenerationSegment segment,
        Dictionary<MajorItem, MajorItemInfo> traversalItemInfos)
    {
        var pathSuccessful = false;

        if (segment.sourceRoom == null)
        {
            Debug.LogError("Layout Segment passed to has unassigned sourceRoom and cannot continue!");
            layout.LogError("AddLayoutGenerationSegment cannot continue!");
            yield return false;
            yield break;
        }

        if (!layout.roomAbstracts.Contains(segment.sourceRoom))
        {
            if (layout.ValidRoomPlacement(segment.sourceRoom.gridPosition, segment.sourceRoom.assignedRoomInfo.size))
            {
                layout.Add(segment.sourceRoom, random.ZeroToMaxInt());
            }
            else
            {
                Debug.LogError("Layout Segment source room has an invalid position for its size and can't be added!");
                layout.LogError("AddLayoutGenerationSegment cannot continue!");
                yield return false;
                yield break;
            }
        }

        var currentPathStart = segment.sourceRoom;
        var currentCapabilities = layout.traversalCapabilities[layout.traversalItemsAdded];
        var roomList = roomInfos[segment.environmentType];

        if (segment.finalTraversalStart)
        {
            var startResult = new EnvironmentStartResult();
            var placed = true;

            foreach (var step in PlaceEnvironmentStartRoom(layout, random, roomInfos, observer, segment, roomList, currentCapabilities,
                         currentPathStart, startResult))
            {
                if (!step)
                {
                    placed = false;
                    break;
                }

                yield return true;
            }

            if (!placed)
            {
                yield return false;
                yield break;
            }

            currentPathStart = startResult.room;
        }

        segment.minCapabilitiesIndex = layout.traversalItemsAdded;
        if (!segment.sourceRoom.branchRoom || segment.sourceIsBranchRoom)
        {
            segment.sourceRoom.expectedCapabilitiesIndex = layout.traversalItemsAdded;
        }

        var hubDirection = segment.hubDirection;

        if (segment.hubDirectionDeviation != 0)
        {
            hubDirection = random.ZAngle(-segment.hubDirectionDeviation, segment.hubDirectionDeviation) * hubDirection;
        }

        var branchRooms = new List<RoomAbstract>();
        RoomAbstract saveRoomBranch = null;
        //one for each item and main path if no item at end
        var totalPathsInSegment = segment.itemAtEndOfHubPath ? segment.numberOfItems : segment.numberOfItems + 1;
        //one for each dead end
        if (segment.specificBranchEnds != null)
        {
            totalPathsInSegment += segment.specificBranchEnds.Count;
        }

        totalPathsInSegment += segment.deadEnds;

        //if no items after bosses, each boss needs their own path
        if (segment.bossPaths.Count > 0)
        {
            if (segment.noItemsAfterBosses)
            {
                var bossOnMainPath =
                    segment.bossPaths.Contains(0); //The boss is at the end of the hub path (the 0 index path)
                totalPathsInSegment += bossOnMainPath ? segment.bossPaths.Count - 1 : segment.bossPaths.Count;

                if (segment.itemAtEndOfHubPath) //noItemsAfterBosses override itemAtEndOfPath if bossPaths contains(0)
                {
                    Debug.LogWarning("itemAtEndOfHubPath set on a segment (" + segment.environmentType + " " +
                                     segment.id +
                                     " that has noItemsAfterBosses and a boss at the end of the hub path.");
                    segment.itemAtEndOfHubPath = false; //there can't be an item at the end of the main hub.
                    totalPathsInSegment++;
                }
            }

            //Check that bossPaths doesn't want to use a path index greater or equal to the total number of paths
            segment.bossPaths.Sort();
            var maxBossPath = segment.bossPaths.Last();
            if (maxBossPath >= totalPathsInSegment)
            {
                throw new Exception("Unhandled Exception! Segment " + segment.id +
                                    " wants to put bosses at the end of paths that have an index >= the total number of paths.");
            }
        }

        var direction = hubDirection.normalized;

        var deadEndStartIndex = totalPathsInSegment - segment.deadEnds;
        var specificStartRoomIndex = deadEndStartIndex - (segment.specificBranchEnds?.Count ?? 0);

        //segmentPath 0 will be the hub path and the rest will be paths branching off the hub path
        for (var currentSegmentPath = 0; currentSegmentPath < totalPathsInSegment; currentSegmentPath++)
        {
            var pathAttempts = 0;
            var specificRoom = currentSegmentPath >= specificStartRoomIndex && currentSegmentPath < deadEndStartIndex;
            var deadEnd = currentSegmentPath >= deadEndStartIndex;

            pathSuccessful = false;
            while (!pathSuccessful && pathAttempts < 4)
            {
                layout.CreateUndo();
                pathSuccessful = true;
                pathAttempts++;

                var roomsToConnect = new List<RoomAbstract> { currentPathStart };
                currentCapabilities = layout.traversalCapabilities[layout.traversalItemsAdded];

                var isBossPath = segment.bossPaths.Contains(currentSegmentPath);

                var item = PickItemForPathEnd(layout, random, availableNonTraversalItems, segment, traversalItemInfos, currentSegmentPath,
                    isBossPath, deadEnd, specificRoom, out var claimsNonTraversalItem);

                if (claimsNonTraversalItem)
                {
                    layout.allNonTraversalItemsAdded.Add(item.type);
                }

                var pathLength = GetSegmentPathLength(random, segment, currentCapabilities, currentSegmentPath);

                var pathEnd = new SegmentPathEnd();
                if (!TryPlaceSegmentPathEnd(layout, random, segment, roomList, currentCapabilities, currentPathStart, item,
                        currentSegmentPath, totalPathsInSegment, specificStartRoomIndex, isBossPath, deadEnd,
                        specificRoom, pathLength, hubDirection, direction, pathEnd))
                {
                    yield return false;
                    yield break;
                }

                var endRoom = pathEnd.endRoom;
                var connectRoom = pathEnd.connectRoom;
                var pathEndPosition = pathEnd.pathEndPosition;
                direction = pathEnd.direction;

                if (pathEnd.saveRoomBranch != null)
                {
                    saveRoomBranch = pathEnd.saveRoomBranch;
                }

                //if this is the hub path, update the segment's main direction in case it was altered
                if (currentSegmentPath == 0)
                {
                    hubDirection = direction;
                }

                yield return true;


                if (currentSegmentPath == 0 &&
                    !CreateHubBranchRooms(layout, random, observer, segment, currentPathStart, endRoom, pathEndPosition, roomList,
                        currentCapabilities, branchRooms, roomsToConnect))
                {
                    yield return false;
                    yield break;
                }

                roomsToConnect.Add(connectRoom ?? endRoom); //the end room or boss room is the last room to connect to.

                yield return true;

                //connect all the required rooms
                for (var r = 0; r < roomsToConnect.Count - 1; r++)
                {
                    var start = roomsToConnect[r];
                    var end = roomsToConnect[r + 1];
                    var noPathToNumber = deadEnd ||
                                         start.assignedRoomInfo.environmentType == EnvironmentType.BeastGuts ||
                                         start.assignedRoomInfo.environmentType == EnvironmentType.Glitch;
                    var needsLockTowardsEnd =
                        layout.traversalItemsAdded > 0 && start == currentPathStart && !noPathToNumber;
                    var capabilities = deadEnd
                        ? start.ExpectedCapabilities(layout.traversalCapabilities)
                        : currentCapabilities;

                    Func<RoomAbstract, Int2D, bool> customValidate = null;

                    if (end.assignedRoomInfo.roomType == RoomType.BossRoom &&
                        segment.environmentType == EnvironmentType.Surface)
                    {
                        customValidate = (room, _) =>
                            room.assignedRoomInfo.environmentType == end.assignedRoomInfo.environmentType &&
                            (room == start || room == end || room.assignedRoomInfo.roomType == RoomType.BossRoom);
                    }

                    var path = layout.GetPath(start, end, customValidate);
                    observer.OnPathComputed(path);
                    if (path == null || path.Count == 0)
                    {
                        Debug.LogError("PathFinder failed to find path between " + start.roomID + " and " + end.roomID);
                        pathSuccessful = false;
                        break;
                    }

                    if (path.Count > 5)
                    {
                        layout.grid.ConvolutePath(random, path, layout.environmentLimits[segment.environmentType]);
                    }

                    foreach (var step in LayoutPathFilling.AddRoomsToPath(layout, random, roomInfos, observer, path, segment.environmentType, capabilities,
                                 needsLockTowardsEnd))
                    {
                        if (step != PathStep.Continue)
                        {
                            layout.LogError("AddRoomsToPath failed to path between " + start.roomID + " and " +
                                            end.roomID + LayoutPathFilling.Explain(step));
                            pathSuccessful = false;
                            break;
                        }

                        yield return true;
                    }
                }

                if (!pathSuccessful)
                {
                    layout.Undo();
                    continue;
                }

                if (item != null && !segment.noTraversalItems)
                {
                    layout.traversalItemsAdded++;
                }

                //need to figure out the next place to start if we need more items and have branch rooms left
                if (layout.traversalItemsAdded < layout.traversalItemCount || segment.noTraversalItems)
                {
                    currentPathStart = null;

                    if (branchRooms.Count > 0)
                    {
                        currentPathStart = random.Pick(branchRooms);

                        var finalBranch = segment.finalBranch == currentPathStart &&
                                          segment.saveLastBranchForNextSegment;
                        //rooms with more than 6 exits can be used twice
                        if (currentPathStart.assignedRoomInfo.possibleExits.Count <= 6 ||
                            currentPathStart.exits.Count >= 3 ||
                            (currentPathStart.exits.Count >= 2 && (finalBranch ||
                                                                   layout.connectorBranches.ContainsValue(
                                                                       currentPathStart.index))))
                        {
                            branchRooms.Remove(currentPathStart);
                        }
                    }
                    else if (segment.finalBranch != null)
                    {
                        currentPathStart = segment.finalBranch;
                    }
                }
            }

            yield return pathSuccessful;
        }

        foreach (var step in AddLinkingPaths(layout, random, roomInfos, observer, segment))
        {
            pathSuccessful = step;
            yield return step;
        }

        if (!segment.hasSaveRoom) yield break;
        saveRoomBranch ??= random.Pick(branchRooms);

        var exits = saveRoomBranch.GetUsableUnusedExits(layout.grid, null, null);
        if (exits.Count > 0)
        {
            var saveDirection = random.Pick(exits).direction;
            var saveRoom = layout.TryPlaceOffExistingRoom(random, saveRoomBranch, saveDirection.ToVector2(),
                roomInfos[segment.environmentType].saveRoomInfos, currentCapabilities, currentCapabilities);
            if (saveRoom != null)
            {
                layout.Add(saveRoom, random.ZeroToMaxInt());
            }
            else
            {
                Debug.LogWarning("Could not place save room, TryPlaceOffExistingRoom failed");
            }
        }
        else
        {
            Debug.LogWarning("Could not place save room, no free exits in branch");
        }

        yield return pathSuccessful;
    }

    /// <summary>
    /// Joins an environment's parallel paths to each other. A link that cannot be pathed is rolled back and
    /// skipped; only a pathfinder failure yields false.
    /// </summary>
    private static IEnumerable<bool> AddLinkingPaths(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer, LayoutGenerationSegment segment)
    {
        if (!segment.hasLinkingPaths) yield break;

        var pathSuccessful = true;
        var pathAbstracts = LayoutPathingExtensions.GetParallelPathGroups(layout.pathInfos,
            layout.roomAbstracts, segment.environmentType, segment.hubDirection);

        foreach (var pathGroup in pathAbstracts)
        {
            var roomsToConnect = LayoutPathingExtensions.OrderLinkCandidates(pathGroup.Value, pathGroup.Key);

            if (roomsToConnect.Count < 2)
            {
                continue;
            }

            for (var r = 0; r < roomsToConnect.Count - 1; r++)
            {
                layout.CreateUndo();
                var start = roomsToConnect[r];
                var end = roomsToConnect[r + 1];

                if (start.expectedCapabilitiesIndex > end.expectedCapabilitiesIndex)
                {
                    start = roomsToConnect[r + 1];
                    end = roomsToConnect[r];
                }

                var sameCapIndex = start.expectedCapabilitiesIndex == end.expectedCapabilitiesIndex;
                var startWithLock = !sameCapIndex && segment.environmentType != EnvironmentType.Glitch &&
                                    segment.environmentType != EnvironmentType.BeastGuts;
                var steps = 0;
                var maxSteps = Int2D.Distance(start.gridCenter, end.gridCenter) * 3;

                var capabilities =
                    startWithLock
                        ? end.ExpectedCapabilities(layout.traversalCapabilities)
                        : start.ExpectedCapabilities(layout.traversalCapabilities);

                var path = layout.GetPath(start, end);
                observer.OnPathComputed(path);
                if (path == null || path.Count == 0)
                {
                    layout.LogError("PathFinder failed to find path between " + start.roomID + " and " + end.roomID);
                    pathSuccessful = false;
                    break;
                }

                foreach (var step in LayoutPathFilling.AddRoomsToPath(layout, random, roomInfos, observer, path, segment.environmentType, capabilities, startWithLock))
                {
                    steps++;

                    if (step != PathStep.Continue || steps > maxSteps)
                    {
                        var error = "AddRoomsToPath failed to path between " + start.roomID + " and " + end.roomID +
                                    "." + LayoutPathFilling.Explain(step);
                        if (steps > maxSteps)
                        {
                            error += " Max steps exceeded";
                        }

                        layout.LogError(error);
                        pathSuccessful = false;
                        break;
                    }

                    yield return true;
                }

                if (pathSuccessful) continue;
                
                layout.LogWarning("Couldn't path between " + start.gridPosition + " and " +
                                  end.gridPosition + ".");
                layout.Undo();
                pathSuccessful = true;
            }

            yield return pathSuccessful;
        }
    }
}
