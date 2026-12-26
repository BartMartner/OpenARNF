using System.Collections.Generic;
using System.Linq;

public enum LayoutIssueSeverity
{
    Error,
    Warning,
    Info,
}

/// <summary>One thing wrong with a hand-built layout, and the room it is about when there is one.</summary>
public sealed class LayoutIssue
{
    public LayoutIssueSeverity severity;
    public RoomAbstract room;
    public string message;

    public LayoutIssue(LayoutIssueSeverity severity, RoomAbstract room, string message)
    {
        this.severity = severity;
        this.room = room;
        this.message = message;
    }

    public override string ToString()
    {
        var where = room == null ? "" : $"{room.assignedRoomInfo?.sceneName} {room.gridPosition}: ";
        return $"[{severity}] {where}{message}";
    }
}

/// <summary>
/// Everything that can be wrong with a hand-built layout. Structure: doors that face nothing or exist on
/// one side only, gates a door was not authored to carry, and each room against its own data with
/// <see cref="RoomInfo.MatchesAbstract"/>. Then playability through
/// <see cref="LayoutReachabilityExtensions.Explore"/>: unreachable rooms, uncollectable or out-of-order
/// items, soft locks, and rooms reached earlier than they expect.
/// </summary>
public static class LayoutAuthoringValidation
{
    public static List<LayoutIssue> Validate(RoomLayout layout, out LayoutReachability reachability)
    {
        var issues = new List<LayoutIssue>();
        reachability = null;

        void Add(LayoutIssueSeverity severity, RoomAbstract room, string message) =>
            issues.Add(new LayoutIssue(severity, room, message));

        if (layout.roomAbstracts.Count == 0)
        {
            Add(LayoutIssueSeverity.Info, null, "The layout is empty. Drag rooms onto the grid to start.");
            return issues;
        }

        var start = layout.GetRoomAtPositon(layout.startingPosition);
        if (start == null)
        {
            Add(LayoutIssueSeverity.Error, null, "No starting room. Right-click a room and choose Set Starting Room.");
        }

        var capabilitiesKnown = layout.traversalCapabilities is { Count: > 0 };
        if (!capabilitiesKnown)
        {
            Add(LayoutIssueSeverity.Warning, null,
                "No traversal capabilities - set an item order so gates and reachability can be checked.");
        }

        foreach (var room in layout.roomAbstracts)
        {
            CheckDoors(layout, room, Add);
            CheckAgainstRoomData(layout, room, capabilitiesKnown, Add);
            CheckItemGate(layout, room, capabilitiesKnown, Add);
        }

        CheckItems(layout, Add);
        CheckGoal(layout, Add);

        if (start == null || !capabilitiesKnown) return issues;

        reachability = layout.Explore();
        CheckReachability(layout, reachability, Add);
        return issues;
    }

    private delegate void Report(LayoutIssueSeverity severity, RoomAbstract room, string message);

    private static void CheckDoors(RoomLayout layout, RoomAbstract room, Report add)
    {
        var info = room.assignedRoomInfo;

        if (room.exits.Count == 0)
        {
            add(LayoutIssueSeverity.Warning, room, "has no connected doors");
        }

        foreach (var exit in room.exits)
        {
            var door = $"{exit.direction} door at {exit.localGridPosition}";
            var authored = info.LimitationsFor(exit);

            if (authored == null)
            {
                add(LayoutIssueSeverity.Error, room, $"{door} is not in the room data - was the scene re-exported?");
                continue;
            }

            if (!authored.CanSupportExitAbstract(exit))
            {
                add(LayoutIssueSeverity.Error, room, $"{door} was not authored to carry its gate ({Describe(exit.toExit)})");
            }

            var beyond = layout.GetRoomAtPositon(exit.TargetPosition());
            if (beyond == null)
            {
                add(LayoutIssueSeverity.Error, room, $"{door} opens onto nothing");
            }
            else if (layout.GetConnectedExit(exit) == null)
            {
                add(LayoutIssueSeverity.Error, room,
                    $"{door} is one-sided: {beyond.assignedRoomInfo.sceneName} has no door back");
            }
            else if (!room.IsSafeToTurnBack(exit))
            {
                add(LayoutIssueSeverity.Info, room, $"{door} is an unsafe entry - arriving through it is one-way");
            }
        }

        foreach (var required in info.requiredExits)
        {
            if (!room.ExitUsed(required))
            {
                add(LayoutIssueSeverity.Error, room, $"required {required.direction} door at {required.localGridPosition} is not connected");
            }
        }

        foreach (var neighbour in room.GetConnectedRooms(layout.grid))
        {
            var from = info.environmentType;
            var to = neighbour.assignedRoomInfo.environmentType;
            if (from == to || room.index > neighbour.index) continue;
            if (info.roomType == RoomType.TransitionRoom || neighbour.assignedRoomInfo.roomType == RoomType.TransitionRoom) continue;

            add(LayoutIssueSeverity.Info, room,
                $"joins {to} ({neighbour.assignedRoomInfo.sceneName}) directly, without a transition room");
        }
    }

