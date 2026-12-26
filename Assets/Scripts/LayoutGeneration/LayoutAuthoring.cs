using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Building a <see cref="RoomLayout"/> by hand: placing authored rooms on the grid, joining their doors, and
/// moving, re-rolling or removing them. A door is two ExitAbstracts, one on each side, kept paired.
/// </summary>
public static class LayoutAuthoring
{
    public static RoomLayout NewLayout(int width = RoomLayout.standardWidth, int height = RoomLayout.standardHeight)
    {
        var layout = new RoomLayout();
        layout.Initialize(width, height, 0, 0);
        layout.startingPosition = Int2D.negOne;
        layout.itemOrder = new List<MajorItem>();
        layout.environmentOrder = Array.Empty<EnvironmentType>();
        return layout;
    }

    /// <summary>
    /// Whether a room of <paramref name="size"/> fits with its top left cell at <paramref name="topLeft"/>: on
    /// the grid, and over nothing but empty cells or cells belonging to <paramref name="ignoring"/>.
    /// </summary>
    public static bool CanPlace(RoomLayout layout, Int2D size, Int2D topLeft, RoomAbstract ignoring = null)
    {
        for (var x = 0; x < size.x; x++)
        {
            for (var y = 0; y < size.y; y++)
            {
                var cell = new Int2D(topLeft.x + x, topLeft.y - y);
                if (!layout.ContainsPosition(cell)) return false;

                var occupant = layout.GetRoomAtPositon(cell);
                if (occupant != null && occupant != ignoring) return false;
            }
        }

        return true;
    }

    /// <summary>Places a room, or returns null when it does not fit there.</summary>
    public static RoomAbstract Place(RoomLayout layout, RoomInfo info, Int2D topLeft, int seed)
    {
        if (info == null || !CanPlace(layout, info.size, topLeft)) return null;

        var room = new RoomAbstract(info, topLeft)
        {
            traversalPathRequirements = info.traversalPaths.Select(p => MinimalRequirements(p.limitations)).ToList(),
            itemGateRequirements = info.hasItemGate ? MinimalRequirements(info.itemGate) : null,
        };

        return layout.Add(room, seed);
    }

    /// <summary>
    /// Moves a room, keeping whichever of its doors still meet a neighbor at the new position and removing
    /// the rest, both halves.
    /// </summary>
    public static bool Move(RoomLayout layout, RoomAbstract room, Int2D topLeft)
    {
        if (room.gridPosition == topLeft) return true;
        if (!CanPlace(layout, new Int2D(room.width, room.height), topLeft, room)) return false;

        var kept = room.exits.Select(e => (e.localGridPosition, e.direction, e.toExit)).ToList();
        DisconnectAll(layout, room);

        layout.Remove(room);
        room.gridPosition = topLeft;
        layout.Add(room, room.seed);

        foreach (var (local, direction, requirements) in kept)
        {
            var door = room.assignedRoomInfo.possibleExits.FirstOrDefault(e =>
                e.localGridPosition == local && e.direction == direction);
            if (door == null || !TryConnect(layout, room, door, out _)) continue;

            room.exits.Last().toExit = requirements;
        }

        return true;
    }

    public static void Remove(RoomLayout layout, RoomAbstract room)
    {
        DisconnectAll(layout, room);
        layout.Remove(room);
        if (room.gridPosition == layout.startingPosition) layout.startingPosition = Int2D.negOne;
    }

    /// <summary>
    /// Makes <paramref name="room"/> the one the player is dropped into, and moves startingPosition to it.
    /// </summary>
    public static void SetStartingRoom(RoomLayout layout, RoomAbstract room)
    {
        var previous = layout.GetRoomAtPositon(layout.startingPosition);
        if (previous != null) previous.isStartingRoom = false;

        room.isStartingRoom = true;
        layout.startingPosition = room.gridPosition;
    }

