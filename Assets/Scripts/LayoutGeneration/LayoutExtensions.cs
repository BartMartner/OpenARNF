using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;

public static class LayoutExtensions
{
    public static List<MajorItem> GenerateItemOrder(int seed, LayoutPattern pattern,
        List<AchievementID> achievements, Dictionary<MajorItem, MajorItemInfo> traversalItemInfos)
    {
        var itemCount = Mathf.Clamp(pattern.traversalItemCount, 1, traversalItemInfos.Count);

        var itemOrder = new List<MajorItem>();
        var localRandom = new MicrosoftRandom(seed);
        var success = false;
        
        const int maxAttempts = 100;
        var attempts = 0;
        var furthestReached = 0;

        while (!success)
        {
            if (++attempts > maxAttempts)
            {
                throw new Exception($"GenerateItemOrder could not order {itemCount} traversal items for " +
                                    $"pattern {pattern.id} in {maxAttempts} attempts, getting no further than " +
                                    $"{furthestReached}.");
            }

            itemOrder.Clear();

            for (var i = 0; i < itemCount; i++)
            {
                var itemList = ItemOrderChoices(i, itemOrder, itemCount, pattern, achievements, traversalItemInfos);

                if (itemList.Count <= 0)
                {
                    Debug.LogWarning("GetItemOrder ran out of items! " + itemOrder.Count + " items added. RETRY");
                    break;
                }

                var chosenItem = itemList[localRandom.Range(0, itemList.Count)];
                itemOrder.Add(chosenItem.type);
            }

            success = itemOrder.Count == itemCount;
            furthestReached = Mathf.Max(furthestReached, itemOrder.Count);
        }

        return itemOrder;
    }
    
    /// <summary>
    /// The items that may fill slot <paramref name="slot"/> of an item order of <paramref name="itemCount"/>,
    /// given the items picked before it, in <paramref name="traversalItemInfos"/>' order: unlocked, not already
    /// picked, made useless by a pick or adding nothing to the picks, not restricted from the slot's environment,
    /// a final item exactly in the last slot, and in Mega Map neither an environmental resistance in slot 3 nor a
    /// pool-draining weapon while a gentler one is still to come.
    /// </summary>
    public static List<MajorItemInfo> ItemOrderChoices(int slot, IReadOnlyList<MajorItem> before, int itemCount,
        LayoutPattern pattern, List<AchievementID> achievements, Dictionary<MajorItem, MajorItemInfo> traversalItemInfos)
    {
        var unavailableItems = UnavailableAfter(before, traversalItemInfos);
        var environment = pattern.EnvironmentFromItemOrder(slot);
        var itemList = new List<MajorItemInfo>();
        foreach (var kvp in traversalItemInfos)
        {
            var item = kvp.Value;

            //check if required achievement has been unlocked
            if (achievements != null && item.requiredAchievement != AchievementID.None &&
                !achievements.Contains(item.requiredAchievement))
            {
                continue;
            }

            if (unavailableItems.Contains(item.type)) continue;
            if (item.restrictedEnvironments.Contains(environment)) continue;
            if (item.finalItem != (slot == itemCount - 1))
                continue;

            if (pattern.allowedGameModes == GameMode.MegaMap)
            {
                //Don't allow envionmentalResistance items when they might be used for a connection to surface or forest
                if (slot == 3)
                {
                    if (item.environmentalResistance != EnvironmentalEffect.None) continue;
                }

                //avoid picking weapons that drastically deplete the pool in mega map
                if (item.rendersUseless.Length >= 3)
                {
                    //Does this item eliminate items that would eliminate fewer items?
                    var betterPicks = ItemManager.items.Values.Where(j =>
                        item.rendersUseless.Contains(j.type) &&
                        j.rendersUseless.Length < item.rendersUseless.Length).ToArray();
                    //if so continue if the item order doesn't contain any items whose type matches these better picks
                    if (betterPicks.Length > 0 && !before.Any(k => betterPicks.Any(l => l.type == k)))
                    {
                        continue;
                    }
                }
            }

            itemList.Add(item);
        }

        return itemList;
    }

