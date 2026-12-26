using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Runtime.CompilerServices;

/// <summary>
/// The passes over a finished layout: swapping repeated rooms for unused ones, and stamping door ids,
/// lighting and hazard flags.
/// </summary>
public static class LayoutFinishing
{
    /// <summary>
    /// Clears the water jump requirements from a room's doors and traversal paths.
    /// </summary>
    private static void ClearWaterJumps(RoomAbstract room)
    {
        foreach (var exit in room.exits)
        {
            if (exit.toExit is not { minWaterJumpHeight: > 0 }) continue;
            exit.toExit = new TraversalRequirements(exit.toExit) { minWaterJumpHeight = 0 };
        }

        for (var i = 0; i < room.traversalPathRequirements.Count; i++)
        {
            var requirements = room.traversalPathRequirements[i];
            if (requirements is not { minWaterJumpHeight: > 0 }) continue;
            room.traversalPathRequirements[i] = new TraversalRequirements(requirements) { minWaterJumpHeight = 0 };
        }
    }

    /// <summary>
    /// Checks every room against its room data, then stamps door and permanent-object ids, lighting, hazard
    /// flags on doors, and pre-boss rooms. False when a room does not match its data.
    /// </summary>
    public static bool FinishLayout(RoomLayout layout, MicrosoftRandom random)
    {
        var permObjID = 0;
        var doorID = 0;

        var layoutCompletedSuccessfully = true;

        foreach (var room in layout.roomAbstracts)
        {
            var result = room.assignedRoomInfo.MatchesAbstract(layout, room);

            if (room.exits.Count == 0)
            {
                throw new Exception("Seed (" + layout.seed + "): room.assignedRoomInfo (" +
                                    room.assignedRoomInfo.sceneName + ") at " + room.gridPosition + " has no exits!");
            }

            if (result != RoomMatchResult.Success)
            {
                layoutCompletedSuccessfully = false;
                Debug.LogError("Seed (" + layout.seed + "): room.assignedRoomInfo (" +
                               room.assignedRoomInfo.sceneName + ") at " + room.gridPosition +
                               " has something wrong with it!");
                Debug.LogError(result.ToString());

                if (result == RoomMatchResult.MinorItemMismatch)
                {
                    Debug.LogError("Minor Item Along Path?: " + room.assignedRoomInfo.minorItemAlongPathOnly);
                    Debug.LogError("Minor Item Locations Count? " + room.assignedRoomInfo.minorItemLocations.Count);
                }
            }

            if (room.assignedRoomInfo.permanentStateObjectCount > 0)
            {
                room.permanentStateObjectGlobalIds = new List<int>();
                for (var i = 0; i < room.assignedRoomInfo.permanentStateObjectCount; i++)
                {
                    room.permanentStateObjectGlobalIds.Add(permObjID);
                    permObjID++;
                }
            }

            var environmentType = room.assignedRoomInfo.environmentType;
            if (environmentType == EnvironmentType.BuriedCity &&
                room.environmentalEffect is EnvironmentalEffect.None or EnvironmentalEffect.Fog)
            {
                room.light = 0.5f;
            }
            else if (environmentType != EnvironmentType.Surface &&
                     environmentType != EnvironmentType.ForestSlums &&
                     environmentType != EnvironmentType.BeastGuts &&
                     environmentType != EnvironmentType.Glitch)
            {
                room.light = random.Range(0.8f, 1);
            }

            if ((layout.pattern && layout.pattern.chanceToConnectNeighborRooms > 0) ||
                environmentType == EnvironmentType.BeastGuts ||
                environmentType == EnvironmentType.Glitch)
            {
                layout.TryConnectRoomToNeighborsHaphazard(random, room);
            }

            #region Safety Checks

#if DEBUG
            if (room.HasUnusedSpaces())
            {
                if (room.assignedRoomInfo.boss == BossName.WallCreep ||
                    (room.assignedRoomInfo.traversalPaths.Count > 0 && room.width * room.height == 2 &&
                     room.HasUsableUnusedExitsInUnusedSpaces(layout.grid)))
                {
                    layout.LogError(room.assignedRoomInfo.sceneName + " has unused spaces and really shouldn't!" +
                                    (room.wasReplaced ? " (replaced room)" : ""));
                }
            }

            if (room.assignedRoomInfo.environmentType != EnvironmentType.BeastGuts && room.exits.Count <= 1 &&
                room.assignedRoomInfo.roomType == RoomType.None)
            {
                layout.LogError(room.assignedRoomInfo.sceneName + " is a dead end! Branch Room: " + room.branchRoom);
            }

            //Check for bad traversal path rooms
            for (var i = 0; i < room.traversalPathRequirements.Count; i++)
            {
                var travPathReq = room.traversalPathRequirements[i];
                if (travPathReq.CapabilitiesSufficient(room.ExpectedCapabilities(layout.traversalCapabilities)))
                    continue;
                //check to see if there are doors on both sides of the patch that lead to rooms that have the same expected capabilities as this room
                var p = room.assignedRoomInfo.traversalPaths[i];
                var toSameExCap = false;
                var fromSameExCap = false;
                foreach (var ex in room.exits)
                {
                    var target = layout.GetRoomAtPositon(ex.TargetPosition());
                    if (target.expectedCapabilitiesIndex == room.expectedCapabilitiesIndex)
                    {
                        if (!toSameExCap)
                        {
                            toSameExCap = p.to.AllGridPositions().Any(gp => gp == ex.localGridPosition);
                        }

                        if (!fromSameExCap)
                        {
                            fromSameExCap = p.from.AllGridPositions().Any(gp => gp == ex.localGridPosition);
                        }
                    }

                    if (toSameExCap && fromSameExCap)
                    {
                        throw layout.Failure("Layout has expected capabilities that are insufficient in room " +
                                             room.assignedRoomInfo.sceneName + " at " + room.gridPosition);
                    }
                }
            }
#endif

            #endregion

            var connectedToBossRoom = false;
            var allExitsToDarkness = true;
            var allExitsToHeat = true;
            var allExitsToConfusion = true;
            var allExitsToWater = true;
            foreach (var exit in room.exits)
            {
                var destination = layout.GetRoomAtPositon(exit.TargetPosition());

                #region Safety Checks

#if DEBUG
                if (destination == null)
                {
                    throw layout.Failure("Layout has an exit to nowhere in room at " + exit.globalGridPosition);
                }

                if (layout.gameMode != GameMode.BossRush &&
                    destination.assignedRoomInfo.environmentType != environmentType &&
                    destination.assignedRoomInfo.roomType != RoomType.TransitionRoom &&
                    destination.assignedRoomInfo.roomType != RoomType.StartingRoom &&
                    room.assignedRoomInfo.roomType != RoomType.TransitionRoom &&
                    room.assignedRoomInfo.roomType != RoomType.StartingRoom)
                {
                    throw layout.Failure("Layout has a room that connects to an environment it shouldn't at " +
                                         room.gridPosition + ".");
                }

                if (!destination.HasExistingExitToGridPosition(exit.globalGridPosition))
                {
                    throw layout.Failure("Layout has an exit with no reciprocal exit at " + exit.globalGridPosition);
                }

                foreach (var minorItem in room.minorItems)
                {
                    if (minorItem.spawnInfo.conflictingExits.Any(p =>
                            p.direction == exit.direction && p.position == exit.localGridPosition))
                    {
                        throw layout.Failure("Layout has an exit that conflicts with a minor item at " +
                                             exit.globalGridPosition);
                    }
                }
#endif

                #endregion

                if (destination != null)
                {
                    if (destination.environmentalEffect == EnvironmentalEffect.Darkness)
                    {
                        room.light = 0.5f;
                    }
                    else
                    {
                        allExitsToDarkness = false;
                    }

                    if (destination.environmentalEffect == EnvironmentalEffect.Heat)
                    {
                        exit.toHeatRoom = true;
                    }
                    else
                    {
                        allExitsToHeat = false;
                    }

                    if (destination.environmentalEffect == EnvironmentalEffect.Confusion)
                    {
                        exit.toConfusionRoom = true;
                    }
                    else
                    {
                        allExitsToConfusion = false;
                    }

                    if (destination.environmentalEffect == EnvironmentalEffect.Underwater)
                    {
                        exit.toWaterRoom = true;
                    }
                    else
                    {
                        allExitsToWater = false;
                    }


                    if (destination.assignedRoomInfo.environmentType != EnvironmentType.Glitch &&
                        (destination.assignedRoomInfo.boss != BossName.None ||
                         destination.assignedRoomInfo.roomType == RoomType.MegaBeast))
                    {
                        exit.toBossRoom = true;
                        if (layout.gameMode != GameMode.BossRush)
                        {
                            connectedToBossRoom = true;
                            room.preBossRoom = destination.assignedRoomInfo.boss;
                        }
                    }
                }
                else
                {
                    Debug.LogWarning("No room for exit " + exit.id + " in room " + room.assignedRoomInfo.sceneName +
                                     " at " + room.gridPosition);
                }

                exit.id = doorID;
                doorID++;
            }

            if (room.assignedRoomInfo.roomType is RoomType.None or RoomType.Shrine or RoomType.TransitionRoom)
            {
                var wasUnderwater = room.environmentalEffect.HasFlag(EnvironmentalEffect.Underwater);

                if (allExitsToDarkness)
                {
                    room.environmentalEffect = EnvironmentalEffect.Darkness;
                }

                if (allExitsToConfusion)
                {
                    room.environmentalEffect = EnvironmentalEffect.Confusion;
                }

                if (allExitsToHeat)
                {
                    room.environmentalEffect = EnvironmentalEffect.Heat;
                }

                if (allExitsToWater)
                {
                    room.environmentalEffect = EnvironmentalEffect.Underwater;
                }

                if (wasUnderwater && !room.environmentalEffect.HasFlag(EnvironmentalEffect.Underwater))
                {
                    ClearWaterJumps(room);
                }
            }
#if DEBUG
            if (room.preBossRoom != BossName.None && !connectedToBossRoom)
            {
                Debug.LogError("A room not attached to a boss room is flagged as a pre-boss room");
            }
#endif
        }

        return layoutCompletedSuccessfully;
    }

