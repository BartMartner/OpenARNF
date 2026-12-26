using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Runtime.CompilerServices;

/// <summary>
/// Hangs shops, shrines, teleporters, bonus items and minor items off an environment's branch rooms, and
/// paths each one back to its branch.
/// </summary>
public static class LayoutSpecialRooms
{
    public static IEnumerable AddShops(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer, MajorItemPools itemPools,
        List<AchievementID> achievements)
    {
        var envShops = SpecialRoomPolicy.AssignShopsToEnvironments(random, layout.environmentOrder, achievements);

        foreach (var kvp in envShops)
        {
            var potentialShopBranches = layout.GetExtendableRoomsForEnvironment(kvp.Key);

            foreach (var shopType in kvp.Value)
            {
                var attempt = 0;
                const int maxAttempts = 3;
                var shopAdded = false;

                while (!shopAdded && attempt < maxAttempts)
                {
                    attempt++;

                    var branchRoom = layout.FindBestSpecialRoomBranch(random, potentialShopBranches, false);
                    potentialShopBranches.Remove(branchRoom);

                    if (branchRoom == null)
                    {
                        Debug.LogError("Shops: FindBestSpecialRoomBranch failed to find a valid branch for "
                                       + kvp.Key);
                        break;
                    }

                    if (!branchRoom.HasUsableUnusedExits(layout.grid))
                    {
                        Debug.LogWarning(
                            "Shops: Picked a branch room with no usable exits. (another path likely blocked it)");
                        continue;
                    }

                    var environment = branchRoom.assignedRoomInfo.environmentType;
                    var envRoomList = roomInfos[environment];

                    var specialRoom = layout.TryPlaceSpecialRoom(random, branchRoom,
                        envRoomList.shopRoomsInfos.FindAll(r => r.shopType == shopType), 3, out var stepsTaken);

                    if (specialRoom != null)
                    {
                        specialRoom.shopOfferings =
                            GetShopOfferings(random, layout.allNonTraversalItemsAdded, itemPools.ShopPool(shopType), kvp.Key,
                                achievements);

                        foreach (var step in AddAndPathToSpecialRoom(layout, random, roomInfos, observer, branchRoom, specialRoom, () =>
                                 {
                                     specialRoom.expectedCapabilitiesIndex =
                                         layout.GetSpecialRoomCapabilitiesIndex(random, branchRoom, specialRoom,
                                             stepsTaken, 1, 3);
                                 }))
                        {
                            shopAdded = step;
                            yield return null;
                        }

                        if (shopAdded)
                        {
                            layout.allNonTraversalItemsAdded.AddRange(specialRoom.shopOfferings);
                            layout.shopItemsAdded.AddRange(specialRoom.shopOfferings);
                        }
                    }
                    else
                    {
                        Debug.LogWarning("Couldn't Place A Shop off of branch at " + branchRoom.gridPosition + ".");
                    }

                    yield return null;
                }
            }
        }
    }

    public static IEnumerable AddShrines(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer)
    {
        var envShrines = SpecialRoomPolicy.AssignShrinesToEnvironments(random, layout.environmentOrder);

        foreach (var kvp in envShrines)
        {
            var potentialShrineBranches = layout.GetExtendableRoomsForEnvironment(kvp.Key);

            foreach (var shrineType in kvp.Value)
            {
                var attempt = 0;
                const int maxAttempts = 3;
                var shrineAdded = false;

                while (!shrineAdded && attempt < maxAttempts)
                {
                    attempt++;

                    var branchRoom = layout.FindBestSpecialRoomBranch(random, potentialShrineBranches, false);
                    potentialShrineBranches.Remove(branchRoom);

                    if (branchRoom == null)
                    {
                        Debug.LogError(
                            "Shrines: FindBestSpecialRoomBranch failed to find a valid branch for environment " +
                            kvp.Key);
                        break;
                    }

                    if (!branchRoom.HasUsableUnusedExits(layout.grid))
                    {
                        Debug.LogWarning(
                            "Shrines: Picked a branch room with no usable exits. (another path likely blocked it)");
                        continue;
                    }

                    var environment = branchRoom.assignedRoomInfo.environmentType;
                    var envRoomList = roomInfos[environment];

                    var specialRoom = layout.TryPlaceSpecialRoom(random, branchRoom,
                        envRoomList.shrineRoomsInfos.FindAll(r => r.shrineType == shrineType), 3,
                        out var stepsTaken);

                    if (specialRoom != null)
                    {
                        foreach (var step in AddAndPathToSpecialRoom(layout, random, roomInfos, observer, branchRoom, specialRoom, () =>
                                 {
                                     specialRoom.expectedCapabilitiesIndex =
                                         layout.GetSpecialRoomCapabilitiesIndex(random, branchRoom, specialRoom,
                                             stepsTaken, 1, 3);
                                     if (specialRoom.expectedCapabilitiesIndex == branchRoom.expectedCapabilitiesIndex)
                                         specialRoom.environmentalEffect = branchRoom.environmentalEffect;
                                 }))
                        {
                            shrineAdded = step;
                            yield return null;
                        }
                    }
                    else
                    {
                        layout.LogWarning("Couldn't Place A Shrine off of branch at " + branchRoom.gridPosition + ".");
                    }

                    yield return null;
                }
            }
        }
    }