    /// <summary>
    /// The items an item order can no longer take once it holds <paramref name="picked"/>: those items, everything
    /// they make useless, and every item that would add nothing a gate checks to what they grant.
    /// </summary>
    public static HashSet<MajorItem> UnavailableAfter(IEnumerable<MajorItem> picked,
        Dictionary<MajorItem, MajorItemInfo> traversalItemInfos)
    {
        var order = picked.ToList();
        var unavailable = new HashSet<MajorItem>();
        foreach (var item in order)
        {
            unavailable.Add(item);
            if (traversalItemInfos.TryGetValue(item, out var info) && info.rendersUseless != null)
            {
                unavailable.UnionWith(info.rendersUseless);
            }
        }

        var held = GetTraversalCapabilities(order, traversalItemInfos).Last();
        foreach (var candidate in traversalItemInfos.Keys)
        {
            if (unavailable.Contains(candidate)) continue;

            var withCandidate = new List<MajorItem>(order) { candidate };
            if (!AddsGatedCapability(held, GetTraversalCapabilities(withCandidate, traversalItemInfos).Last()))
            {
                unavailable.Add(candidate);
            }
        }

        return unavailable;
    }

    /// <summary>
    /// Whether <paramref name="after"/> can pass a gate <paramref name="before"/> cannot: a higher jump or water
    /// jump, a new damage type or resistance, or a gated ability.
    /// </summary>
    public static bool AddsGatedCapability(TraversalCapabilities before, TraversalCapabilities after)
    {
        if (after.effectiveJumpHeight > before.effectiveJumpHeight && !Mathf.Approximately(after.effectiveJumpHeight, before.effectiveJumpHeight)) return true;
        if (after.waterJumpHeight > before.waterJumpHeight && !Mathf.Approximately(after.waterJumpHeight, before.waterJumpHeight)) return true;
        if ((after.damageTypes & ~before.damageTypes & ~DamageType.Generic) != 0) return true;
        if ((after.environmentalResistance & ~before.environmentalResistance) != 0) return true;
        return GatedAbilities.inRollOrder.Any(ability => after.Has(ability) && !before.Has(ability));
    }

