using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

/// <summary>
/// One beat of a path-building walk. <see cref="Continue"/> is also what a finished walk leaves behind,
/// so the last value yielded is the result: anything else is why it stopped.
/// </summary>
public enum PathStep
{
    Continue,
    Failed,

    /// <summary>
    /// The path had nowhere to host the gate it was asked for. Nothing was written to the layout and no
    /// random was consumed.
    /// </summary>
    GateHadNowhereToGo
}

/// <summary>
/// Fills a route across the grid with rooms: picks each one from the catalogue, wires its doors, gates the
/// path where asked, and records it as a LayoutPathInfo.
/// </summary>
public static class LayoutPathFilling
{
    public enum ConnectResult
    {
        Connected,
        AlreadyConnected,

        /// <summary>No route across the grid between the two rooms.</summary>
        NoRoute,

        /// <summary>A route existed but could not be filled. The layout may be left part-built.</summary>
        Failed,

        /// <summary>The layout has no traversal capabilities.</summary>
        NoCapabilities,
    }

    /// <summary>
    /// Builds and wires the rooms between two rooms already in the layout, from <paramref name="from"/>'s
    /// environment. The rooms placed expect the capabilities <paramref name="from"/> is reached with.
    /// </summary>
    public static ConnectResult ConnectRooms(RoomLayout layout, Dictionary<EnvironmentType, RoomLists> roomInfos,
        RoomAbstract from, RoomAbstract to, MicrosoftRandom random, ILayoutObserver observer = null)
    {
        if (layout.traversalCapabilities is not { Count: > 0 }) return ConnectResult.NoCapabilities;
        if (from == to || from.IsConnectedTo(layout.grid, to)) return ConnectResult.AlreadyConnected;

        observer ??= NullLayoutObserver.instance;

        var path = layout.GetPath(from, to);
        observer.OnPathComputed(path);
        if (path == null || path.Count == 0) return ConnectResult.NoRoute;

        var capabilities = from.ExpectedCapabilities(layout.traversalCapabilities) ?? layout.traversalCapabilities[0];

        foreach (var step in AddRoomsToPath(layout, random, roomInfos, observer, path,
                     from.assignedRoomInfo.environmentType, capabilities, false))
        {
            if (step != PathStep.Continue) return ConnectResult.Failed;
        }

        return ConnectResult.Connected;
    }

    /// <summary>
    /// Records the room the catalogue failed to supply: which environment it belongs in, how much space it
    /// has to fit, which way it is entered and left, and exactly what the gate demands of it.
    /// </summary>
    private static MissingRoomSpec BuildMissingRoomSpec(RoomLayout layout, RoomLists roomList,
        EnvironmentType environmentType, List<Int2D> path, TraversalCapabilities capabilities,
        EnvironmentalEffect environmentalEffect, Int2D cell, Direction entranceFacing, bool needsLockTowardsEnd,
        string calledBy)
    {
        int FreeRun(Direction direction)
        {
            var step = direction.ToInt2D();
            var run = 0;
            var at = cell + step;
            while (layout.grid.RoomAt(at) == null && layout.ContainsPosition(at, environmentType))
            {
                run++;
                at += step;
            }

            return run;
        }

        var affordance = needsLockTowardsEnd ? capabilities.lastGainedAffordance : null;

        //the doors it would have to leave by: the neighbouring cells this path still needs to reach
        var exitsWanted = new[] { Direction.Up, Direction.Right, Direction.Down, Direction.Left }
            .Where(d => path.Contains(cell + d.ToInt2D())).ToList();

        return new MissingRoomSpec
        {
            environment = environmentType,
            cell = cell,
            freeLeft = FreeRun(Direction.Left),
            freeRight = FreeRun(Direction.Right),
            freeUp = FreeRun(Direction.Up),
            freeDown = FreeRun(Direction.Down),
            entranceFacing = entranceFacing,
            exitsWanted = exitsWanted,
            environmentalEffect = environmentalEffect,
            needsGate = needsLockTowardsEnd,
            gate = affordance,
            calledBy = calledBy,
            roomsSearched = roomList.generalRoomInfos.Count,
            roomsThatCouldExpressGate = affordance == null
                ? 0
                : roomList.generalRoomInfos.Count(ri =>
                    ri.traversalPaths.Any(tp => tp.limitations.CanSatisfyRequirements(affordance)) ||
                    ri.possibleExits.Any(e => e.toExit.CanSatisfyRequirements(affordance))),
            roomsExpressingViaDoor = affordance == null
                ? 0
                : roomList.generalRoomInfos.Count(ri =>
                    ri.possibleExits.Any(e => e.toExit.CanSatisfyRequirements(affordance))),
            roomsExpressingViaTraversalPath = affordance == null
                ? 0
                : roomList.generalRoomInfos.Count(ri =>
                    ri.traversalPaths.Any(tp => tp.limitations.CanSatisfyRequirements(affordance))),
            roomsWithGateDoorFacingExit = affordance == null
                ? 0
                : roomList.generalRoomInfos.Count(ri =>
                    ri.possibleExits.Any(e => exitsWanted.Contains(e.direction) &&
                                              e.toExit.CanSatisfyRequirements(affordance))),
            password = layout.password
        };
    }