    /// <summary>The door on the far side of <paramref name="door"/>, as authored in the neighbouring room, or null.</summary>
    public static ExitLimitations FacingDoor(RoomLayout layout, RoomAbstract room, ExitLimitations door,
        out RoomAbstract neighbour)
    {
        var target = room.GetExitTarget(door);
        neighbour = layout.GetRoomAtPositon(target);
        if (neighbour == null || neighbour == room) return null;

        var local = neighbour.GetLocalPosition(target);
        var opposite = door.direction.Opposite();
        return neighbour.assignedRoomInfo.possibleExits.FirstOrDefault(e =>
            e.direction == opposite && e.localGridPosition == local);
    }

    /// <summary>
    /// Joins a door to the one facing it, adding both halves with the least each door's authoring allows.
    /// Fails, saying why, when there is nothing there to join to.
    /// </summary>
    public static bool TryConnect(RoomLayout layout, RoomAbstract room, ExitLimitations door, out string reason)
    {
        if (room.ExitUsed(door))
        {
            reason = "already connected";
            return false;
        }

        var facing = FacingDoor(layout, room, door, out var neighbour);

        if (neighbour == null)
        {
            reason = "no room beyond it";
            return false;
        }

        if (facing == null)
        {
            reason = $"{neighbour.assignedRoomInfo.sceneName} has no {door.direction.Opposite()} door on that cell";
            return false;
        }

        if (neighbour.ExitUsed(facing))
        {
            //the facing half is already there on its own: add only this one
            room.exits.Add(NewExit(room, door));
            reason = null;
            return true;
        }

        room.exits.Add(NewExit(room, door));
        neighbour.exits.Add(NewExit(neighbour, facing));
        reason = null;
        return true;
    }

    public static void Disconnect(RoomLayout layout, RoomAbstract room, ExitAbstract exit)
    {
        var other = layout.GetConnectedExit(exit);
        if (other != null) layout.GetRoomAtPositon(exit.TargetPosition())?.exits.Remove(other);
        room.exits.Remove(exit);
    }

    public static void DisconnectAll(RoomLayout layout, RoomAbstract room)
    {
        foreach (var exit in room.exits.ToList())
        {
            Disconnect(layout, room, exit);
        }
    }

    /// <summary>
    /// Joins every door that has a door facing it, across the given rooms or the whole layout. Returns how many
    /// doors were joined.
    /// </summary>
    public static int ConnectEverything(RoomLayout layout, IEnumerable<RoomAbstract> rooms = null)
    {
        var joined = 0;
        foreach (var room in (rooms ?? layout.roomAbstracts).ToList())
        {
            foreach (var door in room.assignedRoomInfo.possibleExits)
            {
                if (TryConnect(layout, room, door, out _)) joined++;
            }
        }

        return joined;
    }

    private static ExitAbstract NewExit(RoomAbstract room, ExitLimitations door)
    {
        return new ExitAbstract(room.GetGridPosition(door.localGridPosition), door.localGridPosition,
            door.direction, MinimalRequirements(door.toExit));
    }

    /// <summary>
    /// The easiest gate an authored door or traversal path can carry. Anything it strictly requires is kept -
    /// a jump height, a gated ability, a damage type when Generic is not among those it supports - and
    /// anything it merely supports is left off, to be switched on by hand.
    /// </summary>
    public static TraversalRequirements MinimalRequirements(TraversalLimitations limitations)
    {
        if (limitations == null) return new TraversalRequirements();

        var requirements = new TraversalRequirements
        {
            requiredDamageType = LeastDamageType(limitations.supportedDamageTypes),
            minEffectiveJumpHeight = limitations.requiredJumpHeight,
            maxEffectiveJumpHeight = limitations.requiredJumpHeight,
            minWaterJumpHeight = 0,
            maxWaterJumpHeight = limitations.requiredJumpHeight,
            supportsShotIgnoresTerrain = limitations.supportsShotIgnoresTerrain || limitations.requiresShotIgnoresTerrain,
        };

        foreach (var ability in GatedAbilities.inRollOrder)
        {
            requirements.SetRequires(ability, limitations.Requires(ability));
        }

        return requirements;
    }