    public static List<TraversalCapabilities> GetTraversalCapabilities(List<MajorItem> itemOrder,
        Dictionary<MajorItem, MajorItemInfo> traversalItemInfos)
    {
        var capabilities = new List<TraversalCapabilities>();
        var previousAbilities = new TraversalCapabilities
        {
            damageTypes = DamageType.Generic,
            baseJumpHeight = Constants.startingMaxJumpHeight,
            waterJumpMod = Constants.startingWaterJumpMod,
            jumps = 1,
            lastGainedAffordance = new TraversalRequirements()
        };

        capabilities.Add(previousAbilities);

        foreach (var item in itemOrder)
        {
            var itemInfo = traversalItemInfos[item];
            var newCapabilities = new TraversalCapabilities(previousAbilities)
                { lastGainedAffordance = new TraversalRequirements() };

            var damageType = itemInfo.damageType;
            if (damageType != 0 && !newCapabilities.damageTypes.HasFlag(damageType))
            {
                newCapabilities.damageTypes |= damageType;
                newCapabilities.lastGainedAffordance.requiredDamageType = damageType;
            }

            var envRes = itemInfo.environmentalResistance;
            if (envRes != 0 && !newCapabilities.environmentalResistance.HasFlag(envRes))
            {
                newCapabilities.environmentalResistance |= envRes;
                newCapabilities.lastGainedAffordance.requiredEnvironmentalResistance = envRes;
            }

            if (itemInfo.ignoreTerrain)
            {
                newCapabilities.shotIgnoresTerrain = true;
            }

            if (itemInfo.allowHovering)
            {
                var hoverHeight = itemInfo.hoverMaxVelocity * itemInfo.hoverTime;
                if (hoverHeight > newCapabilities.hoverJumpHeight)
                {
                    newCapabilities.hoverJumpHeight = hoverHeight;
                }
            }

            switch (itemInfo.type)
            {
                case MajorItem.DoubleJump:
                    newCapabilities.jumps++;
                    break;
                case MajorItem.Infinijump:
                    newCapabilities.jumps = 10000;
                    break;
                case MajorItem.PowerJump:
                    newCapabilities.baseJumpHeight = 12;
                    break;
                case MajorItem.UpDog:
                    newCapabilities.baseJumpHeight = 13;
                    break;
                case MajorItem.Arachnomorph:
                    newCapabilities.canTraverseElevatedSmallGaps = true;
                    newCapabilities.canTraverseGroundedSmallGaps = true;
                    break;
                case MajorItem.BuzzsawShell:
                case MajorItem.Slide:
                    newCapabilities.canTraverseGroundedSmallGaps = true;
                    break;
                case MajorItem.PhaseShell:
                    newCapabilities.canPhaseThroughWalls = true;
                    break;
                case MajorItem.ViridianShell:
                    newCapabilities.canReverseGravity = true;
                    break;
                case MajorItem.DiveShell:
                    newCapabilities.waterJumpMod = 1;
                    break;
            }

            if (!Mathf.Approximately(previousAbilities.effectiveJumpHeight, newCapabilities.effectiveJumpHeight))
            {
                newCapabilities.lastGainedAffordance.minEffectiveJumpHeight =
                    previousAbilities.effectiveJumpHeight +
                    0.25f; //the plus 0.25f makes it require 4 pixels higher than the last
                newCapabilities.lastGainedAffordance.maxEffectiveJumpHeight = newCapabilities.effectiveJumpHeight;
            }

            if (!Mathf.Approximately(previousAbilities.waterJumpHeight, newCapabilities.waterJumpHeight))
            {
                newCapabilities.lastGainedAffordance.minWaterJumpHeight =
                    previousAbilities.waterJumpHeight +
                    0.25f; //the plus 0.25f makes it require 4 pixels higher than the last
                newCapabilities.lastGainedAffordance.maxWaterJumpHeight = newCapabilities.waterJumpHeight;
            }

            if (!previousAbilities.canTraverseGroundedSmallGaps && newCapabilities.canTraverseGroundedSmallGaps)
            {
                if (itemInfo.type != MajorItem.BuzzsawShell ||
                    previousAbilities.damageTypes
                        .HasFlag(DamageType.Velocity)) //need better way to deal with dual traversal abilities
                {
                    newCapabilities.lastGainedAffordance.requiresGroundedSmallGaps = true;
                }

                if (previousAbilities.canPhaseThroughWalls)
                {
                    newCapabilities.lastGainedAffordance.requiresPhaseProof = true;
                }
            }

            if (!previousAbilities.shotIgnoresTerrain && newCapabilities.shotIgnoresTerrain)
            {
                newCapabilities.lastGainedAffordance.supportsShotIgnoresTerrain = true;
                if (newCapabilities.lastGainedAffordance.requiredDamageType == 0)
                {
                    newCapabilities.lastGainedAffordance.requiresShotIgnoresTerrain = true;
                }

                if (previousAbilities.canPhaseThroughWalls)
                {
                    newCapabilities.lastGainedAffordance.requiresPhaseProof = true;
                }
            }

            if (!previousAbilities.canPhaseThroughWalls && newCapabilities.canPhaseThroughWalls)
            {
                newCapabilities.lastGainedAffordance.requiresPhaseThroughWalls = true;
            }

            capabilities.Add(newCapabilities);
            previousAbilities = newCapabilities;
        }

        if (capabilities.Count != itemOrder.Count + 1)
        {
            Debug.Log("What the fuck! Capabilities aren't equal to item order count + 1");
        }

        return capabilities;
    }