    /// <summary>
    /// <see cref="RoomInfo.MatchesAbstract"/> for one room, ignoring the door results <see cref="CheckDoors"/>
    /// reports. Runs only when the layout has capabilities.
    /// </summary>
    private static void CheckAgainstRoomData(RoomLayout layout, RoomAbstract room, bool capabilitiesKnown, Report add)
    {
        var info = room.assignedRoomInfo;
        if (!capabilitiesKnown || info.traversalLimitations == null) return;
        if (room.ExpectedCapabilities(layout.traversalCapabilities) == null)
        {
            add(LayoutIssueSeverity.Error, room,
                $"expects {room.expectedCapabilitiesIndex} items but the item order only has {layout.traversalCapabilities.Count - 1}");
            return;
        }

        var result = info.MatchesAbstract(layout, room);
        switch (result)
        {
            case RoomMatchResult.Success:
            case RoomMatchResult.PossibleExitMismatch:
            case RoomMatchResult.RequiredExitMismatch:
                return;
            case RoomMatchResult.MustBeStartRoom:
                add(LayoutIssueSeverity.Error, room, "is a starting room scene; flag it as the start or an environment start");
                return;
            case RoomMatchResult.MustBeItemRoom:
                add(LayoutIssueSeverity.Error, room, "is an item room scene with no item in it");
                return;
            case RoomMatchResult.ItemNotSupported:
                add(LayoutIssueSeverity.Error, room, $"cannot hold {room.majorItem}; it only takes {string.Join(", ", info.itemRoomLimitations)}");
                return;
            case RoomMatchResult.RoomLimitationMismatch:
                add(LayoutIssueSeverity.Error, room,
                    $"cannot be survived with the {room.expectedCapabilitiesIndex} items expected on arrival");
                return;
            default:
                add(LayoutIssueSeverity.Error, room, $"does not match its room data: {result}");
                return;
        }
    }

    private static void CheckItemGate(RoomLayout layout, RoomAbstract room, bool capabilitiesKnown, Report add)
    {
        var info = room.assignedRoomInfo;
        if (!info.hasItemGate) return;

        if (layout.itemOrder != null && layout.itemOrder.Contains(room.majorItem))
        {
            add(LayoutIssueSeverity.Error, room, $"holds {room.majorItem} behind an item gate; gated item rooms only take bonus items");
        }

        if (!capabilitiesKnown || room.itemGateRequirements == null) return;

        var gate = Describe(room.itemGateRequirements);
        var opensAt = ItemGates.OpensAt(info.itemGate, room.itemGateRequirements, layout.traversalCapabilities);
        if (opensAt < 0)
        {
            add(LayoutIssueSeverity.Error, room, $"nothing in the item order opens its item gate ({gate})");
        }
        else if (opensAt <= room.expectedCapabilitiesIndex)
        {
            add(LayoutIssueSeverity.Warning, room, $"its item gate ({gate}) is already open with the {room.expectedCapabilitiesIndex} items expected on arrival");
        }
    }