    /// <summary>Generic when the door opens to anything, else the lowest flag it opens to; 0 for a traversal path.</summary>
    private static DamageType LeastDamageType(DamageType supported)
    {
        if (supported == 0) return 0;
        if (supported.HasFlag(DamageType.Generic)) return DamageType.Generic;

        for (var bit = 1; bit != 0 && bit <= (int)DamageType.Hazard; bit <<= 1)
        {
            if (((int)supported & bit) != 0) return (DamageType)bit;
        }

        return DamageType.Generic;
    }

    /// <summary>
    /// Other scenes that could stand exactly where <paramref name="room"/> does: the same size and room type,
    /// every door it has joined carried by a door the stand-in was authored with - gate included - every door
    /// the stand-in insists on already joined, and nothing inside it the room's arrival capabilities cannot
    /// cross. Swapping one in changes the room and nothing around it.
    /// </summary>
    public static List<RoomInfo> Alternatives(RoomLayout layout, RoomAbstract room, IEnumerable<RoomInfo> catalog,
        bool anyEnvironment = false)
    {
        var current = room.assignedRoomInfo;
        return catalog.Where(info =>
                info != null && info.sceneName != current.sceneName &&
                info.size == current.size &&
                info.roomType == current.roomType &&
                (anyEnvironment || info.environmentType == current.environmentType) &&
                CanStandIn(layout, room, info))
            .ToList();
    }

    private static bool CanStandIn(RoomLayout layout, RoomAbstract room, RoomInfo info)
    {
        foreach (var exit in room.exits)
        {
            if (!info.possibleExits.Any(door => door.CanSupportExitAbstract(exit))) return false;
        }

        foreach (var required in info.requiredExits)
        {
            if (!room.ExitUsed(required)) return false;
        }

        if (room.majorItem != MajorItem.None && info.itemRoomLimitations.Count > 0 &&
            !info.itemRoomLimitations.Contains(room.majorItem))
        {
            return false;
        }

        if (info.hasItemGate && layout.itemOrder != null && layout.itemOrder.Contains(room.majorItem)) return false;

        //a placed minor item needs its exact spot in the stand-in
        foreach (var minorItem in room.minorItems)
        {
            if (!info.minorItemLocations.Any(l => l.localGridPosition == minorItem.spawnInfo.localGridPosition &&
                                                 l.conflictingExits.Count == minorItem.spawnInfo.conflictingExits.Count &&
                                                 l.localID == minorItem.spawnInfo.localID))
            {
                return false;
            }
        }

        var capabilities = room.ExpectedCapabilities(layout.traversalCapabilities);
        if (capabilities == null) return true;

        if (info.traversalLimitations != null &&
            !info.traversalLimitations.CapabilitesSufficient(capabilities, room.environmentalEffect))
        {
            return false;
        }

        return info.traversalPaths.All(path =>
            path.limitations == null || path.limitations.CapabilitesSufficient(capabilities, room.environmentalEffect));
    }

    /// <summary>
    /// Puts a different scene in a room's place, keeping its doors, gates, item and position. The traversal
    /// path requirements are rebuilt from the new scene's paths.
    /// </summary>
    public static void Reassign(RoomLayout layout, RoomAbstract room, RoomInfo info)
    {
        var previous = room.assignedRoomInfo.sceneName;
        if (layout.roomCounts.TryGetValue(previous, out var count))
        {
            if (count <= 1) layout.roomCounts.Remove(previous);
            else layout.roomCounts[previous] = count - 1;
        }

        layout.roomCounts[info.sceneName] = layout.roomCounts.TryGetValue(info.sceneName, out var existing) ? existing + 1 : 1;

        room.assignedRoomInfo = info;
        room.traversalPathRequirements = info.traversalPaths.Select(p => MinimalRequirements(p.limitations)).ToList();
        room.itemGateRequirements = info.hasItemGate ? MinimalRequirements(info.itemGate) : null;
    }