    /// <summary>
    /// Why a walk stopped, as a fragment a caller can append to its own error.
    /// </summary>
    public static string Explain(PathStep step) =>
        step == PathStep.GateHadNowhereToGo
            ? " There was nowhere on the path to place the lock it needed."
            : string.Empty;

    /// <summary>How the gate got resolved for a path that was asked to start behind one.</summary>
    private enum StartLockOutcome
    {
        /// <summary>The start room's own exit door carries it, so no room has to.</summary>
        OnStartDoor,

        /// <summary>No door could carry it, so the first room placed on the path has to.</summary>
        NeedsLockInFirstRoom,

        /// <summary>The start room has no usable door towards the path at all - a different failure entirely.</summary>
        NoUsableExit
    }

    /// <summary>
    /// Moves the path's start forward to the last room still at <paramref name="startExpectedCapabilitiesIndex"/>
    /// and drops the nodes behind it. A no-op unless the path was asked to start behind a gate and its two
    /// ends actually differ. Reads the grid and trims <paramref name="path"/>; consumes no random.
    /// </summary>
    /// <returns>the room the gate should hang off, which is <paramref name="start"/> when nothing moved</returns>
    private static RoomAbstract MoveStartBehindLock(RoomGrid grid, RoomAbstract start, RoomAbstract end,
        List<Int2D> path, int startExpectedCapabilitiesIndex, bool startPathWithLock)
    {
        if (!startPathWithLock || startExpectedCapabilitiesIndex == end.expectedCapabilitiesIndex) return start;

        var lockStart = grid.FindLockStartRoom(path, startExpectedCapabilitiesIndex, out var furthestPoint);

        if (lockStart != null)
        {
            start = lockStart;
        }

        if (furthestPoint > 0)
        {
            path.RemoveRange(0, furthestPoint + 1);
        }

        return start;
    }

    /// <summary>
    /// Where the gate goes on a path that starts behind one: the start room's own exit door if it can carry
    /// it, otherwise the first room the path places. Wires whichever door it settles on and consumes random.
    /// </summary>
    private static StartLockOutcome TryLockOnStartDoor(RoomLayout layout, MicrosoftRandom random, RoomAbstract start,
        List<Int2D> path,
        TraversalCapabilities currentCapabilities, List<RoomAbstract> permittedRooms,
        out ExitLimitations exit)
    {
        exit = start.FindAndWireExitToTarget(layout, random, path.First(), currentCapabilities, true,
            permittedRooms);
        if (exit != null) return StartLockOutcome.OnStartDoor;

        exit = start.FindAndWireExitToTarget(layout, random, path.First(), currentCapabilities, false,
            permittedRooms);
        return exit == null ? StartLockOutcome.NoUsableExit : StartLockOutcome.NeedsLockInFirstRoom;
    }

    /// <summary>
    /// The "no door towards the target" error, naming the room's required exits when it has two.
    /// </summary>
    private static string NoExitToTargetError(RoomAbstract start, Int2D target)
    {
        var error =
            $"AddRoomsToPath could not find a usable exit to target {target} found for room {start.assignedRoomInfo.sceneName} at  {start.gridPosition}";
        if (start.assignedRoomInfo.requiredExits.Count == 2)
        {
            error += $" with required exits [{string.Join(", ", start.assignedRoomInfo.requiredExits)}]";
        }

        return error;
    }

