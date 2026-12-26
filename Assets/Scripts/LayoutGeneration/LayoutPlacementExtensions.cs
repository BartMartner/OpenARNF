using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Room placement helpers lifted out of LayoutGenerator. Each takes the layout it operates on (and the
/// seeded random, where it draws from one) as arguments rather than reading generator fields.
/// </summary>
public static class LayoutPlacementExtensions
{
    //tries to connect dead ends to neighbors
    public static void SmartConnectRooms(this RoomLayout layout, MicrosoftRandom random,
        RoomAbstract fromRoom)
    {
        if (fromRoom?.assignedRoomInfo == null) return;
        if (fromRoom.assignedRoomInfo.environmentType == EnvironmentType.Surface) return;
        if (fromRoom.assignedRoomInfo.boss == BossName.MegaBeastCore) return;
        if (fromRoom.assignedRoomInfo.boss == BossName.BeastRemnants) return;
        
        if (fromRoom.traversalPathRequirements.Count > 0) return;
        if (fromRoom.majorItem != 0 && layout.itemOrder.Contains(fromRoom.majorItem)) return;

        //look for rooms with 1 exit connected to other rooms with 1 exit
        if (fromRoom.exits.Count > 1) return;

        var unusedExits = fromRoom.GetAllUnusedExits();

        foreach (var exit in unusedExits)
        {
            if (fromRoom.minorItems.Any(i => i.spawnInfo.conflictingExits.Any(e => e == exit.posDir))) continue;
            var targetPos = fromRoom.GetExitTarget(exit);
            var toRoom = layout.GetRoomAtPositon(targetPos);

            if (toRoom?.assignedRoomInfo == null) continue;
            if (toRoom.majorItem != 0) continue;
            if (toRoom.assignedRoomInfo.roomType == RoomType.MegaBeast) continue;
            if (toRoom.assignedRoomInfo.boss == BossName.MegaBeastCore) continue;
            if (toRoom.assignedRoomInfo.boss == BossName.BeastRemnants) continue;

            var fromRoomExpectedCap = fromRoom.GetExpectedCapabilitiesIndex(exit.localGridPosition);
            var toRoomExpectedCap = toRoom.GetExpectedCapabilitiesIndex(toRoom.GetLocalPosition(targetPos));

            if (toRoom.traversalPathRequirements.Count > 0 && toRoomExpectedCap != fromRoomExpectedCap) continue;
            if (toRoom.assignedRoomInfo.environmentType != fromRoom.assignedRoomInfo.environmentType) continue;
            if (toRoom.environmentalEffect != fromRoom.environmentalEffect && toRoomExpectedCap != fromRoomExpectedCap)
            {
                if (toRoom.environmentalEffect.RequiresTraversalAbility() ||
                    fromRoom.environmentalEffect.RequiresTraversalAbility()) continue;
            }

            //does this room already have more than 1 exit in the target space?
            if (toRoom.exits.FindAll((e) => e.globalGridPosition == targetPos).Count > 1) continue;

            var toRoomUsableExits = toRoom.GetUsableUnusedExits(layout.grid, new List<RoomAbstract> { fromRoom }, null);
            if (toRoomUsableExits.Count <= 0) continue;

            var entrance = toRoomUsableExits.Find(e =>
                e.direction == exit.direction.Opposite() && e.localGridPosition == toRoom.GetLocalPosition(targetPos));

            if (entrance == null) continue;

            //Find capabilities
            TraversalCapabilities capabilities;
            ExitAbstract exitRequirements;
            ExitAbstract entranceRequirement;

            if (fromRoomExpectedCap == toRoomExpectedCap)
            {
                capabilities = layout.traversalCapabilities[0];
                exitRequirements = new ExitAbstract(exit, fromRoom,
                    LayoutExtensions.GetRandomSuitableRequirements(random, capabilities, exit.toExit, fromRoom.environmentalEffect), layout.password);
                entranceRequirement = new ExitAbstract(entrance, toRoom,
                    LayoutExtensions.GetRandomSuitableRequirements(random, capabilities, entrance.toExit, toRoom.environmentalEffect), layout.password);
            }
            else if (fromRoomExpectedCap > toRoomExpectedCap)
            {
                capabilities = layout.traversalCapabilities[fromRoomExpectedCap];
                exitRequirements = new ExitAbstract(exit, fromRoom,
                    LayoutExtensions.GetRandomSuitableRequirements(random, capabilities, exit.toExit, fromRoom.environmentalEffect), layout.password);
                entranceRequirement = new ExitAbstract(entrance, toRoom, capabilities.lastGainedAffordance, layout.password);
            }
            else
            {
                capabilities = layout.traversalCapabilities[toRoomExpectedCap];
                exitRequirements = new ExitAbstract(exit, fromRoom, capabilities.lastGainedAffordance, layout.password);
                entranceRequirement = new ExitAbstract(entrance, toRoom,
                    LayoutExtensions.GetRandomSuitableRequirements(random, capabilities, entrance.toExit, toRoom.environmentalEffect), layout.password);
            }

            if (exit.CanSupportExitAbstract(exitRequirements) && entrance.CanSupportExitAbstract(entranceRequirement))
            {
                fromRoom.exits.Add(exitRequirements);
                toRoom.exits.Add(entranceRequirement);
            }
        }
    }

    public static void TryConnectRoomToNeighborsHaphazard(this RoomLayout layout, MicrosoftRandom random,
        RoomAbstract room)
    {
        if (room.assignedRoomInfo == null ||
            (room.assignedRoomInfo.roomType == RoomType.ItemRoom && room.majorItem != 0))
        {
            return;
        }

        var unusedExits = room.GetAllUnusedExits();
        var pattern = layout.pattern;
        var environment = room.assignedRoomInfo.environmentType;

        foreach (var exit in unusedExits)
        {
            if (room.minorItems.Any(i => i.spawnInfo.conflictingExits.Any(e => e == exit.posDir))) continue;

            var targetPos = room.GetExitTarget(exit);
            var targetRoom = layout.GetRoomAtPositon(targetPos);
            if (targetRoom == null || !room.AllowHaphazardConnection(layout, targetRoom, out var capabilities)) continue;

            var usableExits = targetRoom.GetUsableUnusedExits(layout.grid, new List<RoomAbstract> { room }, null);
            if (usableExits.Count <= 0) continue;
            var entrance = usableExits.Find(e =>
                e.direction == exit.direction.Opposite() &&
                e.localGridPosition == targetRoom.GetLocalPosition(targetPos));

            var alwaysConnect = (environment == EnvironmentType.Glitch || environment == EnvironmentType.BeastGuts) &&
                                targetRoom.assignedRoomInfo.roomType == RoomType.None &&
                                !room.IsConnectedTo(layout.grid, targetRoom);

            if (entrance == null ||
                (!alwaysConnect && !(random.value < pattern.chanceToConnectNeighborRooms))) continue;
            //Debug.Log(room.roomID + " connected to " + targetRoom.roomID);
            var exitRequirements = new ExitAbstract(exit, room, capabilities.lastGainedAffordance, layout.password);
            var entranceRequirements =
                new ExitAbstract(entrance, targetRoom, capabilities.lastGainedAffordance, layout.password);
            if (!exit.CanSupportExitAbstract(exitRequirements) ||
                !entrance.CanSupportExitAbstract(entranceRequirements)) continue;
            room.exits.Add(exitRequirements);
            targetRoom.exits.Add(entranceRequirements);
        }
    }

    public static int GetSpecialRoomCapabilitiesIndex(this RoomLayout layout, MicrosoftRandom random,
        RoomAbstract branchRoom, RoomAbstract specialRoom, int stepsTaken, int minRandIndex, int maxRandIndex)
    {
        var reachableMax = layout.traversalCapabilities.Count - (stepsTaken > 2 ? 1 : 2);
        maxRandIndex = Mathf.Max(minRandIndex, Mathf.Min(maxRandIndex, reachableMax));

        //maxRandIndex is the highest index wanted, not a count - every caller passes 1 as the low end
        var possibleCapabilities =
            layout.traversalCapabilities.GetRange(minRandIndex, maxRandIndex - minRandIndex + 1);
        possibleCapabilities.RemoveAll((c) =>
            c.lastGainedAffordance.requiredEnvironmentalResistance != EnvironmentalEffect.None);
        int randomCapabilityIndex;
        if (possibleCapabilities.Count > 0)
        {
            randomCapabilityIndex = layout.traversalCapabilities.IndexOf(random.Pick(possibleCapabilities));
        }
        else
        {
            return branchRoom.expectedCapabilitiesIndex;
        }

        if (stepsTaken > 0 && randomCapabilityIndex > branchRoom.expectedCapabilitiesIndex &&
            branchRoom.ExpectedCapabilities(layout.traversalCapabilities).environmentalResistance == EnvironmentalEffect.None)
        {
            var expectedIndex = randomCapabilityIndex;

            //covers special circumstance where the top of the special room is exactly
            //1 space below the bottom of the branch room and wants to use a jump ability.                        
            var specialRoomBounds = specialRoom.gridBounds;
            var branchRoomBounds = branchRoom.gridBounds;

            if (Mathf.Approximately(specialRoomBounds.yMax, branchRoomBounds.yMin + 1) &&
                specialRoomBounds.xMin >= branchRoomBounds.xMin &&
                specialRoomBounds.xMax <= branchRoomBounds.xMax)
            {
                var targetCapabilities = layout.traversalCapabilities[expectedIndex];
                if (targetCapabilities.lastGainedAffordance.minEffectiveJumpHeight > Constants.startingMaxJumpHeight)
                {
                    var e = expectedIndex;
                    expectedIndex = e > 0 ? e - 1 : e + 1;
                }
            }

            if (branchRoom.expectedCapabilitiesIndex > expectedIndex)
            {
                expectedIndex = branchRoom.expectedCapabilitiesIndex;
            }

            return expectedIndex;
        }
        else
        {
            return branchRoom.expectedCapabilitiesIndex;
        }
    }

    public static RoomAbstract FindBestSpecialRoomBranch(this RoomLayout layout, MicrosoftRandom random,
        List<RoomAbstract> potentialBranches, bool forceBossAndTraversalPaths,
        int minExpectedCap = 0, int maxExpectedCap = 7)
    {
        if (potentialBranches.Count == 0)
        {
            Debug.LogError("FindBestSpecialRoomBranch passed an empty list of potentialBranches!");
            return null;
        }

        var preferredBranches = potentialBranches.FindAll(r =>
            (r.HasUsableUnusedExitsInUnusedSpaces(layout.grid) || (r.branchRoom && r.exits.Count == 1)) &&
            r.expectedCapabilitiesIndex <= maxExpectedCap && r.expectedCapabilitiesIndex >= minExpectedCap);

        if (forceBossAndTraversalPaths && preferredBranches.Count > 0)
        {
            var wallCreep = preferredBranches.FirstOrDefault(r => r.assignedRoomInfo.boss == BossName.WallCreep);
            if (wallCreep != null)
            {
                return wallCreep;
            }

            var travPaths = preferredBranches.FindAll(r =>
                r.assignedRoomInfo.traversalPaths.Count > 0 && (r.width * r.height) == 2);
            if (travPaths.Count > 0)
            {
                return random.Pick(travPaths);
            }
        }

        if (preferredBranches.Count == 0)
        {
            preferredBranches = potentialBranches;
        }

        var bestExitRatio = 0f;
        var bestRooms = new List<RoomAbstract>();
        var tripleExits = false;

        foreach (var room in preferredBranches)
        {
            var expectedCap = room.expectedCapabilitiesIndex;
            if (expectedCap > maxExpectedCap || expectedCap < minExpectedCap) continue;

            var exits = room.GetUsableUnusedExits(layout.grid, null, null);
            float usableExits = exits.Count;
            var usableExitRatio = usableExits / room.assignedRoomInfo.possibleExits.Count;
            var hasUnusedEndSpace = false;

            if (room.branchRoom && room.exits.Count == 1 && usableExits > 0)
            {
                if (!Mathf.Approximately(bestExitRatio, 1))
                {
                    bestExitRatio = 1;
                    bestRooms.Clear();
                }

                bestRooms.Add(room);
                continue;
            }

            if (usableExits >= 3 && room.width != room.height && (room.width == 1 || room.height == 1))
            {
                if (room.width > room.height)
                {
                    hasUnusedEndSpace = exits.FindAll(e => e.localGridPosition.x == 0).Count == 3 ||
                                        exits.FindAll(e => e.localGridPosition.x == room.width - 1).Count == 3;
                }
                else
                {
                    hasUnusedEndSpace = exits.FindAll(e => e.localGridPosition.y == 0).Count == 3 ||
                                        exits.FindAll(e => e.localGridPosition.y == room.height - 1).Count == 3;
                }

                if (hasUnusedEndSpace && !tripleExits)
                {
                    bestRooms.Clear();
                    bestExitRatio = usableExitRatio;
                    tripleExits = true;
                }
            }

            if (!tripleExits || hasUnusedEndSpace)
            {
                if (usableExitRatio > bestExitRatio)
                {
                    bestExitRatio = usableExitRatio;
                    bestRooms.Clear();
                    bestRooms.Add(room);
                }
                else if (Mathf.Approximately(usableExitRatio, bestExitRatio))
                {
                    bestRooms.Add(room);
                }
            }
        }

        return random.Pick(bestRooms.Count > 0 ? bestRooms : preferredBranches);
    }

    public static RoomAbstract TryPlaceSpecialRoom(this RoomLayout layout, MicrosoftRandom random,
        RoomAbstract branchRoom, List<RoomInfo> specialRoomInfos, int maxDesiredSteps,
        out int stepsTaken)
    {
        var unusedExits = branchRoom.GetUsableUnusedExits(layout.grid, null, null);
        var preferredExits = unusedExits.Where(exit => branchRoom.exits.All(e => e.localGridPosition != exit.localGridPosition)).ToList();

        /*Picking a door here decides only where the walk sets off from and which way it heads - both are
         * needed, since two doors facing the same way leave a multi-cell room from different cells. It is
         * not a claim on that door: the route is worked out later by GetPath, from scratch, and may well
         * leave through a different one. Nothing downstream may assume this exit is the one that gets used.*/
        var departure = random.Pick(preferredExits.Count > 0 ? preferredExits : unusedExits);
        var walkHeading = departure.direction;
        var walkOrigin = branchRoom.GetExitTarget(departure);

        //don't move the item room back towards where it came from
        var possibleDirections = Enum.GetValues(typeof(Direction)).Cast<Direction>().ToList()
            .FindAll(d => d != Direction.None && d != walkHeading.Opposite());
        var lastDirection = Direction.None;
        var desiredSteps = maxDesiredSteps > 2 ? random.Range(2, maxDesiredSteps + 1) : //max Exclusive
            maxDesiredSteps;
        
        var roomPosition = walkOrigin;

        stepsTaken = 0;

        for (var p = 0; p < desiredSteps; p++)
        {
            var tryDirections = possibleDirections.ToList(); //copyList
            var newPosition = roomPosition;

            var success = false;
            var forcePreferred = lastDirection != walkHeading;
            while (!success && tryDirections.Count > 0)
            {
                Direction tryDirection;
                if (forcePreferred)
                {
                    forcePreferred = false;
                    tryDirection = walkHeading;
                }
                else
                {
                    tryDirection = random.Pick(tryDirections);
                }

                newPosition += tryDirection.ToInt2D();
                if (layout.ContainsPosition(newPosition, branchRoom.assignedRoomInfo.environmentType) &&
                    layout.GetRoomAtPositon(newPosition) == null)
                {
                    stepsTaken++;
                    lastDirection = tryDirection;
                    roomPosition = newPosition;
                    success = true;
                }
                else
                {
                    newPosition = roomPosition;
                    tryDirections.Remove(tryDirection);
                }
            }
        }

        var usableRoomInfos = specialRoomInfos.FindAll(r => r.HasPossibleExitInDirection(walkHeading.Opposite()));

        RoomAbstract specialRoom = null;
        while (specialRoom == null && usableRoomInfos.Count > 0)
        {
            var specialRoomInfo = random.Pick(usableRoomInfos);
            usableRoomInfos.Remove(specialRoomInfo);

            if (!layout.ValidRoomPlacement(roomPosition, specialRoomInfo.size)) continue;
            specialRoom = new RoomAbstract(specialRoomInfo, roomPosition);
            var usableExits = specialRoom.GetUsableUnusedExits(layout.grid, new List<RoomAbstract> { branchRoom },
                (e) => e.direction == walkHeading.Opposite());
            if (usableExits != null && usableExits.Count != 0) continue;
            specialRoom = null;
        }

        return specialRoom;
    }

    public static void ConvolutePath(this RoomGrid grid, MicrosoftRandom random, List<Int2D> path,
        Rect limit)
    {
        //explore starting with second node all the way to the next til last node
        for (var i = 1; i < path.Count - 2; i++)
        {
            var start = path[i - 1];
            var middle = path[i];
            var end = path[i + 1];
            var extension = path[i + 2];

            //looking for 4 positions in a straight line
            if (grid.RoomAt(start) != null) continue;
            if (grid.RoomAt(middle) != null) continue;
            if (grid.RoomAt(end) != null) continue;
            if (grid.RoomAt(extension) != null) continue;

            bool CanShift(Int2D p)
            {
                return !path.Contains(p) && limit.ContainsGridPosition(p) && grid.RoomAt(p) == null;
            }

            void Shift(Int2D dir)
            {
                // [0]   [1]   [2]
                //(1,1) (1,2) (1,3)
                path[i] = middle + dir;
                //(1,1) (2,2) (1,3)
                path.Insert(i, start + dir);
                //(1,1) (2,1), (2,2) (1,3)
                path.Insert(i + 2, end + dir);
                // [0]   [1]    [2]    [3]    [4]
                //(1,1) (2,1), (2,2), (2,3), (1,3)
                i += 3; //i was 1 and is now 4;
            }

            if (start.x == middle.x && middle.x == end.x && end.x == extension.x)
            {
                var right = CanShift(start + Int2D.right) &&
                            CanShift(middle + Int2D.right) &&
                            CanShift(end + Int2D.right);
                var left = CanShift(start + Int2D.left) &&
                           CanShift(middle + Int2D.left) &&
                           CanShift(end + Int2D.left);
                if (right && (!left || random.value > 0.5f))
                {
                    Shift(Int2D.right);
                    continue;
                }

                if (left)
                {
                    Shift(Int2D.left);
                    continue;
                }
            }

            if (start.y == middle.y && middle.y == end.y && end.y == extension.y)
            {
                var up = CanShift(start + Int2D.up) &&
                         CanShift(middle + Int2D.up) &&
                         CanShift(end + Int2D.up);
                var down = CanShift(start + Int2D.down) &&
                           CanShift(middle + Int2D.down) &&
                           CanShift(end + Int2D.down);
                if (up && (!down || random.value > 0.5f))
                {
                    Shift(Int2D.up);
                    continue;
                }

                if (down)
                {
                    Shift(Int2D.down);
                }
            }
        }
    }

    public static RoomAbstract TryPlaceOffExistingRoom(this RoomLayout layout, MicrosoftRandom random,
        RoomAbstract existingRoom, Vector2 direction, List<RoomInfo> roomInfosList,
        TraversalCapabilities exitCapabilities, TraversalCapabilities entranceCapabilities)
    {
        RoomAbstract room = null;

        var possibleExits = existingRoom.GetAllUnusedExits();
        var preferredExits = possibleExits.FindAll(e => e.FitsDirection(direction));

        if (preferredExits.Count == 0)
        {
            preferredExits.AddRange(possibleExits);
            possibleExits.Clear();
        }

        while (preferredExits.Count > 0)
        {
            var inUnusedSpaces =
                preferredExits.FindAll((e) => !existingRoom.HasExitInLocalGridPosition(e.localGridPosition));

            var bestExit = random.Pick(inUnusedSpaces.Count > 0 ? inUnusedSpaces : preferredExits);

            var entranceDirection = bestExit.direction.Opposite();

            preferredExits.Remove(bestExit);

            if (preferredExits.Count == 0 && possibleExits.Count != 0)
            {
                preferredExits.AddRange(possibleExits);
                possibleExits.Clear();
            }

            var bestExitTarget = existingRoom.GetExitTarget(bestExit);
            var validRooms = roomInfosList.FindAll(e =>
                e.requiredExits.Count > 0
                    ? e.HasRequiredExitInDirection(entranceDirection)
                    : e.HasPossibleExitInDirection(entranceDirection));

            if (validRooms.Count <= 0)
            {
                continue;
            }

            var roomInfo = random.Pick(validRooms);
            var bestEntrance = roomInfo.FindBestEntrance(entranceDirection, direction);

            if (bestEntrance == null) continue;
            room = layout.grid.TryPlaceRoomByEntrance(roomInfo, bestExitTarget, bestEntrance, null, true);

            var password = layout.password;
            if (room == null) continue;
            var exitReq = LayoutExtensions.GetRandomSuitableRequirements(random, exitCapabilities, bestExit.toExit,
                existingRoom.environmentalEffect);
            existingRoom.exits.Add(new ExitAbstract(bestExit, existingRoom, exitReq, password));
            room.exits.Add(new ExitAbstract(bestEntrance, room,
                LayoutExtensions.GetRandomSuitableRequirements(random, entranceCapabilities, bestEntrance.toExit,
                    room.environmentalEffect), password));

            room.parentPath = existingRoom.parentPath;
            var minIndex = layout.GetIndexOfFirstSuitableCapabilities(exitReq);
            room.expectedCapabilitiesIndex = existingRoom.expectedCapabilitiesIndex > minIndex
                ? existingRoom.expectedCapabilitiesIndex
                : minIndex;

            if (roomInfo.traversalPaths.Count > 0)
            {
                foreach (var t in roomInfo.traversalPaths)
                {
                    var limitations = t.limitations;
                    room.traversalPathRequirements.Add(LayoutExtensions.GetRandomSuitableRequirements(random, entranceCapabilities,
                        limitations, room.environmentalEffect));
                }
            }

            break;
        }

        return room;
    }

    public static RoomAbstract TryPlaceBranchRoom(this RoomLayout layout, MicrosoftRandom random,
        Int2D start, Int2D end, float t, RoomLists roomList, TraversalCapabilities currentCapabilities)
    {
        RoomAbstract branchingRoom = null;

        //var direction = (end - start).Vector2().normalized;
        var branchingPosition = Int2D.Lerp(start, end, t);

        if (!layout.MovePositionAwayFromRooms(ref branchingPosition, Buffer2D.one, Int2D.Direction(start, end)))
        {
            return null;
        }

        var branchingRoomInfos = roomList.generalRoomInfos.FindAll(r =>
            layout.ValidRoomPlacement(branchingPosition, r.size) && r.SuitableBranchingRoom(currentCapabilities));

        while (branchingRoom == null && branchingRoomInfos.Count > 0)
        {
            var branchingRoomInfo = layout.WeightedRoomPick(branchingRoomInfos, random, true);
            branchingRoomInfos.Remove(branchingRoomInfo);

            if (layout.ValidRoomPlacement(branchingPosition, branchingRoomInfo.size, 1))
            {
                branchingRoom = new RoomAbstract(branchingRoomInfo, branchingPosition)
                {
                    branchRoom = true,
                    expectedCapabilitiesIndex = layout.traversalCapabilities.IndexOf(currentCapabilities)
                };

                foreach (var t1 in branchingRoomInfo.traversalPaths)
                {
                    var limitations = t1.limitations;
                    branchingRoom.traversalPathRequirements.Add(LayoutExtensions.GetRandomSuitableRequirements(random, currentCapabilities,
                        limitations, branchingRoom.environmentalEffect));
                }
            }
        }

        return branchingRoom;
    }

    public static bool GetValidPathEndPosition(out Int2D pathEndPosition, Vector2 startPosition,
        float pathLength, ref Vector2 direction, Rect limit)
    {
        pathEndPosition = (startPosition + direction * pathLength).Int2D();
        if (limit.ContainsGridPosition(pathEndPosition)) return true;

        //try to angle up
        var angle = 0;
        Int2D newPosition;
        var originalDirection = direction;
        while (angle <= 36)
        {
            angle += 3;
            direction = (Quaternion.Euler(0, 0, angle) * originalDirection).normalized;
            newPosition = (startPosition + direction * pathLength).Int2D();
            if (limit.ContainsGridPosition(newPosition))
            {
                pathEndPosition = newPosition;
                return true;
            }
        }

        //try to angle down
        while (angle >= -36)
        {
            angle -= 3;
            direction = (Quaternion.Euler(0, 0, angle) * originalDirection).normalized;
            newPosition = (startPosition + direction * pathLength).Int2D();
            if (limit.ContainsGridPosition(newPosition))
            {
                pathEndPosition = newPosition;
                return true;
            }
        }

        direction = originalDirection;
        Debug.LogWarning("GetValidPathEndPosition could not get a valid end position!");
        return false;
    }

    public static void GetEnvironmentalEffect(MicrosoftRandom random, RoomAbstract start, RoomAbstract end,
        TraversalCapabilities currentCapabilities, EnvironmentType environmentType,
        out EnvironmentalEffect environmentalEffect, out bool useAltTileset, out int altPalette)
    {
        environmentalEffect = currentCapabilities.lastGainedAffordance.requiredEnvironmentalResistance;
        var prohibitedEnvTypes = new HashSet<EnvironmentType>
            { EnvironmentType.Surface, EnvironmentType.ForestSlums, EnvironmentType.BeastGuts, EnvironmentType.Glitch };

        if (prohibitedEnvTypes.Contains(environmentType))
        {
            if (environmentalEffect != EnvironmentalEffect.None)
            {
                Debug.LogWarning("WOAH! PROHIBITED AREA ASSIGNED ENVIRONMENTAL EFFECT!!!!");
                environmentalEffect = EnvironmentalEffect.None;
                if (start.assignedRoomInfo.environmentType == environmentType)
                    start.environmentalEffect = EnvironmentalEffect.None;
                if (end.assignedRoomInfo.environmentType == environmentType)
                    end.environmentalEffect = EnvironmentalEffect.None;
            }
        }
        else if (environmentalEffect == EnvironmentalEffect.None)
        {
            if (end.environmentalEffect != EnvironmentalEffect.None)
            {
                environmentalEffect = end.environmentalEffect;
            }
            else if
                (currentCapabilities.environmentalResistance !=
                 0 && //Can the current capabilities support any env effects?
                 end.assignedRoomInfo.roomType !=
                 RoomType.Shop && //Robots wouldn't set of shops beyond paths that are underwater, in darkness, or in extreme heat
                 currentCapabilities.effectiveJumpHeight <
                 16 && //Don't set Env Effects for high jump paths, water can cause trouble
                 random.value > 0.66f) // 1 in 3 chance to add environmental effects to paths after the main one
            {
                environmentalEffect = random.Pick(currentCapabilities.environmentalResistance.GetFlags().ToList());

                //Assign environmental effect to end if it supports it
                if (end.assignedRoomInfo.roomType != RoomType.MegaBeast &&
                    end.assignedRoomInfo.roomType != RoomType.BossRoom)
                {
                    end.environmentalEffect = environmentalEffect;
                }
            }
        }

        //use alt factory tileset (ruins) for areas with heat, darkness, confusion, water, etc.
        useAltTileset = environmentType == EnvironmentType.Factory && environmentalEffect.RequiresTraversalAbility();

        if (environmentalEffect == EnvironmentalEffect.None)
        {
            if (environmentType == EnvironmentType.Cave ||
                environmentType == EnvironmentType.Factory && random.value > 0.5)
            {
                useAltTileset = true;

                //Always add funky lightning to ruined factory if it doesn't have another effect already
                if (environmentType == EnvironmentType.Factory && environmentalEffect == EnvironmentalEffect.None)
                {
                    environmentalEffect = random.value > 0.5f ? EnvironmentalEffect.Strobe : EnvironmentalEffect.Pulse;
                }
            }

            //Add fog to random Cave and Buried City paths
            if ((environmentType == EnvironmentType.Cave || environmentType == EnvironmentType.BuriedCity) &&
                (environmentalEffect == EnvironmentalEffect.None && random.value > 0.5f))
            {
                environmentalEffect = EnvironmentalEffect.Fog;
            }
        }

        altPalette = 0;
        if (environmentalEffect != EnvironmentalEffect.Heat)
        {
            switch (environmentType)
            {
                case EnvironmentType.ForestSlums:
                    altPalette = random.Range(0, 2);
                    break;
                case EnvironmentType.CoolantSewers:
                case EnvironmentType.Surface:
                    altPalette = random.Range(0, 3);
                    break;
                case EnvironmentType.Factory:
                case EnvironmentType.Cave:
                case EnvironmentType.BuriedCity:
                    altPalette = random.Range(0, 4);
                    break;
            }
        }

        //if this is a brand new start room (likely at the beginning of a hub), make it match the rest of the path.
        if (start.exits.Count == 0)
        {
            start.environmentalEffect = environmentalEffect;
            start.altPalette = altPalette;
            start.useAltTileset = useAltTileset;
        }

        end.altPalette = altPalette;
        end.useAltTileset = useAltTileset;
    }

    public static RoomAbstract TryPlaceRoomByEntrance(this RoomGrid grid, RoomInfo roomInfo,
        Int2D entrancePosition, ExitLimitations entrance, RoomAbstract pathTarget = null,
        bool allowAnyConnections = false)
    {
        var newRoomPosition = entrancePosition;
        var bestEntranceGridPosition = new Int2D(newRoomPosition.x + entrance.localGridPosition.x,
            newRoomPosition.y - (roomInfo.size.y - 1 - entrance.localGridPosition.y));
        newRoomPosition += entrancePosition - bestEntranceGridPosition;

        if (!grid.ValidRoomPlacement(newRoomPosition, roomInfo.size)) return null;
        var roomAbstract = new RoomAbstract(roomInfo, newRoomPosition);
        
        var requiredExitBlocked = false;
        foreach (var exit in roomInfo.requiredExits)
        {
            if (exit.MatchesPosAndDir(entrance))
            {
                continue;
            }

            var exitTarget = roomAbstract.GetExitTarget(exit);
            var room = grid.RoomAt(exitTarget);
            if (room == null || (pathTarget != null && room == pathTarget &&
                                 pathTarget.CanConnectToExit(exitTarget, exit.direction))) continue;
            if (allowAnyConnections && room.CanConnectToExit(exitTarget, exit.direction)) continue;
            requiredExitBlocked = true;
            break;
        }

        return requiredExitBlocked ? null : roomAbstract;
    }

    public static RoomAbstract TryPlaceRoomByEntrance(this RoomGrid grid, RoomInfo roomInfo,
        Int2D entrancePosition, ExitLimitations entrance, List<Int2D> permittedReqExitPositions,
        List<RoomAbstract> permittedRequiredExitRooms)
    {
        var newRoomPosition = entrancePosition;
        var bestEntranceGridPosition = new Int2D(newRoomPosition.x + entrance.localGridPosition.x,
            newRoomPosition.y - (roomInfo.size.y - 1 - entrance.localGridPosition.y));
        newRoomPosition += entrancePosition - bestEntranceGridPosition;

        if (grid.ValidRoomPlacement(newRoomPosition, roomInfo.size))
        {
            var roomAbstract = new RoomAbstract(roomInfo, newRoomPosition);

            foreach (var exit in roomInfo.requiredExits)
            {
                if (exit.MatchesPosAndDir(entrance))
                {
                    continue;
                }

                var exitTarget = roomAbstract.GetExitTarget(exit);

                if (!permittedReqExitPositions.Contains(exitTarget)) return null;

                var room = grid.RoomAt(exitTarget);

                if (room != null && !permittedRequiredExitRooms.Contains(room)) return null;
            }

            return roomAbstract;
        }

        return null;
    }
}