    public static bool AllowHaphazardConnection(this RoomAbstract start, RoomLayout layout, RoomAbstract end,
        out TraversalCapabilities capabilities)
    {
        var startingCapabilities = layout.traversalCapabilities[0];
        
        capabilities = null;

        if (start.assignedRoomInfo.boss == BossName.MegaBeastCore)
        {
            return false;
        }

        if (end.assignedRoomInfo.boss == BossName.MegaBeastCore)
        {
            return false;
        }

        //This can create back doors that allow traversal items to be grabbed without defeating bosses
        if (end.majorItem != 0)
        {
            return false;
        }

        //This would require per grid space expected capability indices
        if (start.traversalPathRequirements.Count > 0 || end.traversalPathRequirements.Count > 0)
        {
            return false;
        }

        if (start.assignedRoomInfo.environmentType != end.assignedRoomInfo.environmentType)
        {
            return false;
        }

        if (start.expectedCapabilitiesIndex != end.expectedCapabilitiesIndex)
        {
            if (start.expectedCapabilitiesIndex >= end.expectedCapabilitiesIndex ||
                end.ExpectedCapabilities(layout.traversalCapabilities).environmentalResistance != start.ExpectedCapabilities(layout.traversalCapabilities).environmentalResistance)
                return false;
            
            capabilities = end.ExpectedCapabilities(layout.traversalCapabilities);
            return true;
        }

        capabilities = startingCapabilities;

        return true;
    }

    public static List<RoomAbstract> GetExtendableRoomsForEnvironment(this RoomLayout layout,
        EnvironmentType environmentType)
    {
        if (environmentType is EnvironmentType.Glitch or EnvironmentType.BeastGuts)
        {
            return new List<RoomAbstract>();
        }

        var usableRooms = new List<RoomAbstract>();
        foreach (var room in layout.roomAbstracts)
        {
            var info = room.assignedRoomInfo;
            if (info.environmentType != environmentType) continue;
            if (info.roomType == RoomType.MegaBeast || info.boss == BossName.BeastRemnants) continue;
            if (room.majorItem != MajorItem.None || (room.isStartingRoom && room.width == 1 && room.height == 1)) continue;

            if (room.GetUsableUnusedExits(layout.grid, null, null).Count > 0)
            {
                usableRooms.Add(room);
            }
        }
        return usableRooms;
    }

    public static bool PathValidate(this RoomAbstract r, Int2D pos, RoomGrid grid, RoomAbstract start, RoomAbstract end)
    {
        //don't let dead end branch rooms path through old rooms
        if (start.exits.Count == 1 && start.branchRoom &&
            r.exits.Contains(grid.ConnectedExit(start.exits.First())))
        {
            return false;
        }

        var rEnv = r.assignedRoomInfo.environmentType;
        var sEnv = start.assignedRoomInfo.environmentType;
        var eEnv = end.assignedRoomInfo.environmentType;

        if (rEnv != sEnv && rEnv != eEnv)
        {
            return false;
        }

        var acceptableRoomTypes = new HashSet<RoomType> { RoomType.None, RoomType.SaveRoom };
        var rExpected = r.GetExpectedCapabilitiesIndex(r.GetLocalPosition(pos));
        var ecIndexValid = (rExpected == start.expectedCapabilitiesIndex || rExpected == end.expectedCapabilitiesIndex);
        var startValid = r == start && rExpected == start.expectedCapabilitiesIndex;
        var endValid = r == end && rExpected == end.expectedCapabilitiesIndex;
        return startValid || endValid || (ecIndexValid && acceptableRoomTypes.Contains(r.assignedRoomInfo.roomType) ||
                                          (r.assignedRoomInfo.roomType == RoomType.StartingRoom &&
                                           r.assignedRoomInfo.environmentType == EnvironmentType.Glitch));
    }

    /// <summary>
    /// Finds the grid position inside bounds that is closest to room: projects the bounds' center onto
    /// the room to get the room's nearest cell, then clamps that cell into the bounds.
    /// Used to place an environment's starting room as close as possible to the room it transitions from.
    /// </summary>
    public static Int2D GetClosestGridPositionInBounds(this RoomAbstract room, Rect bounds)
    {
        //find the closest point in the room to the bounds
        var closestInRoom = room.GetLocalPosition(bounds.center.Int2D());
        closestInRoom.x = Mathf.Clamp(closestInRoom.x, 0, room.width - 1);
        closestInRoom.y = Mathf.Clamp(closestInRoom.y, 0, room.height - 1);
        closestInRoom = room.GetGridPosition(closestInRoom);

        //clamp that point into the bounds, treating min.x/max.y as a top-left corner like a room's
        var topLeft = new Int2D((int)bounds.min.x, (int)bounds.max.y - 1);
        
        var localInBounds = new Int2D(closestInRoom.x - topLeft.x,
            (int)bounds.height - 1 - topLeft.y + closestInRoom.y);
        localInBounds.x = Mathf.Clamp(localInBounds.x, 0, (int)bounds.width - 1);
        localInBounds.y = Mathf.Clamp(localInBounds.y, 0, (int)bounds.height - 1);

        return new Int2D(topLeft.x + localInBounds.x,
            topLeft.y - ((int)bounds.height - 1 - localInBounds.y));
    }