    /// <summary>
    /// Swaps rooms used more than once, and bland two-door rooms, for unused rooms that fit the same slot.
    /// </summary>
    public static void ReplaceRooms(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos)
    {
        //rooms we can replace
        var canReplace = new Dictionary<string, List<RoomAbstract>>();
        //rooms used in the abstract
        var usedRooms = new HashSet<string>();

        //create a list of rooms that can be replaced and a list of all rooms used
        foreach (var a in layout.roomAbstracts)
        {
            usedRooms.Add(a.assignedRoomInfo.sceneName);

            if (a.assignedRoomInfo.traversalPaths.Count > 1) continue;

            if (a.assignedRoomInfo.environmentType != EnvironmentType.Glitch &&
                a.assignedRoomInfo.roomType == RoomType.None)
            {
                if (!canReplace.ContainsKey(a.assignedRoomInfo.sceneName))
                {
                    canReplace[a.assignedRoomInfo.sceneName] = new List<RoomAbstract>();
                }

                canReplace[a.assignedRoomInfo.sceneName].Add(a);
            }
        }

        //a list of rooms we should replace
        var shouldReplace = new List<RoomAbstract>();
        //a list of rooms added to shouldReplace because they're all exit rooms that only use 2 exits
        var blands = new HashSet<string>();
        //create a list of environments used by rooms added to shouldReplace
        var environments = new HashSet<EnvironmentType>();

        //create a list of rooms that 
        foreach (var kvp in canReplace)
        {
            if (kvp.Value.Count > 1)
            {
                var room = kvp.Value[random.Range(0, kvp.Value.Count)];
                shouldReplace.Add(room);
                environments.Add(room.assignedRoomInfo.environmentType);
            }
            else
            {
                var room = kvp.Value.First();

                if (room.exits.Count != 2 ||
                    room.traversalPathRequirements.Count != 0 ||
                    !room.assignedRoomInfo.HasAllPossibleExitsForSize()) continue;
                shouldReplace.Add(room);
                blands.Add(room.roomID);
                environments.Add(room.assignedRoomInfo.environmentType);
            }
        }

        if (shouldReplace.Count <= 0)
        {
            //Debug.Log("Found no rooms to replace.");
            return;
        }

        //Debug.Log("Found " + shouldReplace.Count + " rooms to potentially replace.");
        foreach (var env in environments)
        {
            //a list of rooms we haven't used
            var replacements = roomInfos[env].generalRoomInfos.Where(r => !usedRooms.Contains(r.sceneName)).ToList();
            //Debug.Log(replacements.Count + " potential replacements for " + env.ToString());

            //rooms that share this environment
            var roomsToReplace = shouldReplace.Where(r => r.assignedRoomInfo.environmentType == env);

            foreach (var roomAbstract in roomsToReplace)
            {
                //create pool;
                var pool = new List<RoomInfo>();
                var capabilities = roomAbstract.ExpectedCapabilities(layout.traversalCapabilities);
                var bland = blands.Contains(roomAbstract.roomID);

                foreach (var info in replacements)
                {
                    //don't replace a bland room with another bland room just because
                    if (bland && info.traversalPaths.Count == 0 &&
                        !info.traversalLimitations.requiresElevatedSmallGaps &&
                        info.HasAllPossibleExitsForSize())
                    {
                        continue;
                    }

                    if (roomAbstract.traversalPathRequirements.Count == 1 && info.traversalPaths.Count == 1)
                    {
                        var existingPath = roomAbstract.assignedRoomInfo.traversalPaths[0];
                        var newPath = info.traversalPaths[0];
                        if (existingPath.reciprocal != newPath.reciprocal) continue;
                        if (existingPath.to.minGridPosition != newPath.to.minGridPosition) continue;
                        if (existingPath.to.maxGridPosition != newPath.to.maxGridPosition) continue;
                        if (existingPath.from.minGridPosition != newPath.from.minGridPosition) continue;
                        if (existingPath.from.maxGridPosition != newPath.from.maxGridPosition) continue;
                    }

                    var result = info.MatchesAbstract(layout, roomAbstract);

                    //allow traversal path room replacements if they'd work
                    if (result == RoomMatchResult.TraversalPathRequirementMismatch)
                    {
                        if (roomAbstract.traversalPathRequirements.Count == 0 &&
                            !roomAbstract.HasUnusedSpaces() &&
                            info.traversalPaths.Count == 1 &&
                            info.traversalPaths[0].limitations
                                .CapabilitesSufficient(capabilities, roomAbstract.environmentalEffect))
                        {
                            result = RoomMatchResult.Success;
                        }
                    }

                    if (result != RoomMatchResult.Success) continue;

                    if (info.traversalLimitations.CapabilitesSufficient(capabilities,
                            roomAbstract.environmentalEffect))
                    {
                        pool.Add(info);
                    }
                }

                if (pool.Count <= 0) continue;

                var pick = pool[random.Range(0, pool.Count)];
                roomAbstract.assignedRoomInfo = pick;
                roomAbstract.wasReplaced = true;
                replacements.Remove(pick);

                //deal with traversal path room replacements
                if (roomAbstract.traversalPathRequirements.Count == 0 &&
                    pick.traversalPaths.Count == 1 &&
                    pick.traversalPaths[0].limitations
                        .CapabilitesSufficient(capabilities, roomAbstract.environmentalEffect))
                {
                    roomAbstract.traversalPathRequirements.Add(LayoutExtensions.GetRandomSuitableRequirements(random,
                        capabilities,
                        pick.traversalPaths[0].limitations, roomAbstract.environmentalEffect));
                }
            }
        }
    }
}