    public static IEnumerable<PathStep> AddRoomsToPath(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer, List<Int2D> path,
        EnvironmentType environmentType,
        TraversalCapabilities currentCapabilities, bool startPathWithLock,
        [CallerMemberName] string calledBy = null)
    {
        var originalStartPos = path.First();
        var originalEndPos = path.Last();
        var start = layout.GetRoomAtPositon(originalStartPos);
        var end = layout.GetRoomAtPositon(originalEndPos);
        var connectedToEndRoom = false;

        var startExpectedCapabilitiesIndex =
            start.GetExpectedCapabilitiesIndex(start.GetLocalPosition(originalStartPos));

        start = MoveStartBehindLock(layout.grid, start, end, path, startExpectedCapabilitiesIndex,
            startPathWithLock);

        var expectedCapabilitiesIndex = layout.traversalCapabilities.IndexOf(currentCapabilities);
        if (startExpectedCapabilitiesIndex > expectedCapabilitiesIndex)
        {
            expectedCapabilitiesIndex = startExpectedCapabilitiesIndex;
        }

        var previousCapabilitiesIndex = startExpectedCapabilitiesIndex;
        var mainDirection = (end.gridPosition - start.gridPosition).Vector2().normalized;
        var mainDirectionHorizontal = Mathf.Abs(mainDirection.x) > Mathf.Abs(mainDirection.y);

        var newPathInfo = new LayoutPathInfo
        {
            primaryDirection = mainDirectionHorizontal
                ? mainDirection.x > 0 ? Direction.Right : Direction.Left
                : mainDirection.y > 0 ? Direction.Up : Direction.Down,
            environment = environmentType
        };

        var pathInfoStart = start;
        var pathInfoEnd = end;

        var lastRoomWasLockTowardsEnd = false;
        var needsLockTowardsEnd = false;
        var roomList = roomInfos[environmentType];

        start = start.GetNewPathStart(layout.grid, end, ref path);

        if (path.Count == 0)
        {
            if (start == end)
            {
                //reset start because start and end are connected
                start = layout.GetRoomAtPositon(originalStartPos);
                path.Add(originalStartPos);
            }
            else
            {
                layout.LogError("GetNewPathStart deleted all the nodes!");
                yield return PathStep.Failed;
                yield break;
            }
        }

        //trim path down to first space with a room connected to the end room
        var cropIterations = layout.CropPathToEnd(ref end, path, out var endPoint);

        for (var i = 0; i < cropIterations; i++)
        {
            yield return PathStep.Continue;
        }

        if (path.Count == 0)
        {
            layout.LogError("Cropping path to end deleted all the nodes!");
            yield return PathStep.Failed;
            yield break;
        }

        if (!path.Contains(endPoint))
        {
            Debug.LogWarning("Readding end point to path after crop");
            path.Add(endPoint);
        }

        yield return PathStep.Continue;

        //rooms that might be pathed through + end room
        var permittedRooms = new List<RoomAbstract>();
        permittedRooms.AddRange(path.Select(layout.GetRoomAtPositon)
            .Where(room => room != null && !permittedRooms.Contains(room)));

        if (startPathWithLock &&
            !start.GateHasSomewhereToGo(layout, path, currentCapabilities, permittedRooms))
        {
            yield return PathStep.GateHadNowhereToGo;
            yield break;
        }

        newPathInfo.index = layout.pathInfos.Count;
        pathInfoStart.parentPath = pathInfoStart.parentPath < 0 ? newPathInfo.index : pathInfoStart.parentPath;
        pathInfoEnd.parentPath = newPathInfo.index;
        layout.pathInfos.Add(newPathInfo);

        //Set environment effects for new start and end
        LayoutPlacementExtensions.GetEnvironmentalEffect(random, start, end, currentCapabilities, environmentType,
            out var environmentalEffect,
            out var useAltTileset, out var altPalette);

        var lastRoomSolvedWithTraversalPath = false;
        ExitLimitations startRoomBestExit = null;

        if (start.assignedRoomInfo.roomType != RoomType.TransitionRoom &&
            start.assignedRoomInfo.environmentType != environmentType)
        {
            environmentType = start.assignedRoomInfo.environmentType;
            roomList = roomInfos[start.assignedRoomInfo.environmentType];
        }

        if (startPathWithLock)
        {
            switch (TryLockOnStartDoor(layout, random, start, path, currentCapabilities, permittedRooms,
                        out startRoomBestExit))
            {
                case StartLockOutcome.OnStartDoor:
                    lastRoomWasLockTowardsEnd = true;
                    break;

                case StartLockOutcome.NeedsLockInFirstRoom:
                    needsLockTowardsEnd = true;
                    break;

                default:
                    layout.LogError(NoExitToTargetError(start, path.First()));
                    yield return PathStep.Failed;
                    yield break;
            }
        }

        while (!connectedToEndRoom)
        {
            if (start.assignedRoomInfo.roomType != RoomType.TransitionRoom &&
                start.assignedRoomInfo.environmentType != environmentType)
            {
                environmentType = start.assignedRoomInfo.environmentType;
                roomList = roomInfos[start.assignedRoomInfo.environmentType];
            }

            var bestExitUseLastAffordance = lastRoomWasLockTowardsEnd && !lastRoomSolvedWithTraversalPath;

            if (startRoomBestExit == null) //find the first exit
            {
                var target = path.First();
                startRoomBestExit = start.FindAndWireExitToTarget(layout, random, target, currentCapabilities,
                    bestExitUseLastAffordance,
                    needsLockTowardsEnd ? null : permittedRooms);

                if (startRoomBestExit == null)
                {
                    var error =
                        $"AddRoomsToPath couldn't find a valid exit to {target} found for last room added at  {start.gridPosition}";
                    if (start.assignedRoomInfo != null)
                    {
                        error += $" {start.assignedRoomInfo.sceneName}";
                        if (start.assignedRoomInfo.requiredExits.Count == 2)
                        {
                            error +=
                                $" with required exits [{string.Join(", ", start.assignedRoomInfo.requiredExits)}]";
                        }
                    }

                    if (bestExitUseLastAffordance)
                    {
                        error += $" with last gained affordance {currentCapabilities.lastGainedAffordance}";
                    }

                    error += $"\nAlong Path [{string.Join(", ", path)}]";
                    layout.LogError(error);
                    yield return PathStep.Failed;
                    yield break;
                }
            }

            var useLastAff = lastRoomWasLockTowardsEnd && lastRoomSolvedWithTraversalPath;
            if (!start.AddTraversalPathIfNeeded(expectedCapabilitiesIndex, random, useLastAff, currentCapabilities,
                    previousCapabilitiesIndex,
                    startRoomBestExit.localGridPosition))
            {
                layout.LogError(
                    $"Layout has a traversal path room at {start.gridPosition} that can't GetRandomSuitableRequirements for passed in capabilities.");
                Debug.LogError($"Error occured while pathing from {originalStartPos} to {originalEndPos}");
                Debug.LogError(currentCapabilities.ToString());
                yield return PathStep.Failed;
                yield break;
            }

            TraversalRequirements bestExitRequirements;
            if (bestExitUseLastAffordance)
            {
                bestExitRequirements = currentCapabilities.lastGainedAffordance;
            }
            else
            {
                bestExitRequirements = LayoutExtensions.GetRandomSuitableRequirements(random, currentCapabilities,
                    startRoomBestExit.toExit,
                    start.environmentalEffect);
            }

            if (bestExitRequirements == null)
            {
                Debug.LogError(
                    $"AddRoomsToPath could not find valid exit requirements for last room added at {start.gridPosition}.");
                yield return PathStep.Failed;
                yield break;
            }

            var bestExitOpposite = startRoomBestExit.direction.Opposite();
            var bestExitTarget = start.GetExitTarget(startRoomBestExit);
            var roomAtBestExit = layout.GetRoomAtPositon(bestExitTarget);

            //if connected to a permitted room, move on
            if (permittedRooms.Contains(roomAtBestExit))
            {
                if (!start.IsConnectedTo(layout.grid, roomAtBestExit))
                {
                    var exit = new ExitAbstract(startRoomBestExit, start, bestExitRequirements, layout.password);
                    start.exits.Add(exit);
                    var entrance = roomAtBestExit.GetReciprocalExit(exit);
                    if (entrance == null)
                    {
                        Debug.LogError(
                            $"AddRoomsToPath could not find valid entrance in room at {roomAtBestExit.gridPosition}.");
                        yield return PathStep.Failed;
                        yield break;
                    }

                    TraversalRequirements eRequirements = null;

                    if (roomAtBestExit.assignedRoomInfo.roomType == RoomType.StartingRoom &&
                        roomAtBestExit.assignedRoomInfo.environmentType == layout.environmentOrder[1] &&
                        start.assignedRoomInfo.environmentType == layout.environmentOrder[0])
                    {
                        var finalCapabilities = layout.traversalCapabilities[^1]
                            .lastGainedAffordance;
                        if (entrance.toExit.CanSatisfyRequirements(finalCapabilities))
                        {
                            eRequirements = finalCapabilities;
                        }
                    }

                    if (eRequirements == null)
                    {
                        if (needsLockTowardsEnd && !bestExitUseLastAffordance)
                        {
                            if (entrance.toExit.CanSatisfyRequirements(currentCapabilities.lastGainedAffordance))
                            {
                                eRequirements = currentCapabilities.lastGainedAffordance;
                                bestExitUseLastAffordance = true;
                            }
                            else
                            {
                                Debug.LogError(
                                    $"AddRoomsToPath could not find valid exit in room at {roomAtBestExit.gridPosition}.");
                                yield return PathStep.Failed;
                            }
                        }
                        else
                        {
                            eRequirements = LayoutExtensions.GetRandomSuitableRequirements(random, currentCapabilities,
                                entrance.toExit,
                                environmentalEffect);
                        }
                    }

                    roomAtBestExit.exits.Add(
                        new ExitAbstract(entrance, roomAtBestExit, eRequirements, layout.password));
                }

                if (needsLockTowardsEnd && !bestExitUseLastAffordance)
                {
                    Debug.LogWarning(
                        $"AddRoomsToPath arrived at end room before lock could be placed, for {calledBy}.");
                    yield return PathStep.Failed;
                    yield break;
                }

                connectedToEndRoom = roomAtBestExit == end;
                if (!connectedToEndRoom)
                {
                    start = roomAtBestExit.GetNewPathStart(layout.grid, end, ref path);
                    if (path.Count == 0)
                    {
                        Debug.LogError($"GetNewPathStart deleted all the nodes {layout.seed}!");
                        yield return PathStep.Failed;
                        yield break;
                    }
                }

                startRoomBestExit = null;
                permittedRooms.Remove(roomAtBestExit);
                yield return PathStep.Continue;
                continue;
            }

            //find ways to extend the path
            var candidates = layout.grid.FindPathExtensionCandidates(roomList, path, permittedRooms,
                currentCapabilities, environmentalEffect, bestExitTarget, bestExitOpposite, needsLockTowardsEnd);

            var candidatesFound = candidates.Count;

            if (candidates.Count == 0)
            {
                var missing = BuildMissingRoomSpec(layout, roomList, environmentType, path,
                    currentCapabilities, environmentalEffect, bestExitTarget, bestExitOpposite,
                    needsLockTowardsEnd, calledBy);
                Debug.LogWarning(missing.Describe(originalStartPos, originalEndPos));
                observer.OnRoomUnavailable(missing);
                yield return PathStep.Failed;
                yield break;
            }

            if (candidates.Count > 1)
            {
                //don't place the same room twice in a row if there is an alternative
                var repeat = candidates.FirstOrDefault(c =>
                    c.room.assignedRoomInfo.sceneName == start.assignedRoomInfo.sceneName);
                if (repeat != null)
                {
                    candidates.Remove(repeat);
                }
            }

            var candidateRooms = candidates.Select(c => c.room).ToList();
            var newRoom = layout.WeightedRoomPick(candidateRooms, random, true);
            var chosen = candidates[candidateRooms.IndexOf(newRoom)];
            var newEntrance = chosen.entrance;
            lastRoomSolvedWithTraversalPath = chosen.traversalPathLock != null;

            observer.OnRoomChosen(new RoomDemandSpec
            {
                channel = RoomDemandSpec.Channel.PathExtension,
                environment = environmentType,
                room = newRoom,
                candidates = candidatesFound,
                entranceFacing = bestExitOpposite,
                exitDirection = chosen.exit.direction,
                calledBy = calledBy,
                needsGate = needsLockTowardsEnd,
                gatedOnTraversalPath = chosen.traversalPathLock != null,
                environmentalEffect = environmentalEffect,
            });

            newRoom.environmentalEffect = environmentalEffect;
            newRoom.altPalette = altPalette;
            newRoom.useAltTileset = useAltTileset;
            newRoom.expectedCapabilitiesIndex =
                needsLockTowardsEnd ? previousCapabilitiesIndex : expectedCapabilitiesIndex;

            start.exits.Add(new ExitAbstract(startRoomBestExit, start,
                bestExitUseLastAffordance ? currentCapabilities.lastGainedAffordance : bestExitRequirements,
                layout.password));
            var entranceRequirements =
                LayoutExtensions.GetRandomSuitableRequirements(random, currentCapabilities, newEntrance.toExit,
                    newRoom.environmentalEffect);
            if (entranceRequirements == null)
            {
                layout.LogError(
                    $"Entrance {newEntrance.localGridPosition} {newEntrance.direction} in {newRoom.assignedRoomInfo.sceneName} can't generate appropriate requirements.");
            }

            newRoom.exits.Add(new ExitAbstract(newEntrance, newRoom, entranceRequirements, layout.password));
            newRoom.parentPath = newPathInfo.index;
            layout.Add(newRoom, random.ZeroToMaxInt());

            start = newRoom;
            startRoomBestExit = chosen.exit;
            lastRoomWasLockTowardsEnd = needsLockTowardsEnd;
            needsLockTowardsEnd = false;

            var newTarget = start.GetExitTarget(startRoomBestExit);
            var tIndex = path.IndexOf(newTarget);
            if (tIndex > 0)
            {
                path.RemoveRange(0, tIndex);
            }

            yield return PathStep.Continue;
        }
    }
}