    public static IEnumerable AddBonusItems(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer,
        List<MajorItemInfo> availableNonTraversalItems)
    {
        //rediscover branches
        var envs = layout.environmentOrder
            .Where(env => env is not (EnvironmentType.BeastGuts or EnvironmentType.Glitch)).ToList();

        foreach (var environment in envs)
        {
            var potentialBonusItemBranches = layout.GetExtendableRoomsForEnvironment(environment);
            if (potentialBonusItemBranches.Count <= 0)
            {
                Debug.LogError(environment + " does not have a branch for a bonus item");
                continue;
            }

            var attempt = 0;
            const int maxAttempts = 3;
            var bonusItemAdded = false;
            var gatedRoomInfos = roomInfos[environment].gatedItemRoomInfos;
            var preferGated = gatedRoomInfos.Count > 0 && random.value < 0.5f;

            while (!bonusItemAdded && attempt < maxAttempts)
            {
                attempt++;

                if (potentialBonusItemBranches.Count <= 0)
                {
                    layout.LogError(environment + " ran out of branches for bonus items");
                    break;
                }

                var environment1 = environment;
                var possibleItems = availableNonTraversalItems.FindAll(item =>
                    !layout.allNonTraversalItemsAdded.Contains(item.type) &&
                    !item.restrictedEnvironments.Contains(environment1));
                var majorItem = random.Pick(possibleItems);
                //don't branch off of a room that requires capabilities beyond those of the item's max order...
                var maxCapIndex = SpecialRoomPolicy.BonusItemMaxCapabilityIndex(majorItem,
                    layout.traversalCapabilities.Count - 1);

                //a gated room is also the way out when a normal one could not be placed or pathed to
                var tryGated = gatedRoomInfos.Count > 0 && (preferGated || attempt > 1);
                var lockableBranches = tryGated
                    ? potentialBonusItemBranches.FindAll(r =>
                        r.HasUsableUnusedExits(layout.grid) &&
                        LockableRooms(layout, gatedRoomInfos, r, maxCapIndex).Count > 0)
                    : new List<RoomAbstract>();

                var branchRoom = layout.FindBestSpecialRoomBranch(random,
                    lockableBranches.Count > 0 ? lockableBranches : potentialBonusItemBranches, true, 0, maxCapIndex);
                potentialBonusItemBranches.Remove(branchRoom);

                if (branchRoom == null)
                {
                    layout.LogError("Bonus items: FindBestSpecialRoomBranch failed to find a valid branch for "
                                    + environment);
                    break;
                }

                if (!branchRoom.HasUsableUnusedExits(layout.grid))
                {
                    layout.LogWarning("Picked a branch room with no usable exits. (another path likely blocked it)");
                    continue;
                }

                RoomAbstract specialRoom = null;
                var stepsTaken = 0;
                if (lockableBranches.Count > 0)
                {
                    specialRoom = layout.TryPlaceSpecialRoom(random, branchRoom,
                        LockableRooms(layout, gatedRoomInfos, branchRoom, maxCapIndex), 4, out stepsTaken);
                }

                var gated = specialRoom != null;
                specialRoom ??= layout.TryPlaceSpecialRoom(random, branchRoom,
                    roomInfos[environment].majorItemRoomInfos, 4,
                    out stepsTaken);

                if (specialRoom != null)
                {
                    specialRoom.majorItem = majorItem.type;
                    var branchIndex = branchRoom.expectedCapabilitiesIndex;

                    foreach (var step in AddAndPathToSpecialRoom(layout, random, roomInfos, observer, branchRoom, specialRoom, () =>
                             {
                                 //you need random traversal items beyond to first one acquired to gain a bonus item
                                 specialRoom.expectedCapabilitiesIndex = gated
                                     ? branchIndex
                                     : layout.GetSpecialRoomCapabilitiesIndex(random, branchRoom, specialRoom,
                                         stepsTaken, 1, maxCapIndex);

                                 if (specialRoom.expectedCapabilitiesIndex == branchRoom.expectedCapabilitiesIndex)
                                 {
                                     specialRoom.environmentalEffect = branchRoom.environmentalEffect;
                                 }
                             }))
                    {
                        bonusItemAdded = step;
                        yield return null;
                    }

                    if (bonusItemAdded && gated && !TryLockItem(layout, random, specialRoom, branchIndex, maxCapIndex))
                    {
                        layout.LogWarning("Bonus items: the route to the gated room at " + specialRoom.gridPosition +
                                          " opens too late for its item gate.");
                        layout.Undo();
                        bonusItemAdded = false;
                    }

                    if (bonusItemAdded)
                    {
                        layout.allNonTraversalItemsAdded.Add(specialRoom.majorItem);
                        layout.bonusItemsAdded.Add(specialRoom.majorItem);
                    }
                }
                else
                {
                    layout.LogWarning("Couldn't Place A Bonus Item room off of branch at " + branchRoom.gridPosition +
                                      ".");
                }

                yield return null;
            }
        }
    }