    /// <summary>
    /// Fills in the state generation derives while building: the environment order and bounds, the bosses,
    /// and the flags doors carry about what lies beyond them. Derived only from the rooms.
    /// </summary>
    public static void Finish(RoomLayout layout)
    {
        layout.traversalItemCount = layout.itemOrder?.Count ?? 0;
        layout.traversalItemsAdded = layout.roomAbstracts.Count(r =>
            r.majorItem != MajorItem.None && layout.itemOrder != null && layout.itemOrder.Contains(r.majorItem));

        layout.bossesAdded = layout.roomAbstracts
            .Select(r => r.assignedRoomInfo.boss)
            .Where(b => b != BossName.None)
            .Distinct()
            .ToList();

        //environments in the order the player first reaches them; a gated item room can sit ahead of its environment
        var order = layout.roomAbstracts
            .OrderBy(r => r.assignedRoomInfo.hasItemGate)
            .ThenBy(r => r.isStartingRoom && r.gridPosition == layout.startingPosition ? -1 : r.expectedCapabilitiesIndex)
            .Select(r => r.assignedRoomInfo.environmentType)
            .Where(e => e is not (EnvironmentType.Glitch or EnvironmentType.BeastGuts))
            .Distinct()
            .ToList();
        order.Add(EnvironmentType.BeastGuts);
        order.Add(EnvironmentType.Glitch);
        layout.environmentOrder = order.ToArray();

        layout.environmentLimits = new Dictionary<EnvironmentType, Rect>();
        foreach (var group in layout.roomAbstracts.GroupBy(r => r.assignedRoomInfo.environmentType))
        {
            var bounds = group.First().gridBounds;
            foreach (var room in group)
            {
                var b = room.gridBounds;
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, b.xMin), Mathf.Min(bounds.yMin, b.yMin),
                    Mathf.Max(bounds.xMax, b.xMax), Mathf.Max(bounds.yMax, b.yMax));
            }

            layout.environmentLimits[group.Key] = bounds;
        }

        var id = 0;
        foreach (var room in layout.roomAbstracts)
        {
            room.preBossRoom = BossName.None;

            foreach (var exit in room.exits)
            {
                exit.id = id++;
                exit.globalGridPosition = room.GetGridPosition(exit.localGridPosition);

                var destination = layout.GetRoomAtPositon(exit.TargetPosition());
                if (destination == null) continue;

                var effect = destination.environmentalEffect;
                exit.toHeatRoom = effect == EnvironmentalEffect.Heat;
                exit.toConfusionRoom = effect == EnvironmentalEffect.Confusion;
                exit.toWaterRoom = effect == EnvironmentalEffect.Underwater;

                var info = destination.assignedRoomInfo;
                exit.toBossRoom = info.environmentType != EnvironmentType.Glitch &&
                                  (info.boss != BossName.None || info.roomType == RoomType.MegaBeast);
                if (exit.toBossRoom) room.preBossRoom = info.boss;
            }
        }
    }

    /// <summary>
    /// Sets every room's expectedCapabilitiesIndex to the capability index the walk first reaches it at.
    /// Returns how many rooms changed.
    /// </summary>
    public static int StampExpectedCapabilities(RoomLayout layout, LayoutReachability reachability)
    {
        var changed = 0;
        foreach (var room in layout.roomAbstracts)
        {
            var at = reachability.FirstReachedAt(room);
            if (at < 0 || at == room.expectedCapabilitiesIndex) continue;
            room.expectedCapabilitiesIndex = at;
            changed++;
        }

        return changed;
    }
}
