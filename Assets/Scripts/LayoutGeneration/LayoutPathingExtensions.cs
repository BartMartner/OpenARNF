using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Pathing helpers lifted out of LayoutGenerator. Every one takes the layout (and, where it matters, the
/// seeded random) as an argument instead of reading generator fields, so they can be exercised in isolation.
/// </summary>
public static class LayoutPathingExtensions
{
    /// <summary>
    /// Can this entrance be used to extend the path into roomInfo? Checks direction, capabilities, a required
    /// entrance if the room has one, corner placement, and containment in the traversal path being used as a lock.
    /// </summary>
    /// <param name="requiredDirection">the direction the entrance must face, opposite the exit leading into it</param>
    /// <param name="requiredEntrance">roomInfo's required exit facing requiredDirection, or null if it has none</param>
    /// <param name="traversalPathLock">the traversal path satisfying the needed lock, or null if there isn't one</param>
    public static bool IsViableEntrance(RoomInfo roomInfo, ExitLimitations entrance, Direction requiredDirection,
        ExitLimitations requiredEntrance, TraversalCapabilities currentCapabilities,
        EnvironmentalEffect environmentalEffect, TraversalPath traversalPathLock)
    {
        if (entrance.direction != requiredDirection) return false;

        //don't allow entrances we can't use
        if (!entrance.toExit.CapabilitesSufficient(currentCapabilities, environmentalEffect)) return false;

        //if a required entrance was found, we have to use it
        if (requiredEntrance != null && !entrance.MatchesPosAndDir(requiredEntrance)) return false;

        //only look at corner exits
        if (roomInfo.size.x > 1 && !(entrance.localGridPosition.x == 0 ||
                                     entrance.localGridPosition.x == roomInfo.size.x - 1)) return false;
        if (roomInfo.size.y > 1 && !(entrance.localGridPosition.y == 0 ||
                                     entrance.localGridPosition.y == roomInfo.size.y - 1)) return false;

        if (traversalPathLock == null) return true;

        if (traversalPathLock.reciprocal)
        {
            return traversalPathLock.from.ContainsLocalGridPosition(entrance.localGridPosition) ||
                   traversalPathLock.to.ContainsLocalGridPosition(entrance.localGridPosition);
        }

        return traversalPathLock.from.ContainsLocalGridPosition(entrance.localGridPosition);
    }

    /// <summary>
    /// True if the room covers path points, leaves them, then covers more, which means placing it here would
    /// skip over path points created by convolution.
    /// </summary>
    public static bool SkipsPathPoints(RoomAbstract room, List<Int2D> path)
    {
        var roomEntered = false;
        var roomExited = false;

        foreach (var inRoom in path.Select(room.ContainsGridPosition))
        {
            if (!roomEntered)
            {
                roomEntered = inRoom;
                continue;
            }
            
            if (!roomExited)
            {
                roomExited = !inRoom;
                continue;
            }
            
            if (inRoom)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Shape rules for the exit continuing the path out of roomInfo: don't move vertically through a wide room or
    /// horizontally through a tall one, and only use the far exits of tunnels. Rooms with 2 or fewer possible exits
    /// are exempt, as are tall rooms whose exit is needed to satisfy a high jump lock.
    /// </summary>
    public static bool ExitShapeAllowed(RoomInfo roomInfo, ExitLimitations entrance, ExitLimitations exit,
        bool needsLockTowardsEnd, bool satisfiesLastAffordance, TraversalRequirements lastGainedAffordance)
    {
        //unless a room only has 2 possible exits /////(or is in the beast guts or glitch)
        //This guard is inverted from the original, so restoring the commented out env type exemptions
        //(roomInfo.environmentType == EnvironmentType.BeastGuts || ... == EnvironmentType.Glitch) means || not &&
        if (roomInfo.possibleExits.Count <= 2) return true;

        //don't move vertically with a wide room
        if (roomInfo.size.x > 1)
        {
            if (exit.localGridPosition.x == entrance.localGridPosition.x) return false;
            //only use far exits for tunnels
            if (roomInfo.size.y == 1 && exit.localGridPosition.x != 0 &&
                exit.localGridPosition.x != roomInfo.size.x - 1) return false;
        }

        //don't move horizontally with tall room
        var notRequired = !satisfiesLastAffordance || !needsLockTowardsEnd ||
                          lastGainedAffordance.minEffectiveJumpHeight < 11;
        if (roomInfo.size.y > 1 && notRequired)
        {
            if (exit.localGridPosition.y == entrance.localGridPosition.y) return false;
            //only use far exits for tunnels
            if (roomInfo.size.x == 1 && exit.localGridPosition.y != 0 &&
                exit.localGridPosition.y != roomInfo.size.y - 1) return false;
        }

        return true;
    }

    /// <returns>returns true if path not needed or path successfully added</returns>
    public static bool AddTraversalPathIfNeeded(this RoomAbstract room, int capabilitiesIndex,
        MicrosoftRandom random, bool useLastGainedAffordance, TraversalCapabilities capabilities,
        int previousCapabilitiesIndex, Int2D exitLocale)
    {
        if (room.assignedRoomInfo.traversalPaths.Count == room.traversalPathRequirements.Count) return true;
        
        var success = true;
        
        for (var i = 0; i < room.assignedRoomInfo.traversalPaths.Count; i++)
        {
            if (i < room.traversalPathRequirements.Count)
            {
                continue;
            }

            var tp = room.assignedRoomInfo.traversalPaths[i];

            if (useLastGainedAffordance && tp.limitations.CanSatisfyRequirements(capabilities.lastGainedAffordance))
            {
                room.traversalPathRequirements.Add(capabilities.lastGainedAffordance);
                room.expectedCapabilitiesIndex = previousCapabilitiesIndex;
                var gridPos = tp.to.ContainsLocalGridPosition(exitLocale)
                    ? tp.to.AllGridPositions()
                    : tp.from.AllGridPositions();
                if (capabilitiesIndex == room.expectedCapabilitiesIndex) continue;
                room.specialExpectedCapabilities ??= new Dictionary<Int2D, int>();

                foreach (var g in gridPos)
                {
                    room.specialExpectedCapabilities.Add(g, capabilitiesIndex);
                }
            }
            else
            {
                var suitableRequirements =
                    LayoutExtensions.GetRandomSuitableRequirements(random, capabilities, tp.limitations, room.environmentalEffect);
                if (suitableRequirements != null)
                {
                    room.traversalPathRequirements.Add(suitableRequirements);
                }
                else
                {
                    Debug.LogWarning(
                        "AddTraversalPathIfNeeded could not get suitable requirements for following limitations");
                    Debug.LogWarning(tp.limitations.ToString());
                    success = false;
                    break;
                }
            }
        }

        return success;
    }

    public static List<Int2D> GetPath(this RoomLayout layout, RoomAbstract start, RoomAbstract end,
        Func<RoomAbstract, Int2D, bool> customValidate = null)
    {
        var pathFinder = new PathFinder();
        var validate =
            customValidate ?? ((r, p) => r.PathValidate(p, layout.grid, start, end));

        if (!start.GetClosestGlobalPositionWithExit(layout.grid, end.gridPosition, out var s, validate))
        {
            s = start.GetClosestGlobalPositionWithExit(end.gridCenter);
        }

        if (!end.GetClosestGlobalPositionWithExit(layout.grid, s, out var e, validate))
        {
            e = end.GetClosestGlobalPositionWithExit(s);
        }

        var pathResult = pathFinder.GetPath(layout, s, e, validate);
        return pathResult;
    }

    /// <summary>
    /// Walks <paramref name="start"/> forward along the path, dropping the nodes it already covers and
    /// skipping ahead through rooms it is already connected to, so the path resumes where new rooms are
    /// actually needed.
    ///
    /// Relies on the path's last node lying inside <paramref name="end"/>: that is the one room the walk
    /// refuses to enter, so the final node is what stops it cropping the path away to nothing. Hand it a
    /// path running past end - which <see cref="CropPathToEnd"/> is responsible for trimming - and it
    /// returns an empty path, which callers can only report and give up on.
    /// </summary>
    public static RoomAbstract GetNewPathStart(this RoomAbstract start, RoomGrid grid,
        RoomAbstract end, ref List<Int2D> pathRef)
    {
        var finishedCropping = false;
        while (!finishedCropping)
        {
            finishedCropping = true;
            if (start.GetCropPathNodesIndices(pathRef, out _, out var maxIndex))
            {
                pathRef.RemoveRange(0, maxIndex + 1);
            }

            var connectedRooms = start.GetConnectedRooms(grid);
            foreach (var point in pathRef)
            {
                var room = grid.RoomAt(point);
                if (room == end) break;
                
                if (!connectedRooms.Contains(room)) continue;
                finishedCropping = false;
                start = room;
                break;
            }
        }

        return start;
    }

    /// <summary>
    /// The door out of a room towards a target cell, and what sits on the far side of it. Produced by
    /// <see cref="TryFindExitToTarget"/> and consumed by <see cref="WireExitToTarget"/>.
    /// </summary>
    public sealed class ExitToTarget
    {
        /// <summary>The door out of the room the search started from.</summary>
        public ExitLimitations exit;

        /// <summary>The room the door opens onto, or null when the target cell is empty.</summary>
        public RoomAbstract destination;

        /// <summary>The door back through the same gap, or null when there is no destination.</summary>
        public ExitLimitations entrance;

        /// <summary>The global cell <see cref="exit"/> leads to.</summary>
        public Int2D target;
    }

    /// <summary>
    /// Which authored door leads from <paramref name="start"/> to <paramref name="target"/>, and what it
    /// opens onto. Pure: it reads the grid, consumes no random, and wires nothing - see
    /// <see cref="WireExitToTarget"/> for the half that does.
    ///
    /// False means there is no usable door: either nothing in the room faces the target, or the room on the
    /// far side has no authored door facing back, which would leave a connection with only one side.
    /// </summary>
    public static bool TryFindExitToTarget(this RoomAbstract start, RoomGrid grid, Int2D target,
        TraversalCapabilities capabilities, bool useLastAffordance, List<RoomAbstract> permittedRooms,
        out ExitToTarget found)
    {
        found = null;

        //with two required exits the path has to travel through them, so no other door will do
        var needUseRequiredExit = start.assignedRoomInfo.requiredExits.Count == 2;

        var bestExits = start.GetUsableExits(grid, permittedRooms, useLastAffordance, (e) =>
        {
            var candidateTarget = start.GetExitTarget(e);
            if (candidateTarget != target) return false;
            if (useLastAffordance && !e.toExit.CanSatisfyRequirements(capabilities.lastGainedAffordance)) return false;
            return !needUseRequiredExit || start.assignedRoomInfo.HasRequiredExitMatch(e);
        });

        var exit = bestExits.FirstOrDefault();
        if (exit == null)
        {
            return false;
        }

        var exitTarget = start.GetExitTarget(exit);
        var roomAtPosition = grid.RoomAt(exitTarget);

        if (roomAtPosition == null)
        {
            //nothing there yet, so there is no far side to match and nothing to wire
            found = new ExitToTarget { exit = exit, target = exitTarget };
            return true;
        }

        var usableEntrances = roomAtPosition.GetUsableExits(grid,
            new List<RoomAbstract> { start }, false,
            (e) => e.direction == exit.direction.Opposite() &&
                   roomAtPosition.GetGridPosition(e.localGridPosition) == exitTarget);

        var entrance = usableEntrances.FirstOrDefault();
        if (entrance == null) return false;

        found = new ExitToTarget
        {
            exit = exit, destination = roomAtPosition, entrance = entrance, target = exitTarget,
        };
        return true;
    }

    /// <summary>
    /// Adds the doors <see cref="TryFindExitToTarget"/> found, on both sides. Consumes the seeded random for
    /// the traversal requirements, so it must be called exactly once per accepted connection.
    ///
    /// False means the requirements could not be settled and nothing was written.
    /// </summary>
    public static bool WireExitToTarget(this RoomAbstract start, RoomLayout layout, MicrosoftRandom random,
        ExitToTarget found, TraversalCapabilities capabilities, bool useLastAffordance)
    {
        //an empty target cell has no far side; the caller places a room there and wires it itself
        if (found.destination == null) return true;

        var exit = found.exit;
        var entrance = found.entrance;
        var exitTarget = found.target;
        var roomAtPosition = found.destination;

        /*The door can already be there. A room whose required exits were all wired when it was placed - a
         * 1x1 tunnel between two rooms is fully determined the moment it lands - matches the target with a
         * door it already has, and GetUsableExits is asked for used exits too, so it comes back. Wiring it
         * again is what pushes exits.Count past possibleExits.Count, which the room's own match check
         * reports as TooFewExits and the layout then abandons. The caller only wants to know which door
         * leads to the target, and that answer is the same either way.*/
        var needsExit = !start.ExitUsed(exit);
        var needsEntrance = !roomAtPosition.ExitUsed(entrance);

        if (!needsExit && !needsEntrance)
        {
            return true;
        }

        var exitRequirements = (useLastAffordance)
            ? capabilities.lastGainedAffordance
            : LayoutExtensions.GetRandomSuitableRequirements(random, capabilities, exit.toExit, start.environmentalEffect);
        
        if (exitRequirements == null)
        {
            Debug.LogError("Couldn't get valid requirements for exit to " + exitTarget + "!");
            return false;
        }

        TraversalRequirements entranceRequirements;
        if (roomAtPosition.assignedRoomInfo.roomType == RoomType.StartingRoom &&
            roomAtPosition.assignedRoomInfo.environmentType == layout.environmentOrder[1])
        {
            Debug.Log("Handling unique area1 starting room circumstances");
            var finalCapabilities = layout.traversalCapabilities[layout.traversalCapabilities.Count - 1];
            entranceRequirements = LayoutExtensions.GetRandomSuitableRequirements(random, finalCapabilities, entrance.toExit,
                roomAtPosition.environmentalEffect);
        }
        else
        {
            entranceRequirements = LayoutExtensions.GetRandomSuitableRequirements(random, capabilities, entrance.toExit,
                roomAtPosition.environmentalEffect);
        }

        if (entranceRequirements == null)
        {
            Debug.LogError("Couldn't get valid requirements for exit to " +
                           start.GetGridPosition(exit.localGridPosition) + "!");
            return false;
        }

        //a half-wired door gets its missing side rather than a second copy of the side it already has
        if (needsExit)
        {
            start.exits.Add(new ExitAbstract(exit, start, exitRequirements, layout.password));
        }

        if (needsEntrance)
        {
            roomAtPosition.exits.Add(new ExitAbstract(entrance, roomAtPosition, entranceRequirements, layout.password));
        }

        return true;
    }

    /// <summary>
    /// Finds the door towards <paramref name="target"/> and wires it, which is what AddRoomsToPath wants at
    /// every step. The two halves are separable - see <see cref="TryFindExitToTarget"/> for the decision on
    /// its own.
    /// </summary>
    /// <returns>the door used, or null if none was found or it could not be wired</returns>
    public static ExitLimitations FindAndWireExitToTarget(this RoomAbstract start, RoomLayout layout,
        MicrosoftRandom random, Int2D target, TraversalCapabilities capabilities,
        bool useLastAffordance, List<RoomAbstract> permittedRooms)
    {
        if (!start.TryFindExitToTarget(layout.grid, target, capabilities, useLastAffordance, permittedRooms,
                out var found))
        {
            return null;
        }

        return start.WireExitToTarget(layout, random, found, capabilities, useLastAffordance) ? found.exit : null;
    }

    /// <summary>
    /// Can the gate a path was asked for be placed anywhere along it? A gate lives either in a room put down
    /// on the path or on a door between two rooms, so once every cell of the prepared path is occupied the
    /// only candidate left is the single door out of <paramref name="start"/> - and if neither side of that
    /// door can express the affordance, AddRoomsToPath's placement loop is going to walk into the end room
    /// and give up with nowhere left to put it.
    ///
    /// Asking up front is what makes that recoverable: pure, so it can be called before the path is
    /// registered, while giving the gate up is still cheaper than giving up the room.
    /// </summary>
    public static bool GateHasSomewhereToGo(this RoomAbstract start, RoomLayout layout, List<Int2D> path,
        TraversalCapabilities capabilities, List<RoomAbstract> permittedRooms)
    {
        //an empty cell is a slot for a room, and a room drawn from the catalogue may yet carry the gate
        if (path.Any(point => layout.GetRoomAtPositon(point) == null)) return true;

        var target = path.First();

        //the door out of the start room, which is where the placement loop tries to put the lock first
        if (start.TryFindExitToTarget(layout.grid, target, capabilities, true, permittedRooms, out _)) return true;

        if (!start.TryFindExitToTarget(layout.grid, target, capabilities, false, permittedRooms, out var found))
        {
            /*No usable door at all. That is a different failure with its own message, and pre-empting it here
             * would only make it harder to read.*/
            return true;
        }

        //failing the exit, the door back through the same gap - the loop's second choice for the lock
        return found.entrance == null ||
               found.entrance.toExit.CanSatisfyRequirements(capabilities.lastGainedAffordance);
    }

    public static ExitLimitations FindBestExit(this RoomAbstract start, RoomLayout layout,
        MicrosoftRandom random, RoomAbstract end, Int2D entranceLocalGridPosition,
        TraversalCapabilities capabilities, bool useLastAffordance)
    {
        return start.FindBestExit(layout, random, end, entranceLocalGridPosition, capabilities,
            useLastAffordance, new List<RoomAbstract> { end });
    }

    public static ExitLimitations FindBestExit(this RoomAbstract start, RoomLayout layout,
        MicrosoftRandom random, RoomAbstract end, Int2D entranceLocalGridPosition,
        TraversalCapabilities capabilities, bool useLastAffordance,
        List<RoomAbstract> permittedRooms)
    {
        ExitLimitations bestExit = null;
        ExitLimitations tiedExit = null;

        var shortestDistanceToEnd = float.MaxValue;
        var shortestAllDistances =
            float.MaxValue; //in the case of a tie, the exit with the shortest cumulative distance to all usable end room exits will be chosen
        var usableStartExits =
            start.GetUsableUnusedExits(layout.grid, permittedRooms, null); //it seems like required exits don't match these?
        var usableEndExits = end.GetUsableUnusedExits(layout.grid, new List<RoomAbstract> { start }, null);
        var usableEndExitPositions = new HashSet<Int2D>();

        //get a list of all exit target positions for the usable exits in the end room.
        foreach (var exit in usableEndExits)
        {
            var position = end.GetExitTarget(exit);
            usableEndExitPositions.Add(position);
        }

        var validTraversalPathGridPositions = new List<Int2D>();
        if (useLastAffordance && !capabilities.lastGainedAffordance.JustEnvironmental())
        {
            for (var i = 0; i < start.assignedRoomInfo.traversalPaths.Count; i++)
            {
                var traversalPath = start.assignedRoomInfo.traversalPaths[i];
                var requirements = start.traversalPathRequirements.Count > i
                    ? start.traversalPathRequirements[i]
                    : null;
                //If the rooms requirements have already been set, compare them to capabilities, otherwise see if the path can satisfy them
                var canSatisfy = requirements == null
                    ? traversalPath.limitations.CanSatisfyRequirements(capabilities.lastGainedAffordance)
                    : requirements == capabilities.lastGainedAffordance;

                if (!canSatisfy) continue;
                if (!traversalPath.to.ContainsLocalGridPosition(entranceLocalGridPosition))
                {
                    validTraversalPathGridPositions.AddRange(traversalPath.to.AllGridPositions());
                }

                if (traversalPath.reciprocal && !traversalPath.from.ContainsLocalGridPosition(entranceLocalGridPosition))
                {
                    validTraversalPathGridPositions.AddRange(traversalPath.from.AllGridPositions());
                }
            }
        }

        //check the required exits in the starting room then the possible exits
        for (var j = 0; j < 2; j++)
        {
            var listToCheck = j == 0 ? start.assignedRoomInfo.requiredExits : start.assignedRoomInfo.possibleExits;
            foreach (var exit in listToCheck)
            {
                var validTraversalPathGridPosition = validTraversalPathGridPositions.Contains(exit.localGridPosition);

                if (validTraversalPathGridPositions.Count > 0 && !validTraversalPathGridPosition)
                {
                    continue; //don't explore exits that aren't valid if this a traversalPathRoom
                }

                if (useLastAffordance && !exit.toExit.CanSatisfyRequirements(capabilities.lastGainedAffordance) &&
                    !validTraversalPathGridPosition)
                {
                    if (listToCheck == start.assignedRoomInfo.requiredExits && usableStartExits.Contains(exit))
                    {
                        Debug.LogError("A room with a required exit that can't satisfy made it to FindBestExit");
                        return null;
                    }

                    continue;
                }

                if (start.minorItems.Any(i =>
                        i.spawnInfo.conflictingExits.Any(e =>
                            e.direction == exit.direction && e.position == exit.localGridPosition)))
                {
                    continue;
                }

                var exitTarget = start.GetExitTarget(exit);
                var roomAtPosition = layout.GetRoomAtPositon(exitTarget);

                if (roomAtPosition == null)
                {
                    var allDistances = 0f;
                    var possibleTie = false;
                    var newBestExit = false;
                    foreach (var position in usableEndExitPositions)
                    {
                        var distance = Int2D.Distance(position, exitTarget);
                        allDistances += distance;
                        if (distance < shortestDistanceToEnd)
                        {
                            shortestDistanceToEnd = distance;
                            bestExit = exit;
                            newBestExit = true;
                        }
                        else if (Mathf.Approximately(distance, shortestDistanceToEnd))
                        {
                            tiedExit = exit;
                            possibleTie = true;
                        }
                    }

                    if ((newBestExit || possibleTie) && allDistances < shortestAllDistances)
                    {
                        shortestAllDistances = allDistances;
                        if (possibleTie)
                        {
                            bestExit = tiedExit;
                        }
                    }
                }
                else if (permittedRooms != null && permittedRooms.Contains(roomAtPosition))
                {
                    var usableExits = roomAtPosition.GetUsableUnusedExits(layout.grid,
                        new List<RoomAbstract> { start }, null);
                    var connection = usableExits.Find(e =>
                        e.direction == exit.direction.Opposite() &&
                        roomAtPosition.GetGridPosition(e.localGridPosition) == exitTarget);
                    if (connection != null)
                    {
                        bestExit = exit;
                        var requirements = (useLastAffordance && !validTraversalPathGridPosition)
                            ? capabilities.lastGainedAffordance
                            : LayoutExtensions.GetRandomSuitableRequirements(random, capabilities, exit.toExit, start.environmentalEffect);
                        start.exits.Add(new ExitAbstract(exit, start, requirements, layout.password));
                        TraversalRequirements endCapabilities;

                        //for final cap gate after first area in a standard run
                        if (roomAtPosition.assignedRoomInfo.roomType == RoomType.StartingRoom &&
                            roomAtPosition.assignedRoomInfo.environmentType == layout.environmentOrder[1])
                        {
                            var finalCapabilities =
                                layout.traversalCapabilities[layout.traversalCapabilities.Count - 1];
                            endCapabilities = LayoutExtensions.GetRandomSuitableRequirements(random, finalCapabilities, connection.toExit,
                                roomAtPosition.environmentalEffect);
                        }
                        else
                        {
                            endCapabilities = LayoutExtensions.GetRandomSuitableRequirements(random, capabilities, connection.toExit,
                                roomAtPosition.environmentalEffect);
                        }

                        roomAtPosition.exits.Add(new ExitAbstract(connection, roomAtPosition, endCapabilities, layout.password));
                        break;
                    }
                }
            }

            if (bestExit != null)
            {
                break;
            }
        }

        return bestExit;
    }

    /// <summary>
    /// Groups an environment's paths by the direction they run, keeping only directions that have more than
    /// one path - those are the parallel runs that linking paths can join across. Paths running the same way
    /// as the hub are skipped, since linking those would just double the hub.
    /// </summary>
    /// <returns>
    /// For each qualifying direction, one room array per parallel path, holding only the rooms a link is
    /// allowed to attach to: no traversal-path rooms, no boss rooms, no item rooms.
    /// </returns>
    public static Dictionary<Direction, List<RoomAbstract[]>> GetParallelPathGroups(
        IEnumerable<LayoutPathInfo> pathInfos, IEnumerable<RoomAbstract> rooms,
        EnvironmentType environmentType, Vector2 hubDirection)
    {
        var segmentPaths = pathInfos.Where((p) => p.environment == environmentType);

        var parallelPaths = new Dictionary<Direction, List<LayoutPathInfo>>();
        var hubHorizontal = Mathf.Abs(hubDirection.x) > Mathf.Abs(hubDirection.y);

        foreach (var segmentPath in segmentPaths)
        {
            if (segmentPath.primaryDirection.isHorizontal() == hubHorizontal)
            {
                continue;
            }

            if (!parallelPaths.ContainsKey(segmentPath.primaryDirection))
            {
                parallelPaths.Add(segmentPath.primaryDirection, new List<LayoutPathInfo>());
            }

            parallelPaths[segmentPath.primaryDirection].Add(segmentPath);
        }

        var multiples = parallelPaths.Values.Where((l) => l.Count > 1);

        var pathAbstracts = new Dictionary<Direction, List<RoomAbstract[]>>();
        foreach (var pathList in multiples)
        {
            var pathDirection = pathList.First().primaryDirection;
            var pathRooms = new List<RoomAbstract[]>();
            pathAbstracts.Add(pathDirection, pathRooms);

            foreach (var pathInfo in pathList)
            {
                pathRooms.Add(rooms.Where((a) => a.parentPath == pathInfo.index &&
                                                                a.assignedRoomInfo.traversalPaths.Count == 0 &&
                                                                a.assignedRoomInfo.boss == BossName.None &&
                                                                a.majorItem == MajorItem.None).ToArray());
            }
        }

        return pathAbstracts;
    }

    /// <summary>
    /// Picks one room from each parallel path - the one furthest along the group's direction, so links are
    /// made at the paths' facing ends - then orders those picks across the perpendicular axis so consecutive
    /// pairs are neighbours rather than opposite ends of the environment.
    /// </summary>
    public static List<RoomAbstract> OrderLinkCandidates(List<RoomAbstract[]> paths, Direction groupDirection)
    {
        var roomsToConnect = new List<RoomAbstract>();

        foreach (var pathAbstract in paths)
        {
            if (pathAbstract.Length <= 0)
            {
                continue;
            }

            switch (groupDirection)
            {
                case Direction.Down:
                    roomsToConnect.Add(pathAbstract.MinBy((r) => r.gridCenter.y));
                    break;
                case Direction.Up:
                    roomsToConnect.Add(pathAbstract.MaxBy((r) => r.gridCenter.y));
                    break;
                case Direction.Left:
                    roomsToConnect.Add(pathAbstract.MinBy((r) => r.gridCenter.x));
                    break;
                case Direction.Right:
                    roomsToConnect.Add(pathAbstract.MaxBy((r) => r.gridCenter.x));
                    break;
            }
        }

        switch (groupDirection)
        {
            case Direction.Up:
            case Direction.Down:
                roomsToConnect = roomsToConnect.OrderBy(r => r.gridCenter.x).ToList();
                break;
            case Direction.Left:
            case Direction.Right:
                roomsToConnect = roomsToConnect.OrderBy(r => r.gridCenter.y).ToList();
                break;
        }

        return roomsToConnect;
    }

    /// <summary>
    /// One way to extend a path: a room placed at the current exit target, the exit it is entered through,
    /// the exit the path continues out of, and the traversal path serving as the required lock (null when
    /// the lock is satisfied by the exit itself, or when no lock is needed).
    ///
    /// These four travelled as parallel Lists kept in sync by a shared index, which made every add, remove
    /// and lookup a place to desynchronise them. They are one object now.
    /// </summary>
    public sealed class PathExtensionCandidate
    {
        public RoomAbstract room;
        public ExitLimitations entrance;
        public ExitLimitations exit;
        public TraversalPath traversalPathLock;
    }

    /// <summary>
    /// Every room in the catalogue that could be placed at <paramref name="bestExitTarget"/> to carry the
    /// path forward, with the best entrance/exit pair found for each. Best means the exit reaching furthest
    /// along the remaining path, so the caller chooses between rooms rather than between placements.
    ///
    /// Reads the grid but does not mutate it, and adds nothing to it: the RoomAbstracts on the returned
    /// candidates are trial placements the caller still has to accept.
    /// </summary>
    public static List<PathExtensionCandidate> FindPathExtensionCandidates(this RoomGrid grid,
        RoomLists roomList, List<Int2D> pathToSpecial, List<RoomAbstract> permittedRooms,
        TraversalCapabilities currentCapabilities, EnvironmentalEffect environmentalEffect,
        Int2D bestExitTarget, Direction bestExitOpposite, bool needsLockTowardsEnd)
    {
        var candidates = new List<PathExtensionCandidate>();

        foreach (var roomInfo in roomList.generalRoomInfos)
        {
            if (roomInfo.traversalLimitations != null &&
                !roomInfo.traversalLimitations.CapabilitesSufficient(currentCapabilities, environmentalEffect))
                continue;

            //Don't use rooms with more than 2 requiredExits to complete path. ReplaceRooms can handle that
            if (roomInfo.requiredExits.Count > 2) continue;

            TraversalPath traversalPathLock = null;
            var validTraversalPaths = true;
            foreach (var tPath in roomInfo.traversalPaths)
            {
                if (!tPath.limitations.CapabilitesSufficient(currentCapabilities))
                {
                    validTraversalPaths = false;
                    break;
                }

                if (needsLockTowardsEnd)
                {
                    if (tPath.limitations.CanSatisfyRequirements(currentCapabilities.lastGainedAffordance))
                    {
                        traversalPathLock = tPath;
                    }
                    else
                    {
                        validTraversalPaths = false;
                        break;
                    }
                }
            }

            if (!validTraversalPaths) continue;

            var requiredEntrance = roomInfo.requiredExits.FirstOrDefault((e) => e.direction == bestExitOpposite);
            //if the room has 2 required exits and neither can be used as an entrance skip this room
            if (roomInfo.requiredExits.Count > 1 && requiredEntrance == null) continue;

            var usable = false;
            var bestIndexReached = 0;
            ExitLimitations bestEntrance = null;
            RoomAbstract bestRoomAbstract = null;
            ExitLimitations newBestExit = null;

            foreach (var entrance in roomInfo.possibleExits)
            {
                if (!IsViableEntrance(roomInfo, entrance, bestExitOpposite, requiredEntrance, currentCapabilities,
                        environmentalEffect, traversalPathLock)) continue;

                var roomAbstract = grid.TryPlaceRoomByEntrance(roomInfo, bestExitTarget, entrance, pathToSpecial,
                    permittedRooms);
                if (roomAbstract == null) continue;

                //Reject rooms that would skip over path points created by convolution
                if (SkipsPathPoints(roomAbstract, pathToSpecial)) continue;

                //are any of the exits towards the next room usable and does this placement put the room in the best location?
                foreach (var exit in roomInfo.possibleExits)
                {
                    //we can't use the entrance as the exit
                    if (exit == entrance) continue;

                    var target = roomAbstract.GetExitTarget(exit);
                    if (!pathToSpecial.Contains(target)) continue;

                    //If this room has one required exit and its not being used as the entrance we have to use it
                    if (roomInfo.requiredExits.Count == 1 && requiredEntrance == null &&
                        !roomInfo.HasRequiredExitMatch(exit)) continue;

                    var roomAtTarget = grid.RoomAt(target);
                    if (roomAtTarget != null)
                    {
                        if (!permittedRooms.Contains(roomAtTarget)) continue;
                        if (!roomAtTarget.CanConnectToExit(target, exit.direction)) continue;
                    }

                    //don't use exits we can't use!
                    if (!exit.toExit.CapabilitesSufficient(currentCapabilities, environmentalEffect)) continue;

                    //If this room has 2 required exits, one of them is the entrance, the other we have to use it
                    if (roomInfo.requiredExits.Count > 1 && !roomInfo.HasRequiredExitMatch(exit)) continue;

                    var satisfiesLastAffordance =
                        exit.toExit.CanSatisfyRequirements(currentCapabilities.lastGainedAffordance);

                    if (!ExitShapeAllowed(roomInfo, entrance, exit, needsLockTowardsEnd, satisfiesLastAffordance,
                            currentCapabilities.lastGainedAffordance)) continue;

                    //this exits needs to satisfy the last gained affordance if we're expecting a lock (and a traversal path didn't satisfy it)
                    if (needsLockTowardsEnd)
                    {
                        if (traversalPathLock == null)
                        {
                            if (!satisfiesLastAffordance) continue;
                        }
                        else //exit must be on the side of the path the entrance is not on
                        {
                            if (traversalPathLock.to.ContainsLocalGridPosition(entrance.localGridPosition) &&
                                !traversalPathLock.from.ContainsLocalGridPosition(exit.localGridPosition)) continue;

                            if (traversalPathLock.from.ContainsLocalGridPosition(entrance.localGridPosition) &&
                                !traversalPathLock.to.ContainsLocalGridPosition(exit.localGridPosition)) continue;
                        }
                    }

                    var i = pathToSpecial.IndexOf(target);
                    if (i >= bestIndexReached)
                    {
                        bestIndexReached = i;
                        bestEntrance = entrance;
                        newBestExit = exit;
                        bestRoomAbstract = roomAbstract;
                        usable = true;
                    }
                }
            }

            if (usable)
            {
                candidates.Add(new PathExtensionCandidate
                {
                    room = bestRoomAbstract,
                    entrance = bestEntrance,
                    exit = newBestExit,
                    traversalPathLock = traversalPathLock,
                });
            }
        }

        return candidates;
    }

    /// <summary>
    /// When a path has to start behind a lock, the lock cannot sit at the very beginning - the rooms before
    /// it are already reachable. Walks forward to the furthest point on the path still at the starting
    /// capability index, so the lock is placed after it.
    /// </summary>
    /// <param name="startExpectedCapabilitiesIndex">the capability index the path starts at</param>
    /// <param name="furthestPoint">
    /// index of the last path node at that capability index, or 0 if none was found past the start
    /// </param>
    /// <returns>the room to start from, or null if no node on the path matched</returns>
    public static RoomAbstract FindLockStartRoom(this RoomGrid grid, List<Int2D> path,
        int startExpectedCapabilitiesIndex, out int furthestPoint)
    {
        RoomAbstract start = null;
        furthestPoint = 0;

        for (var i = 0; i < path.Count; i++)
        {
            var room = grid.RoomAt(path[i]);

            if (room == null) continue;
            var expectedCap = room.GetExpectedCapabilitiesIndex(room.GetLocalPosition(path[i]));
            if (expectedCap != startExpectedCapabilitiesIndex) continue;
            start = room;
            furthestPoint = i;
        }

        return start;
    }

    /// <summary>
    /// Walks <paramref name="end"/> backwards along the path to the earliest room that is already connected
    /// to it, so the new path stops at the existing network rather than duplicating a route into it. Repeats
    /// until no earlier connected room is found.
    /// </summary>
    /// <param name="endPoint">
    /// the first path node lying inside the final end room, and the path's last node once the walk is done
    /// </param>
    /// <returns>
    /// how many times the walk iterated. The caller emits one step-by-step beat per iteration, which is the
    /// only reason this returns a count rather than void.
    /// </returns>
    public static int CropPathToEnd(this RoomLayout layout, ref RoomAbstract end, List<Int2D> path,
        out Int2D endPoint)
    {
        endPoint = path.Last();
        var endIndex = path.Count - 1;
        var iterations = 0;
        var finishedCropping = false;

        while (!finishedCropping)
        {
            iterations++;
            finishedCropping = true;
            if (end.GetCropPathNodesIndices(path, out var endMinIndex, out _))
            {
                endPoint = path[endMinIndex];
                endIndex = endMinIndex;
            }

            var connectedRooms = end.GetConnectedRooms(layout.grid);
            for (var i = 0; i < endMinIndex; i++)
            {
                var point = path[i];
                var room = layout.GetRoomAtPositon(point);
                if (room == null) continue;
                if (!connectedRooms.Contains(room)) continue;
                if (room == end) break;

                finishedCropping = false;
                end = room;
                break;
            }
        }

        /*Drop the nodes past end. end has moved back onto the existing network, so those nodes describe a
         * route this path no longer needs to walk - and leaving them in is what produces "GetNewPathStart
         * deleted all the nodes": the start walks past end along them, and the last of them sits inside a
         * room that is not end, so cropping the nodes it covers empties the path. endIndex is a real index,
         * so the node inside end always survives.*/
        if (endIndex < path.Count - 1)
        {
            path.RemoveRange(endIndex + 1, path.Count - 1 - endIndex);
        }

        return iterations;
    }
}