    /// <summary>
    /// The gated rooms whose item gate would be shut to a player arriving from the branch room and open to one
    /// further along. None off a hazard room, which would be a gate of its own on the way in.
    /// </summary>
    private static List<RoomInfo> LockableRooms(RoomLayout layout, List<RoomInfo> gatedRoomInfos,
        RoomAbstract branchRoom, int maxCapIndex)
    {
        if (branchRoom.environmentalEffect.RequiresTraversalAbility()) return new List<RoomInfo>();

        return gatedRoomInfos.FindAll(info => ItemGates.Locks(info.itemGate, layout.traversalCapabilities,
            branchRoom.expectedCapabilitiesIndex, maxCapIndex).Count > 0);
    }

    /// <summary>
    /// Picks what a gated room's item gate demands. False when the route turned out to open later than the
    /// branch room, which would put a gate on the way in.
    /// </summary>
    private static bool TryLockItem(RoomLayout layout, MicrosoftRandom random, RoomAbstract room, int branchIndex,
        int maxCapIndex)
    {
        if (room.expectedCapabilitiesIndex != branchIndex) return false;

        var locks = ItemGates.Locks(room.assignedRoomInfo.itemGate, layout.traversalCapabilities, branchIndex, maxCapIndex);
        if (locks.Count == 0) return false;

        room.itemGateRequirements = random.Pick(locks);
        return true;
    }