    /// <summary>
    /// Flips directions if currentPathStart is close to the edge of the map
    /// Examines exits in the pathStart to see what exits it has available
    /// If the direction's y value is greater than its x, it will match the direction's sign to the available exits.
    /// For instance, if there's no up exit in the room and the direction's y is positive, it will set it negative if down is available. (If neither are available it will set it to 0)
    /// It will then flip the x if no suitable exit exists
    /// If the direction's x value is greater than its y, it applies the same logic as about with emphasis on the x.
    /// </summary>
    /// <param name="pathStart"></param>
    /// <param name="layout"></param>
    /// <param name="direction">The desired direction, left unmodified.</param>
    /// <param name="currentEnvironment"></param>
    /// <param name="leaveEnvBuffer"></param>
    /// <param name="correctedDirection">
    /// The corrected direction. Still worth using when this returns false: it holds every correction made
    /// before the room ran out of usable exits (only a null pathStart leaves it equal to direction).
    /// </param>
    /// <returns></returns>
    public static bool TryCorrectPathDirection(this RoomAbstract pathStart, RoomLayout layout, Vector2 direction,
        EnvironmentType currentEnvironment, bool leaveEnvBuffer, out Vector2 correctedDirection)
    {
        correctedDirection = direction;

        if (pathStart == null)
        {
            Debug.LogError("TryCorrectPathDirection passed null pathStart!");
            return false;
        }

        var limits = leaveEnvBuffer
            ? layout.environmentLimits[currentEnvironment]
            : new Rect() { xMin = 0, yMin = 0, xMax = layout.width, yMax = layout.height };
        var nearXMin = pathStart.gridBounds.xMin <= limits.xMin + 3;
        var nearXMax = pathStart.gridBounds.xMax >= limits.xMax - 3;
        var nearYMin = pathStart.gridBounds.yMin <= limits.yMin + 3;
        var nearYMax = pathStart.gridBounds.yMax >= limits.yMax - 3;

        correctedDirection.Normalize();

        //if we have a tall room in a narrow vertical bounds and are trying to go up or down, go left or right instead
        //if we have a wide room in a narrow horizontal bounds and are trying to go left or right, go up or down, instead
        if ((nearYMax && nearYMin && Mathf.Abs(correctedDirection.y) > 0.66f) ||
            (nearXMax && nearXMin && Mathf.Abs(correctedDirection.x) > 0.66f))
        {
            (correctedDirection.x, correctedDirection.y) = (correctedDirection.y, correctedDirection.x);
        }

        //flip any directions that move closer to a nearby limit
        if ((correctedDirection.x < 0 && nearXMin) || (correctedDirection.x > 0 && nearXMax))
        {
            correctedDirection.x *= -1;
        }

        if ((correctedDirection.y < 0 && nearYMin) || (correctedDirection.y > 0 && nearYMax))
        {
            correctedDirection.y *= -1;
        }

        var up = false;
        var down = false;
        var left = false;
        var right = false;

        var usableExits = pathStart.GetUsableUnusedExits(layout.grid, null, null);
        if (usableExits.Count == 0)
        {
            return false;
        }

        foreach (var exit in usableExits)
        {
            if (layout.ContainsPosition(pathStart.GetExitTarget(exit), currentEnvironment))
            {
                switch (exit.direction)
                {
                    case Direction.Up:
                        up = true;
                        break;
                    case Direction.Down:
                        down = true;
                        break;
                    case Direction.Left:
                        left = true;
                        break;
                    case Direction.Right:
                        right = true;
                        break;
                }
            }
        }

        if (!up && !down && !left && !right)
        {
            return false;
        }

        var greaterY = Mathf.Abs(correctedDirection.y) > Mathf.Abs(correctedDirection.x);

        if (greaterY)
        {
            if (correctedDirection.y > 0)
            {
                correctedDirection.y = up ? correctedDirection.y : (down && !nearYMin ? -correctedDirection.y : 0);
            }
            else
            {
                //if we're not near the bottom limit, we could go down instead
                correctedDirection.y = down ? correctedDirection.y : (up && !nearYMax ? -correctedDirection.y : 0);
            }

            //go ahead and make x better if we can, but don't set it to 0
            if ((correctedDirection.x > 0 && !right && left && !nearXMin) ||
                (correctedDirection.x < 0 && !left && right && !nearXMax))
            {
                correctedDirection.x = -correctedDirection.x;
            }
        }
        else
        {
            if (correctedDirection.x > 0)
            {
                correctedDirection.x = right ? correctedDirection.x : (left && !nearXMin ? -correctedDirection.x : 0);
            }
            else
            {
                correctedDirection.x = left ? correctedDirection.x : (right && !nearXMax ? -correctedDirection.x : 0);
            }

            //go ahead and make y better if we can, but don't set it to 0
            if ((correctedDirection.y > 0 && !up && down && !nearYMin) ||
                (correctedDirection.y < 0 && !down && up && !nearYMax))
            {
                correctedDirection.y = -correctedDirection.y;
            }
        }

        correctedDirection.Normalize();

        return true;
    }