    private static void CheckItems(RoomLayout layout, Report add)
    {
        var holders = new Dictionary<MajorItem, RoomAbstract>();

        foreach (var room in layout.roomAbstracts)
        {
            if (room.majorItem == MajorItem.None) continue;

            if (holders.TryGetValue(room.majorItem, out var first))
            {
                add(LayoutIssueSeverity.Error, room, $"holds {room.majorItem}, which {first.assignedRoomInfo.sceneName} already holds");
                continue;
            }

            holders[room.majorItem] = room;

            if (room.assignedRoomInfo.roomType != RoomType.ItemRoom && room.assignedRoomInfo.roomType != RoomType.BossRoom)
            {
                add(LayoutIssueSeverity.Warning, room, $"holds {room.majorItem} but is a {room.assignedRoomInfo.roomType} scene, not an item room");
            }
        }

        if (layout.itemOrder == null) return;

        foreach (var item in layout.itemOrder)
        {
            if (!holders.ContainsKey(item))
            {
                add(LayoutIssueSeverity.Error, null, $"{item} is in the item order but no room holds it");
            }
        }
    }

    private static void CheckGoal(RoomLayout layout, Report add)
    {
        var hasGoal = layout.roomAbstracts.Any(r =>
            r.assignedRoomInfo.roomType == RoomType.MegaBeast || r.assignedRoomInfo.boss == BossName.BeastRemnants);

        if (!hasGoal)
        {
            add(LayoutIssueSeverity.Info, null,
                "No MegaBeast room, so there is nothing to finish at and soft locks after the last item go unchecked");
        }

        if (!layout.roomAbstracts.Any(r => r.assignedRoomInfo.roomType == RoomType.SaveRoom))
        {
            add(LayoutIssueSeverity.Info, null, "No save room");
        }
    }

    private static void CheckReachability(RoomLayout layout, LayoutReachability reachability, Report add)
    {
        foreach (var room in reachability.unreachableRooms)
        {
            add(LayoutIssueSeverity.Error, room, "cannot be reached");
        }

        var itemCount = layout.itemOrder?.Count ?? 0;
        if (reachability.finalCapabilityIndex < itemCount)
        {
            var stuck = layout.itemOrder[reachability.finalCapabilityIndex];
            add(LayoutIssueSeverity.Error, layout.roomAbstracts.FirstOrDefault(r => r.majorItem == stuck),
                $"only {reachability.finalCapabilityIndex}/{itemCount} traversal items collectable; stuck before {stuck}");
        }

        foreach (var item in reachability.itemsReachableOutOfOrder)
        {
            add(LayoutIssueSeverity.Error, layout.roomAbstracts.FirstOrDefault(r => r.majorItem == item),
                $"{item} can be collected before the items ahead of it in the order");
        }

        foreach (var softLock in reachability.softLocks)
        {
            var door = softLock.enteredVia == null
                ? "from the start"
                : $"through its {softLock.enteredVia.direction} door at {softLock.enteredVia.localGridPosition}";
            var escape = softLock.escapableAt < 0 ? "never" : $"only with {softLock.escapableAt} items";
            add(LayoutIssueSeverity.Error, softLock.room,
                $"soft lock ({softLock.region}): entered {door} with {softLock.trappedFrom} items, escapable {escape}");
        }

        foreach (var room in layout.roomAbstracts)
        {
            var at = reachability.FirstReachedAt(room);
            if (at >= 0 && at < room.expectedCapabilitiesIndex)
            {
                add(LayoutIssueSeverity.Warning, room,
                    $"reached with {at} items but expects {room.expectedCapabilitiesIndex} (Stamp Expected fixes the expectation)");
            }
        }
    }

    /// <summary>A gate as a short phrase.</summary>
    public static string Describe(TraversalRequirements requirements)
    {
        if (requirements == null) return "no gate";

        var parts = new List<string>();
        if (requirements.requiredDamageType != 0 && requirements.requiredDamageType != DamageType.Generic)
            parts.Add(requirements.requiredDamageType.ToString());
        if (requirements.minEffectiveJumpHeight > Constants.startingMaxJumpHeight)
            parts.Add($"jump {requirements.minEffectiveJumpHeight:0.#}");
        foreach (var ability in GatedAbilities.inRollOrder)
        {
            if (requirements.Requires(ability)) parts.Add(ability.ToString());
        }

        if (requirements.requiredEnvironmentalResistance != EnvironmentalEffect.None)
            parts.Add(requirements.requiredEnvironmentalResistance.ToString());

        return parts.Count == 0 ? "open" : string.Join(" + ", parts);
    }
}