    public static IEnumerable AddMinorItems(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer,
        List<MinorItemType> availableMinorItems)
    {
        //rediscover branches
        var envSortedHidingSpots = layout.environmentOrder
            .Where(env => env is not (EnvironmentType.BeastGuts or EnvironmentType.Glitch or EnvironmentType.GreyBox))
            .ToDictionary(env => env, _ => new List<RoomAbstract>());

        //discover hiding spots
        foreach (var room in layout.roomAbstracts)
        {
            if (room.assignedRoomInfo.environmentType is EnvironmentType.BeastGuts or EnvironmentType.Glitch)
            {
                continue;
            }

            if (room.majorItem != MajorItem.None || (room.isStartingRoom && room.width == 1 && room.height == 1))
            {
                continue;
            }

            if (room.ValidMinorItemHidingSpot())
            {
                envSortedHidingSpots[room.assignedRoomInfo.environmentType].Add(room);
            }
        }

        var envMinorItems = new Dictionary<EnvironmentType, int>
        {
            {
                layout.environmentOrder[0], layout.minorItemCount > 3 ? 3 : layout.minorItemCount
            } //2 less in surface
        };

        for (var i = 1; i < layout.environmentOrder.Length; i++)
        {
            var env = layout.environmentOrder[i];
            if (env is EnvironmentType.BeastGuts or EnvironmentType.Glitch) continue;
            envMinorItems.Add(env, 0);
        }

        var remaining = layout.minorItemCount - 3;
        if (remaining > 0)
        {
            var split = Constants.EvenSplit(remaining, envMinorItems.Count - 1);
            var keys = envMinorItems.Keys.ToList();
            for (var i = 0; i < split.Length; i++)
            {
                envMinorItems[keys[i + 1]] = split[i];
            }
        }

        var minorItemPool = GenerateMinorItemPool(random, availableMinorItems, layout.minorItemCount);
        var carryOvers = 0;
        var totalMinorItemsAdded = 0;

        foreach (var kvp in envMinorItems)
        {
            var potentialMinorItemBranches = layout.GetExtendableRoomsForEnvironment(kvp.Key);
            var potentialMinorItemHidingSpots = envSortedHidingSpots[kvp.Key];
            var preferredMinorItemHidingSpots =
                new List<RoomAbstract>(potentialMinorItemHidingSpots.Where(h => h.HasMinorItemSpotInUnusedSpace()));

            //use 1x2 and 2x1 traversal paths first
            var travPaths = preferredMinorItemHidingSpots.FindAll(r =>
                r.traversalPathRequirements.Count > 0 && r.width * r.height == 2);
            if (travPaths.Count > 0)
            {
                preferredMinorItemHidingSpots = travPaths;
            }

            var envMinorItemCount = kvp.Value + carryOvers;

            //try to make ALL the minor items in hiding spots

            var useHidingSpots = // Mathf.Clamp(envMinorItemCount, 0, potentialMinorItemHidingSpots.Count);
                Mathf.Clamp(envMinorItemCount < 3 ? envMinorItemCount : Mathf.CeilToInt(envMinorItemCount * 0.85f), 0,
                    potentialMinorItemHidingSpots.Count);

            var envItemsAdded = 0;
            var attempt = 0;
            var maxAttempts = envMinorItemCount * 3;

            while (envItemsAdded < envMinorItemCount && attempt < maxAttempts)
            {
                attempt++;

                var minorItemData = new MinorItemData(totalMinorItemsAdded);

                //do hiding spots first!
                if (envItemsAdded < useHidingSpots)
                {
                    var hidingSpot = random.Pick(preferredMinorItemHidingSpots.Count > 0
                        ? preferredMinorItemHidingSpots
                        : potentialMinorItemHidingSpots);

                    var spot = hidingSpot.GetBestMinorItemSpawn();

                    minorItemData.type = random.Pick(minorItemPool);
                    minorItemData.spawnInfo = spot;
                    hidingSpot.minorItems.Add(minorItemData);

                    if (preferredMinorItemHidingSpots.Count > 0)
                    {
                        if (!hidingSpot.HasMinorItemSpotInUnusedSpace())
                        {
                            preferredMinorItemHidingSpots.Remove(hidingSpot);
                        }
                    }

                    //if the room is full up on usable minor item spawns remove it from the potential hiding spots
                    if (!hidingSpot.ValidMinorItemHidingSpot())
                    {
                        potentialMinorItemHidingSpots.Remove(hidingSpot);
                        preferredMinorItemHidingSpots.Remove(hidingSpot);
                    }

                    envItemsAdded++;
                    totalMinorItemsAdded++;
                    minorItemPool.Remove(minorItemData.type);
                    layout.minorItemsAdded.Add(minorItemData.type);

                    yield return null;

                    continue;
                }

                if (potentialMinorItemBranches.Count <= 0)
                {
                    layout.LogError("Ran out of minor item branch rooms!");
                    continue;
                }

                var branchRoom = layout.FindBestSpecialRoomBranch(random, potentialMinorItemBranches, true);
                potentialMinorItemBranches.Remove(branchRoom);

                if (branchRoom == null)
                {
                    layout.LogError("Minor items: FindBestSpecialRoomBranch failed to find a valid branch for "
                                    + kvp.Key);
                    continue;
                }

                if (!branchRoom.HasUsableUnusedExits(layout.grid))
                {
                    layout.LogWarning("Picked a branch room with no usable exits. (another path likely blocked it)");
                    continue;
                }

                minorItemData.type = random.Pick(minorItemPool);

                var environment = branchRoom.assignedRoomInfo.environmentType;
                var envRoomList = roomInfos[environment];

                const int maxPlacementTries = 3;
                var pathAddedSuccessfully = false;
                RoomAbstract specialRoom = null;

                for (var placementTry = 0; placementTry < maxPlacementTries; placementTry++)
                {
                    specialRoom = layout.TryPlaceSpecialRoom(random, branchRoom, envRoomList.minorItemRoomInfos, 4,
                        out var stepsTaken);

                    if (specialRoom == null) break;

                    specialRoom.minorItems = new List<MinorItemData> { minorItemData };

                    layout.CreateUndo();
                    layout.Add(specialRoom, random.ZeroToMaxInt());

                    specialRoom.expectedCapabilitiesIndex =
                        layout.GetSpecialRoomCapabilitiesIndex(random, branchRoom, specialRoom, stepsTaken, 1,
                            layout.traversalCapabilities.Count - 1);
                    if (specialRoom.expectedCapabilitiesIndex == branchRoom.expectedCapabilitiesIndex)
                        specialRoom.environmentalEffect = branchRoom.environmentalEffect;

                    var result = PathStep.Continue;
                    foreach (var step in PathToSpecialRoom(layout, random, roomInfos, observer, branchRoom, specialRoom))
                    {
                        if (step != PathStep.Continue)
                        {
                            result = step;
                            layout.Undo();
                            break;
                        }

                        yield return null;
                    }

                    pathAddedSuccessfully = result == PathStep.Continue;
                    if (pathAddedSuccessfully) break;

                    if (result != PathStep.GateHadNowhereToGo)
                    {
                        break;
                    }

                    layout.LogWarning("Minor items: re-placing off branch at " + branchRoom.gridPosition +
                                      "; the gate had nowhere to go where the room first landed.");
                }

                if (pathAddedSuccessfully)
                {
                    envItemsAdded++;
                    totalMinorItemsAdded++;
                    minorItemPool.Remove(minorItemData.type);
                    layout.minorItemsAdded.Add(minorItemData.type);
                }
                else if (specialRoom == null)
                {
                    layout.LogWarning("Couldn't Place A Minor Item off of branch at " + branchRoom.gridPosition + ".");
                }

                yield return null;
            } //end while (envItemsAdded < envMinorItemCount && attempt < maxAttempts)

            carryOvers = envMinorItemCount - envItemsAdded;
        } //end foreach (var kvp in envMinorItems)

        if (totalMinorItemsAdded == layout.minorItemCount) yield break;

        layout.LogError("minorItemsAdded != layout.minorItemCount");
        layout.minorItemCount = totalMinorItemsAdded;
    }