    /// <summary>
    /// Finds an entrance with the specified direction, in the specified room, furthest away from the towardsDirection.
    /// For instance, if this room is to be placed on a path going up off of a right exit, this method with find the bottom-most, left exit
    /// to serve as an entrance into the room.
    /// </summary>
    /// <param name="roomInfo">The room being explored for exits.</param>
    /// <param name="entranceDirection">The direction the returned exit need to face to connect to the previous room.</param>
    /// <param name="towardsDirection">The direction the path this room is to be added to, is heading.</param>
    /// <returns>An entrance with the specified direction, in the specified room, furthest away from the towardsDirection.</returns>
    public static ExitLimitations FindBestEntrance(this RoomInfo roomInfo, Direction entranceDirection,
        Vector2 towardsDirection)
    {
        ExitLimitations bestEntrance = null;

        for (var j = 0; j < 2; j++)
        {
            //check required exits first
            var listToCheck = j == 0 ? roomInfo.requiredExits : roomInfo.possibleExits;

            float bestValue = 0;

            foreach (var entrance in listToCheck.Where(entrance => entrance.direction == entranceDirection))
            {
                if (entranceDirection.isHorizontal())
                {
                    if (bestEntrance == null)
                    {
                        bestEntrance = entrance;
                        bestValue = entrance.localGridPosition.y;
                        continue;
                    }

                    if (towardsDirection.y > 0) //looking for the lowest local y
                    {
                        if (!(entrance.localGridPosition.y < bestValue)) continue;
                    }
                    else //looking for the highest local y
                    {
                        if (!(entrance.localGridPosition.y > bestValue)) continue;
                    }

                    bestEntrance = entrance;
                    bestValue = entrance.localGridPosition.y;
                }
                else
                {
                    if (bestEntrance == null)
                    {
                        bestEntrance = entrance;
                        bestValue = entrance.localGridPosition.x;
                        continue;
                    }

                    if (towardsDirection.x > 0)
                    {
                        if (!(entrance.localGridPosition.x < bestValue)) continue;
                    }
                    else
                    {
                        if (!(entrance.localGridPosition.x > bestValue)) continue;
                    }

                    bestEntrance = entrance;
                    bestValue = entrance.localGridPosition.x;
                }
            }

            //if an exit was found among the required exits, it must be used
            if (bestEntrance != null)
            {
                break;
            }
        }

        return bestEntrance;
    }