    /// <summary>
    /// Warns if the side of the branch room the route leaves from opens later than the special room
    /// claims. Diagnostic only; generation carries on either way.
    /// </summary>
    private static void WarnIfRouteOpensAfterSpecialRoom(RoomLayout layout, RoomAbstract branchRoom,
        RoomAbstract specialRoom, Int2D routeStart, string calledBy)
    {
        var routeIndex = branchRoom.GetExpectedCapabilitiesIndex(branchRoom.GetLocalPosition(routeStart));
        if (routeIndex <= specialRoom.expectedCapabilitiesIndex) return;

        layout.LogError($"{calledBy}: route to special room {specialRoom.gridPosition} leaves branch room " +
                        $"{branchRoom.gridPosition} from a side that opens at {routeIndex}, but the special room " +
                        $"expects {specialRoom.expectedCapabilitiesIndex}!");
    }

    private static IEnumerable<bool> AddAndPathToSpecialRoom(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer, RoomAbstract branchRoom,
        RoomAbstract specialRoom,
        Action configure, [CallerMemberName] string calledBy = null)
    {
        layout.CreateUndo();
        layout.Add(specialRoom, random.ZeroToMaxInt());

        configure();

        foreach (var step in PathToSpecialRoom(layout, random, roomInfos, observer, branchRoom, specialRoom, calledBy))
        {
            if (step != PathStep.Continue)
            {
                if (step == PathStep.GateHadNowhereToGo)
                {
                    layout.LogWarning("Nowhere to place the lock on the path from " + branchRoom.gridPosition +
                                      " to special room at " + specialRoom.gridPosition + ".");
                }

                layout.LogWarning("AddRoomsToPath failed for path from " + branchRoom.gridPosition +
                                  " to special room at " + specialRoom.gridPosition);
                layout.Undo();
                yield return false;
                yield break;
            }

            yield return true;
        }

        yield return true;
    }