    public static bool GetCropPathNodesIndices(this RoomAbstract room, List<Int2D> path, out int minIndex,
        out int maxIndex)
    {
        //Trim path points in starting room;
        minIndex = path.Count - 1;
        maxIndex = 0;
        var needsCrop = false;
        for (var i = 0; i < path.Count; i++)
        {
            if (!room.ContainsGridPosition(path[i])) continue;
            needsCrop = true;
            if (i > maxIndex) maxIndex = i;
            if (i < minIndex) minIndex = i;
        }

        return needsCrop;
    }

    public static void SwapEnvironments(this List<EnvironmentType> environments, EnvironmentType env1,
        EnvironmentType env2)
    {
        for (var i = 0; i < environments.Count; i++)
        {
            if (environments[i] == env1) { environments[i] = env2; }
            else if (environments[i] == env2) { environments[i] = env1; }
        }
    }

    /// <summary>
    /// Every boss associated with the given achievements, or every boss in the game if achievments is null.
    /// Not an extension method because the null-means-everything behavior reads as a bug on a null receiver.
    /// </summary>
    public static List<BossName> GetBossList(List<AchievementID> achievements)
    {
        if(achievements == null)
        {
            var bossList = Enum.GetValues(typeof(BossName)).Cast<BossName>().ToList();
            bossList.Remove(BossName.None);
            bossList.Remove(BossName.GlitchBoss);
            return bossList;
        }

        var bosses = new List<BossName>();
        foreach (var a in achievements)
        {
            if (a == AchievementID.None) continue;
            var aInfo = AchievementCatalog.instance[a];
            if (aInfo.associatedBoss != BossName.None)
            {
                bosses.Add(aInfo.associatedBoss);
            }
        }

        return bosses;
    }
    
    /// <summary>
    /// Generation's diagnostics are only actionable with the password that reproduces them, so these attach
    /// it.
    /// </summary>
    public static void LogWarning(this RoomLayout layout, string message)
    {
        Debug.LogWarning(message + " Password: " + layout.password);
    }

    /// <inheritdoc cref="LogWarning"/>
    public static void LogError(this RoomLayout layout, string message)
    {
        Debug.LogError(message + " Password: " + layout.password);
    }

    /// <summary>
    /// An exception carrying the password, for the checks that abort generation rather than log and retry.
    /// </summary>
    public static Exception Failure(this RoomLayout layout, string message)
    {
        return new Exception(message + " Password: " + layout.password);
    }

    /// <summary>
    /// Whether a grid cell falls inside these bounds. Max is exclusive - bounds of x:0 w:16 hold cells 0-15 -
    /// which is the rule environment limits are authored to.
    /// </summary>
    public static bool ContainsGridPosition(this Rect bounds, Int2D position)
    {
        return position.x < bounds.max.x && position.y < bounds.max.y &&
               position.x >= bounds.min.x && position.y >= bounds.min.y;
    }

    public static bool ValidRoomPlacement(Int2D position, Int2D size, int[,] grid, int width, int height, int buffer = 0)
    {
        //A 2x3 room with a buffer of 1 will be searched in this order
        //1, 6 ,11
        //2,(7),12
        //3,(8),13
        //4,(9),14
        //5, 10,15

        for (var x = -buffer; x < size.x+ buffer; x++)
        {
            for (var y = -buffer; y < size.y+ buffer; y++)
            {
                var p = new Int2D(position.x + x, position.y - y); //y is subtracted here because rooms are placed by their top left corner (not the room's local 0,0)
                if (p.x >= width || p.y >= height || p.x < 0 || p.y < 0) { return false; }
                if (grid[p.x, p.y] != -1) { return false; }
            }
        }

        return true;
    }

    /// <summary>
    /// Builds the requirements that are forced by the limitations - no randomness involved. Anything the
    /// limitations merely support (and the capabilities can satisfy) is left off and reported through
    /// <paramref name="optional"/> so callers with a seeded random can roll for it.
    /// Returns null if the capabilities can't traverse the limitations at all.
    /// </summary>
    public static TraversalRequirements GetSuitableRequirements(TraversalCapabilities capabilites,
        TraversalLimitations limitations, EnvironmentalEffect environmentalEffect, out GatedAbility optional)
    {
        optional = GatedAbility.None;
        var requirements = new TraversalRequirements();

        if (environmentalEffect == EnvironmentalEffect.Underwater &&
            limitations.requiredJumpHeight > capabilites.waterJumpHeight)
        {
            Debug.LogError("Traversal Capability cannot traverse! Require WATER jump height too high!");
            return null;
        }

        if (limitations.requiredJumpHeight > capabilites.effectiveJumpHeight)
        {
            Debug.LogError("Traversal Capability cannot traverse! Require jump height too high!");
            return null;
        }

        //if limitations.supportedDamageTypes == 0 they're probably from a traversal path
        if (limitations.supportedDamageTypes == 0)
        {
            requirements.requiredDamageType = 0;
        }
        else
        {
            var damageTypes = capabilites.damageTypes.GetFlags().ToArray();
            var possibleDamageTypes = damageTypes.Where(d => limitations.supportedDamageTypes.HasFlag(d)).ToList();
            possibleDamageTypes.Remove(0);

            if (possibleDamageTypes.Count == 0)
            {
                Debug.LogError("Traversal Capabilities cannot traverse due to damage type!");
                Debug.LogError("limitations.supportedDamageTypes");
                Debug.LogError("================================");
                foreach (var d in limitations.supportedDamageTypes.GetFlags())
                {
                    Debug.LogError(d.ToString());
                }

                Debug.LogError("capabilites.damageTypes");
                Debug.LogError("================================");
                foreach (var d in damageTypes)
                {
                    Debug.LogError(d.ToString());
                }

                return null;
            }

            requirements.requiredDamageType = possibleDamageTypes[0];
        }

        if (environmentalEffect == EnvironmentalEffect.Underwater)
        {
            requirements.minWaterJumpHeight = limitations.requiredJumpHeight;
            requirements.maxWaterJumpHeight = limitations.requiredJumpHeight;
        }
        else
        {
            requirements.minWaterJumpHeight = 0;
            requirements.maxWaterJumpHeight = limitations.requiredJumpHeight;
        }

        requirements.minEffectiveJumpHeight = limitations.requiredJumpHeight;
        requirements.maxEffectiveJumpHeight = limitations.requiredJumpHeight;

        //the only "supports" flag requirements carry; the rest are decided per ability below
        requirements.supportsShotIgnoresTerrain = limitations.supportsShotIgnoresTerrain; //Does this make sense?

        foreach (var ability in GatedAbilities.inRollOrder)
        {
            if (limitations.Requires(ability))
            {
                if (!capabilites.Has(ability))
                {
                    Debug.LogError("Traversal Capability cannot traverse! " + ability.RequirementName());
                    return null;
                }

                requirements.SetRequires(ability, true);
                continue;
            }

            requirements.SetRequires(ability, false);

            //merely supported, and the player can do it - so the caller may switch it on
            if (limitations.Supports(ability) && capabilites.Has(ability))
            {
                optional |= ability;
            }
        }

        return requirements;
    }

    /// <summary>
    /// <see cref="GetSuitableRequirements"/> with the optional requirements it reports rolled for,
    /// in flag order so seeds stay consistent. Returns null when the capabilities cannot traverse.
    /// </summary>
    public static TraversalRequirements GetRandomSuitableRequirements(MicrosoftRandom random,
        TraversalCapabilities capabilites, TraversalLimitations limitations,
        EnvironmentalEffect environmentalEffect)
    {
        var requirements = GetSuitableRequirements(capabilites, limitations, environmentalEffect,
            out var optional);

        if (requirements == null)
        {
            return null;
        }

        //rolled in GatedAbilities.inRollOrder, so seeds stay consistent - only where it is actually optional
        foreach (var ability in GatedAbilities.inRollOrder)
        {
            if (optional.HasFlag(ability))
            {
                requirements.SetRequires(ability, random.value > 0.5f);
            }
        }

        return requirements;
    }
}