    private static IEnumerable<PathStep> PathToSpecialRoom(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer, RoomAbstract branchRoom,
        RoomAbstract specialRoom, [CallerMemberName] string calledBy = null)
    {
        var path = layout.GetPath(branchRoom, specialRoom);
        observer.OnPathComputed(path);
        var env = branchRoom.assignedRoomInfo.environmentType;

        if (path == null || path.Count == 0)
        {
            layout.LogWarning("Couldn't find path from " + branchRoom.gridPosition + " to shop at " +
                              specialRoom.gridPosition);
            yield return PathStep.Failed;
            yield break;
        }

        yield return PathStep.Continue;

        if (path.Count > 4 && (path[0].x == path[^1].x || path[0].y == path[^1].y))
        {
            layout.grid.ConvolutePath(random, path, layout.environmentLimits[env]);
            yield return PathStep.Continue;
        }


        if (path.Count > 2)
        {
            //if path is more than a single move from the room to branch, trim path to get accurate specialExpected
            var furthestIndex = 0;
            for (var i = 0; i < path.Count; i++)
            {
                var room = layout.GetRoomAtPositon(path[i]);

                if (room == specialRoom)
                {
                    break;
                }

                if (room != null && room.expectedCapabilitiesIndex == branchRoom.expectedCapabilitiesIndex)
                {
                    branchRoom = room;
                    furthestIndex = i;
                }
                else
                {
                    break;
                }
            }

            if (furthestIndex > 0)
            {
                path.RemoveRange(0, furthestIndex);
            }
        }

        var startPathWithLock = specialRoom.expectedCapabilitiesIndex > branchRoom.expectedCapabilitiesIndex;
        if (branchRoom.specialExpectedCapabilities != null)
        {
            var start = path.First();
            if (branchRoom.specialExpectedCapabilities.TryGetValue(branchRoom.GetLocalPosition(start),
                    out var newExpected))
            {
                if (newExpected > specialRoom.expectedCapabilitiesIndex)
                {
                    specialRoom.expectedCapabilitiesIndex = newExpected;
                    startPathWithLock = false;
                }
            }
        }

        WarnIfRouteOpensAfterSpecialRoom(layout, branchRoom, specialRoom, path.First(), calledBy);

        var result = PathStep.Continue;

        foreach (var step in LayoutPathFilling.AddRoomsToPath(layout, random, roomInfos, observer, path, env,
                     specialRoom.ExpectedCapabilities(layout.traversalCapabilities), startPathWithLock, calledBy))
        {
            if (step != PathStep.Continue)
            {
                result = step;
                break;
            }

            yield return PathStep.Continue;
        }

        if (result == PathStep.Continue) yield break;

        if (result != PathStep.GateHadNowhereToGo)
        {
            layout.LogWarning("AddRoomsToPath failed to path from " + branchRoom.gridPosition +
                              " to special room at " + specialRoom.gridPosition);
        }

        yield return result;
    }

    public static IEnumerable AddTeleporters(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer)
    {
        var forbiddenEnvironments = new[]
            { EnvironmentType.Surface, EnvironmentType.ForestSlums, EnvironmentType.BeastGuts, EnvironmentType.Glitch };
        var envs = layout.environmentOrder.Where(e => !forbiddenEnvironments.Contains(e));

        foreach (var environment in envs)
        {
            var potentialTeleporterBranches = layout.GetExtendableRoomsForEnvironment(environment);

            //don't add teleporter to connecting paths
            potentialTeleporterBranches.RemoveAll(r => layout.connectingPaths.Contains(r.parentPath));

            if (potentialTeleporterBranches.Count <= 0)
            {
                layout.LogError(environment + " does not have a branch for a teleporter");
                continue;
            }

            var attempt = 0;
            const int maxAttempts = 3;
            var teleporterAdded = false;

            while (!teleporterAdded && attempt < maxAttempts)
            {
                attempt++;

                if (potentialTeleporterBranches.Count <= 0)
                {
                    layout.LogError(environment + " ran out of branches for teleporter");
                    break;
                }

                var maxCapIndex =
                    SpecialRoomPolicy.TeleporterMaxCapabilityIndex(layout.environmentOrder, environment);

                var branchRoom =
                    layout.FindBestSpecialRoomBranch(random, potentialTeleporterBranches, true, 0, maxCapIndex);

                potentialTeleporterBranches.Remove(branchRoom);

                if (branchRoom == null)
                {
                    layout.LogError("Teleporters: FindBestSpecialRoomBranch failed to find a valid branch for "
                                    + environment);
                    break;
                }

                if (!branchRoom.HasUsableUnusedExits(layout.grid))
                {
                    layout.LogWarning("Picked a branch room with no usable exits. (another path likely blocked it)");
                    continue;
                }

                var specialRoom = layout.TryPlaceSpecialRoom(random, branchRoom,
                    roomInfos[environment].teleporterRoomInfos, 2,
                    out _);

                if (specialRoom != null)
                {
                    foreach (var step in AddAndPathToSpecialRoom(layout, random, roomInfos, observer, branchRoom, specialRoom, () =>
                             {
                                 specialRoom.expectedCapabilitiesIndex = branchRoom.expectedCapabilitiesIndex;
                                 specialRoom.environmentalEffect = branchRoom.environmentalEffect;
                             }))
                    {
                        teleporterAdded = step;
                        yield return null;
                    }
                }
                else
                {
                    layout.LogWarning("Couldn't Place A Teleporter off of branch at " + branchRoom.gridPosition + ".");
                }

                yield return null;
            }
        }
    }

    private static List<MajorItem> GetShopOfferings(MicrosoftRandom random, List<MajorItem> allNonTraversalItemsAdded,
        Dictionary<MajorItem, MajorItemInfo> pool, EnvironmentType envType,
        List<AchievementID> achievements)
    {
        var offerings = new List<MajorItem>();

        var possibleItems = pool.Values.Where(i =>
            !i.restrictedEnvironments.Contains(envType) && !allNonTraversalItemsAdded.Contains(i.type) &&
            (i.requiredAchievement == AchievementID.None || achievements == null ||
             achievements.Contains(i.requiredAchievement))).ToList();

        var itemCount = achievements == null || achievements.Contains(AchievementID.AllyBot) ? 3 :
            random.value > 0.5f ? 3 : 2;

        for (var i = 0; i < itemCount; i++)
        {
            var pick = random.Pick(possibleItems);
            possibleItems.Remove(pick);
            offerings.Add(pick.type);
        }

        return offerings;
    }

    private static List<MinorItemType> GenerateMinorItemPool(MicrosoftRandom random,
        List<MinorItemType> availableMinorItems, int size)
    {
        var pool = new List<MinorItemType>();

        var minorItems = new List<MinorItemType>(availableMinorItems);
        minorItems.Remove(MinorItemType.BlueScrap);
        minorItems.Remove(MinorItemType.RedScrap);
        minorItems.Remove(MinorItemType.GreenScrap);
        minorItems.Remove(MinorItemType.GlitchScrap);

        const int scrapCount = 3;
        var allowGlitchScrap = availableMinorItems.Contains(MinorItemType.GlitchScrap);
        for (var i = 0; i < scrapCount; i++)
        {
            var scrapTypes = new[] { MinorItemType.RedScrap, MinorItemType.BlueScrap, MinorItemType.GreenScrap };
            if (allowGlitchScrap && random.value > 0.5f)
                scrapTypes[random.Range(0, scrapTypes.Length)] = MinorItemType.GlitchScrap;
            foreach (var scrap in scrapTypes)
            {
                pool.Add(scrap);
            }
        }

        var unevenSplit = Constants.UnevenSplit(size - scrapCount * 3, minorItems.Count, random);
        for (var i = 0; i < minorItems.Count; i++)
        {
            for (var j = 0; j < unevenSplit[i]; j++)
            {
                pool.Add(minorItems[i]);
            }
        }

        return pool;
    }
}
