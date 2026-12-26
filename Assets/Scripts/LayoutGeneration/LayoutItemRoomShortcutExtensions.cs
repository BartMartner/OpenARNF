using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The last thing generation does to a finished layout: hang one shortcut off each traversal item room,
/// locked with the ability that room just handed the player.
///
/// An item room is a dead end by construction - it is placed at the end of a branch and nothing else is
/// allowed to path through it - so the walk back out is the walk in, reversed. That reads as a long
/// corridor rather than a map. Where a room from an earlier stretch of the run happens to sit one cell
/// away, a single room dropped into the gap turns that corridor into a loop, and gating it with the item's
/// own affordance means the loop cannot be walked until the item is in hand.
///
/// <see cref="LayoutPlacementExtensions.SmartConnectRooms"/> and
/// <see cref="LayoutPlacementExtensions.TryConnectRoomToNeighborsHaphazard"/> already do this for ordinary
/// rooms and both deliberately refuse major item rooms, which is the hole this fills.
///
/// <para><b>Where a gate can live</b>, measured across the 696 exported rooms. Of 3783 doors, only 67
/// support phase-through-walls, 135 carry a jump height and 102 ignore-terrain; every other door is plain,
/// and a plain door expresses a damage type and nothing else. So the gate cannot be assumed to fit on the
/// target's door - that assumption made an earlier version of this a damage-type-items-only feature. The
/// connector has to be able to carry it too, which is what <see cref="GateSite"/> enumerates.</para>
/// </summary>
public static class LayoutItemRoomShortcutExtensions
{
    /// <summary>Which doors, or which room, actually hold the lock.</summary>
    private enum GateSite
    {
        /// <summary>
        /// The target's own door and the one facing it. Only works where the target happens to own a door
        /// that expresses the affordance, which for most gates it does not.
        /// </summary>
        TargetDoors,

        /// <summary>
        /// The connector's own door facing the item room, which is the <c>*1x2VeryHigh*</c> shape: a
        /// required exit carrying a jump height, no traversal path. The room itself is the lock - walk in
        /// from the target's side and look at it, pay the affordance to get through.
        ///
        /// It has to be that door and not the one facing the target. Gating only the target-facing door
        /// would leave the way on to the item room plain and the lock bypassable; gating the item-room-
        /// facing door puts it across the only route that matters.
        /// </summary>
        ConnectorDoors,

        /// <summary>The connector's traversal path, crossed in the middle, with every door ordinary.</summary>
        ConnectorPath,
    }

    /// <summary>Why a neighbouring room was not usable as the far end of a shortcut.</summary>
    internal enum ShortcutRejection
    {
        /// <summary>
        /// Later in the run than this item room is allowed to reach back to. Normally that means "not
        /// strictly earlier"; an item room that is not off a boss room may take its own tier as well.
        /// </summary>
        NotALesserPath,

        /// <summary>
        /// The layout claims the player has been there by then, but nothing already built lets them in
        /// until later - every door into it is a barrier that holds past the index it reports.
        /// </summary>
        NotOpenYet,

        /// <summary>The item room already has a door to it.</summary>
        AlreadyConnected,

        /// <summary>Another environment, another environmental effect, a boss, a start or an item room.</summary>
        RoomRule,

        /// <summary>No free door facing back this way, or the only one drops the player somewhere they cannot return from.</summary>
        NoUsableDoor,

        /// <summary>Everything lined up except that nothing could carry the gate.</summary>
        GateCarriedByNothing,
    }

    /// <summary>
    /// What one item room's search ran into, kept distinct-by-room so the numbers read as "three
    /// neighbours, two not lesser" rather than counting the same room once per door tried.
    /// </summary>
    private sealed class ShortcutSearch
    {
        public readonly Dictionary<ShortcutRejection, HashSet<RoomAbstract>> rejected = new();

        public int doorsTried;
        public int connectorsSeated;

        public void Reject(ShortcutRejection reason, RoomAbstract room)
        {
            if (room == null) return;

            if (!rejected.TryGetValue(reason, out var set))
            {
                set = new HashSet<RoomAbstract>();
                rejected[reason] = set;
            }

            set.Add(room);
        }

        public string Describe()
        {
            if (doorsTried == 0) return "no free door in the item room";

            var parts = rejected.Where(kvp => kvp.Value.Count > 0)
                .OrderBy(kvp => kvp.Key.ToString(), System.StringComparer.Ordinal)
                .Select(kvp => $"{kvp.Key} {kvp.Value.Count}")
                .ToList();

            var summary = parts.Count > 0 ? string.Join(", ", parts) : "no neighbouring room at all";
            return $"{doorsTried} doors, {connectorsSeated} connectors seated, rejected: {summary}";
        }
    }

    /// <summary>
    /// One shortcut per traversal item, taking the best candidate found rather than rolling for one, so the
    /// only randomness this step consumes is the door requirements it has to roll and the seed of any room
    /// it places.
    /// </summary>
    /// <param name="report">cleared, then given one line per traversal item</param>
    /// <returns>how many shortcuts were wired</returns>
    public static int AddItemRoomShortcuts(this RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, List<string> report)
    {
        report.Clear();

        if (layout.itemOrder == null || layout.traversalCapabilities == null) return 0;

        var added = 0;

        for (var i = 0; i < layout.itemOrder.Count; i++)
        {
            //capabilities[0] is the empty hand, so the abilities itemOrder[i] grants are at i + 1
            var gainedIndex = i + 1;
            if (gainedIndex >= layout.traversalCapabilities.Count) break;

            var item = layout.itemOrder[i];
            var itemRoom = layout.GetItemRoom(i);

            if (!SuitableShortcutSource(itemRoom, gainedIndex))
            {
                report.Add($"{item}: no shortcut - item room unsuitable or missing");
                continue;
            }

            var gate = layout.traversalCapabilities[gainedIndex].lastGainedAffordance;

            /*Some items grant nothing a lock can express - a damage type already held, say - and leave
             * lastGainedAffordance at its defaults, which every capability set satisfies. Wiring that as a
             * lock would open the item room straight onto an area the player has already been, which is the
             * opposite of what this is for.*/
            if (layout.GetIndexOfFirstSuitableCapabilities(gate) < gainedIndex)
            {
                report.Add($"{item}: no shortcut - grants nothing a lock can express");
                continue;
            }

            /*A resistance gate is the connector's own hazard, and that cannot stack on a hazard already
             * there: FinishLayout reassigns the effect of a room whose every exit leads into one hazard,
             * which drops the gate and leaves the connector enterable before the item. The target always
             * shares the item room's effect, so checking the item room covers both neighbours.*/
            if (gate.requiredEnvironmentalResistance != EnvironmentalEffect.None &&
                itemRoom.environmentalEffect.RequiresTraversalAbility())
            {
                report.Add($"{item}: no shortcut - resistance gate would stack on " +
                           $"{itemRoom.environmentalEffect}");
                continue;
            }

            var search = new ShortcutSearch();
            var shortcut = FindShortcut(layout, roomInfos, itemRoom, gate, search);

            if (shortcut != null && WireShortcut(layout, random, itemRoom, shortcut, gate))
            {
                added++;
                report.Add(
                    $"{item} {itemRoom.gridPosition}: {Describe(shortcut)} -> " +
                    $"{shortcut.target.assignedRoomInfo.sceneName} {shortcut.target.gridPosition}");
                continue;
            }

            report.Add($"{item} {itemRoom.gridPosition}: no shortcut - {search.Describe()} " +
                       $"[gate: {Flatten(gate)}]");
        }

        /*One Log rather than one per item: this is the only place the step's decisions are visible, and a
         * run that wired nothing is exactly the run worth reading.*/
        UnityEngine.Debug.Log($"Item room shortcuts: {added} wired.\n" + string.Join("\n", report));

        return added;
    }

    private static string Describe(Shortcut shortcut)
    {
        return shortcut.connectorInfo == null
            ? "gated door direct"
            : $"via {shortcut.connectorInfo.sceneName} ({shortcut.gateSite})";
    }

    /// <summary>The multi-line requirement dump reduced to something that fits on a report line.</summary>
    private static string Flatten(TraversalRequirements requirements)
    {
        return string.Join("; ", requirements.ToString()
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0));
    }

    /// <summary>
    /// A shortcut worth wiring: which room it reaches back to, and - when the two do not already touch -
    /// the one room that goes in the gap.
    /// </summary>
    private sealed class Shortcut
    {
        /// <summary>The item room's own door, into the connector or straight into the target.</summary>
        public ExitLimitations itemRoomExit;

        /// <summary>The earlier room this reaches back to.</summary>
        public RoomAbstract target;

        /// <summary>The target's door.</summary>
        public ExitLimitations targetExit;

        /// <summary>What the layout expects the player to have at <see cref="targetExit"/>.</summary>
        public int targetDoorIndex;

        /// <summary>What the connector claims - which of its two neighbours it is first reachable from.</summary>
        public int connectorIndex;

        /// <summary>The room to place in the gap, or null when the two rooms already border each other.</summary>
        public RoomInfo connectorInfo;

        public Int2D connectorPosition;

        /// <summary>The connector's door back to the item room.</summary>
        public ExitLimitations connectorEntrance;

        /// <summary>The connector's door on to the target.</summary>
        public ExitLimitations connectorExit;

        public GateSite gateSite;

        /// <summary>
        /// <see cref="GateSite.ConnectorDoors"/> only: whether the door on to the target carries the gate
        /// as well. Decided by the room data - a door authored with the affordance cannot be rolled
        /// ordinary requirements at the capabilities the player has standing there, and a plain one cannot
        /// carry the gate - so it is never a free choice.
        /// </summary>
        public bool connectorExitGated;

        /// <summary>
        /// The hazard the connector itself carries, when the gate is one a hazard can express. None
        /// everywhere else, which is most of them.
        /// </summary>
        public EnvironmentalEffect connectorEffect;
    }

    /// <summary>
    /// Where a hazard must never be placed, matching
    /// <see cref="LayoutPlacementExtensions.GetEnvironmentalEffect"/>, which logs and strips one assigned
    /// in these. A gate in one of them stays on the door and the loop stays walkable from the item room's
    /// side - a content limit rather than a choice. None of the corpus's environmental gates currently land
    /// in one.
    /// </summary>
    private static readonly HashSet<EnvironmentType> HazardFreeEnvironments = new()
    {
        EnvironmentType.Surface, EnvironmentType.ForestSlums, EnvironmentType.BeastGuts, EnvironmentType.Glitch,
    };

    /// <summary>
    /// The hazard the connector should carry, or None.
    ///
    /// A gate the player pays for with a shell is a hazard filling the room, not a sign on its door. Written
    /// as an exit requirement it governs only <em>reaching</em> that door from inside its own room, and
    /// <see cref="RoomTraversalExtensions"/>'s barrier check counts <see cref="GatedAbility"/> and nothing
    /// else - so the player walks in from the item room's side for free and the loop is open before the item
    /// is. Measured over the password corpus, 8 of the 9 environmental gates leaked that way. Carried by the
    /// room, <see cref="RoomTraversalExtensions.CanBeEnteredWith"/> shuts it from both sides, which is what
    /// the lock was always meant to do.
    ///
    /// Water still fills the room but shuts nothing - the player swims in without the shell - so there the
    /// lock is a jump out of reach underwater, which <see cref="WaterJumpLocks"/> insists on.
    ///
    /// Only where the connector is the lock. A gate on the target's own doors is a different shape, and the
    /// connector between them is an ordinary room that should stay ordinary.
    /// </summary>
    private static EnvironmentalEffect ConnectorHazard(GateSite site, TraversalRequirements gate,
        EnvironmentType environment)
    {
        if (site == GateSite.TargetDoors) return EnvironmentalEffect.None;
        if (HazardFreeEnvironments.Contains(environment)) return EnvironmentalEffect.None;

        return gate.requiredEnvironmentalResistance;
    }

    /// <summary>
    /// A traversal path splits a room in two and decides which side each door lands on, so a split item
    /// room would put the new door wherever the geometry fell rather than where the player picks the item
    /// up. Measured as free: none of the 16 item rooms in the catalogue carries one.
    /// </summary>
    private static bool SuitableShortcutSource(RoomAbstract itemRoom, int gainedIndex)
    {
        if (itemRoom?.assignedRoomInfo == null) return false;
        if (itemRoom.traversalPathRequirements.Count > 0) return false;
        if (itemRoom.assignedRoomInfo.traversalPaths.Count > 0) return false;
        return itemRoom.expectedCapabilitiesIndex < gainedIndex;
    }

    /// <summary>
    /// Every shortcut this item room could have, reduced to the one to build.
    ///
    /// Ordering, in order: a direct door beats placing a room, since it costs no space; then the target the
    /// player saw earliest, which is the one a loop back to is worth most; then the least-used room in the
    /// layout, so runs do not keep reaching for the same scene. Ties fall through to the order the
    /// catalogue is walked in, which is stable for a given seed.
    /// </summary>
    private static Shortcut FindShortcut(RoomLayout layout, Dictionary<EnvironmentType, RoomLists> roomInfos,
        RoomAbstract itemRoom, TraversalRequirements gate, ShortcutSearch search)
    {
        var candidates = new List<Shortcut>();
        var entryCapabilities = layout.traversalCapabilities[itemRoom.expectedCapabilitiesIndex];
        var effect = itemRoom.environmentalEffect;
        var maxTargetDoorIndex = FurthestForwardTargetAllowed(layout, itemRoom);

        foreach (var exit in itemRoom.GetAllUnusedExits())
        {
            if (itemRoom.minorItems.Any(m => m.ExitConflicts(exit))) continue;

            var cell = itemRoom.GetExitTarget(exit);
            if (!layout.ContainsPosition(cell)) continue;

            search.doorsTried++;

            if (layout.GetRoomAtPositon(cell) != null)
            {
                CollectDirectShortcut(layout, itemRoom, exit, cell, maxTargetDoorIndex, gate, search,
                    candidates);
                continue;
            }

            if (!exit.toExit.CapabilitesSufficient(entryCapabilities, effect)) continue;
            CollectBridgedShortcuts(layout, roomInfos, itemRoom, exit, cell, maxTargetDoorIndex, gate, search,
                candidates);
        }

        /*Earliest target first, ahead of everything else: reaching back further is the whole point, and
         * same-tier is only ever a fallback for when nothing earlier is in range.*/
        return candidates
            .OrderBy(c => c.targetDoorIndex)
            .ThenBy(c => c.connectorInfo == null ? 0 : 1)
            .ThenBy(c => c.connectorInfo == null ? 0 : RoomUseCount(layout, c.connectorInfo))
            .ThenBy(c => c.connectorInfo == null ? 0 : c.connectorInfo.size.x * c.connectorInfo.size.y)
            .FirstOrDefault();
    }

    /// <summary>
    /// How far forward in the run a target may sit. Normally the item room reaches back strictly earlier
    /// than itself, so the loop joins two stretches rather than doubling up one. An item room that is not
    /// off a boss room may also take its own tier, as a fallback when nothing earlier is within reach -
    /// better a same-tier loop than another dead end.
    ///
    /// Read off the grid rather than from <see cref="RoomAbstract.preBossRoom"/>, which FinishLayout does
    /// not fill in until after this step runs.
    /// </summary>
    private static int FurthestForwardTargetAllowed(RoomLayout layout, RoomAbstract itemRoom)
    {
        var offABossRoom = itemRoom.GetConnectedRooms(layout.grid)
            .Any(r => r.assignedRoomInfo != null && r.assignedRoomInfo.boss != BossName.None);

        return offABossRoom ? itemRoom.expectedCapabilitiesIndex - 1 : itemRoom.expectedCapabilitiesIndex;
    }

    /// <summary>
    /// The two rooms already touch, so the gate has to hang on the pair of doors between them - there is no
    /// room in between to carry it. That restricts this case to affordances a door can express.
    /// </summary>
    private static void CollectDirectShortcut(RoomLayout layout, RoomAbstract itemRoom, ExitLimitations exit,
        Int2D cell, int maxTargetDoorIndex, TraversalRequirements gate, ShortcutSearch search,
        List<Shortcut> candidates)
    {
        var target = layout.GetRoomAtPositon(cell);
        var rejection = QualifiesAsTarget(layout, itemRoom, target);

        if (rejection != null)
        {
            search.Reject(rejection.Value, target);
            return;
        }

        var entrance = ReciprocalExit(layout, target, cell, exit.direction, itemRoom);
        if (entrance == null)
        {
            search.Reject(ShortcutRejection.NoUsableDoor, target);
            return;
        }

        var doorIndex = target.GetExpectedCapabilitiesIndex(entrance.localGridPosition);
        if (doorIndex > maxTargetDoorIndex)
        {
            search.Reject(ShortcutRejection.NotALesserPath, target);
            return;
        }

        if (!OpenToThePlayerBy(layout, target, doorIndex))
        {
            search.Reject(ShortcutRejection.NotOpenYet, target);
            return;
        }

        /*The two rooms already touch, so there is no connector to make hazardous and an environmental gate
         * would be a requirement on a pair of doors and nothing else. See <see cref="ConnectorHazard"/>.*/
        if (gate.requiredEnvironmentalResistance != EnvironmentalEffect.None ||
            !exit.toExit.CanSatisfyRequirements(gate) || !entrance.toExit.CanSatisfyRequirements(gate))
        {
            search.Reject(ShortcutRejection.GateCarriedByNothing, target);
            return;
        }

        candidates.Add(new Shortcut
        {
            itemRoomExit = exit, target = target, targetExit = entrance, targetDoorIndex = doorIndex,
            gateSite = GateSite.TargetDoors,
        });
    }

    /// <summary>
    /// Whether anything already in the layout lets the player into this room by <paramref name="doorIndex"/>.
    ///
    /// <see cref="RoomAbstract.expectedCapabilitiesIndex"/> is generation's claim about when a room opens
    /// up, and every shortcut rests on that claim being true - reaching back to somewhere the player has
    /// already been is the entire point. The claim can sit low while every door into the room is a
    /// <see cref="GatedAbility"/> barrier that holds until much later, because
    /// <see cref="RoomTraversalExtensions.TryTraverseExit"/> reads those as sealing the doorway from both
    /// sides. Aimed at one of those, a shortcut reaches back to a room nobody has seen and spends a
    /// connector hanging a second dead end off the first.
    ///
    /// One door step rather than a walk of the whole layout: the question is only whether any neighbour
    /// opens into the room at all, and the honest answer costs a full <see cref="LayoutReachabilityExtensions.Explore"/>
    /// per candidate for a check that fires on a sealed room and nothing else.
    /// </summary>
    internal static bool OpenToThePlayerBy(RoomLayout layout, RoomAbstract target, int doorIndex)
    {
        if (doorIndex < 0 || doorIndex >= layout.traversalCapabilities.Count) return true;

        var capabilities = layout.traversalCapabilities[doorIndex];
        var grid = layout.grid; //a fresh RoomGrid per access, so not inside the loop

        foreach (var door in target.exits)
        {
            var neighbour = grid.RoomAt(door.TargetPosition());
            if (neighbour == null) continue;

            var inbound = grid.ConnectedExit(door);
            if (inbound == null) continue;

            if (neighbour.TryTraverseExit(grid, neighbour.TraversalRegionAt(inbound.localGridPosition),
                    inbound, capabilities, out _, out _) == ExitTraversal.Traversable)
            {
                return true;
            }
        }

        return false;
    }

    internal static int RoomUseCount(RoomLayout layout, RoomInfo info)
    {
        return layout.roomCounts.TryGetValue(info.sceneName, out var count) ? count : 0;
    }

    /// <summary>
    /// Every way one catalogue room seated in <paramref name="entranceCell"/> could reach an earlier room.
    ///
    /// Rooms with required exits are emphatically <em>not</em> skipped: 80 of the 148 rooms that have them
    /// carry a jump height on one, and that includes the whole <c>*1x2VeryHigh*</c> family, which is where
    /// the tall jump gates live. What a required exit does demand is that it gets wired, or the room fails
    /// <see cref="RoomInfo.MatchesAbstract"/> with RequiredExitMismatch - so every one of them has to be
    /// either the door back to the item room or the door on to the target.
    /// </summary>
    private static void CollectBridgedShortcuts(RoomLayout layout,
        Dictionary<EnvironmentType, RoomLists> roomInfos, RoomAbstract itemRoom,
        ExitLimitations itemRoomExit, Int2D entranceCell, int maxTargetDoorIndex,
        TraversalRequirements gate, ShortcutSearch search, List<Shortcut> candidates)
    {
        var environment = itemRoom.assignedRoomInfo.environmentType;
        if (!roomInfos.TryGetValue(environment, out var roomList)) return;

        var effect = itemRoom.environmentalEffect;
        var entryCapabilities = layout.traversalCapabilities[itemRoom.expectedCapabilitiesIndex];
        var entranceDirection = itemRoomExit.direction.Opposite();

        foreach (var info in roomList.generalRoomInfos)
        {
            /*One path at most: the room has to be a single gate between two doors, and nothing here decides
             * which of several paths a door sits behind.*/
            if (info.traversalPaths.Count > 1) continue;

            var path = info.traversalPaths.Count == 1 ? info.traversalPaths[0] : null;
            var pathCanGate = path != null && path.limitations.CanSatisfyRequirements(gate);

            //a path this step cannot use as the lock would split the connector for no reason
            if (path != null && !pathCanGate) continue;

            /*A resistance is a soft gate, easily pushed through without the item, and a single hazardous
             * cell barely reads as a lock at all. Only a room with some extent to it earns the loop.*/
            if (gate.requiredEnvironmentalResistance != EnvironmentalEffect.None &&
                info.size.x * info.size.y < 2) continue;

            foreach (var entrance in info.possibleExits)
            {
                if (entrance.direction != entranceDirection) continue;

                var connector = layout.grid.TryPlaceRoomByEntrance(info, entranceCell, entrance, null, true);
                if (connector == null || !FitsEnvironment(layout, connector, environment)) continue;

                search.connectorsSeated++;

                foreach (var exit in info.possibleExits)
                {
                    if (exit.MatchesPosAndDir(entrance)) continue;
                    if (!AllRequiredExitsWired(info, entrance, exit)) continue;

                    var cell = connector.GetExitTarget(exit);
                    if (!layout.ContainsPosition(cell)) continue;

                    var target = layout.GetRoomAtPositon(cell);
                    var rejection = QualifiesAsTarget(layout, itemRoom, target);

                    if (rejection != null)
                    {
                        search.Reject(rejection.Value, target);
                        continue;
                    }

                    var targetExit = ReciprocalExit(layout, target, cell, exit.direction, null);
                    if (targetExit == null)
                    {
                        search.Reject(ShortcutRejection.NoUsableDoor, target);
                        continue;
                    }

                    var doorIndex = target.GetExpectedCapabilitiesIndex(targetExit.localGridPosition);
                    if (doorIndex > maxTargetDoorIndex)
                    {
                        search.Reject(ShortcutRejection.NotALesserPath, target);
                        continue;
                    }

                    if (!OpenToThePlayerBy(layout, target, doorIndex))
                    {
                        search.Reject(ShortcutRejection.NotOpenYet, target);
                        continue;
                    }

                    /*Each site is validated end to end rather than picked and then checked: whether a
                     * site works depends on the capabilities the connector ends up claiming, and that
                     * depends on the site. First one that holds wins, connector sites first - a connector
                     * is drawn from the whole catalogue and can be chosen *for* its ability to carry the
                     * gate, whereas the target is whatever the layout already put there.*/
                    Shortcut built = null;

                    foreach (var site in GateSitesInPreferenceOrder)
                    {
                        built = TryBuildShortcut(layout, site, itemRoom, itemRoomExit, info, connector,
                            entrance, exit, target, targetExit, doorIndex, path, pathCanGate, gate);
                        if (built != null) break;
                    }

                    if (built == null)
                    {
                        search.Reject(ShortcutRejection.GateCarriedByNothing, target);
                        continue;
                    }

                    candidates.Add(built);
                }
            }
        }
    }

    private static readonly GateSite[] GateSitesInPreferenceOrder =
        { GateSite.ConnectorPath, GateSite.ConnectorDoors, GateSite.TargetDoors };

    /// <summary>
    /// One candidate site, fully checked: where the lock sits, what the connector can therefore claim, and
    /// whether every door that is not carrying the gate can be rolled ordinary requirements at the
    /// capabilities the player will actually have standing at it.
    ///
    /// That last part is not a formality. <see cref="LayoutExtensions.GetSuitableRequirements"/> logs an
    /// error and returns null rather than inventing requirements it cannot meet, so a door authored with a
    /// 17.5 jump simply cannot be an ordinary door for a player who has not got the jump yet.
    /// </summary>
    private static Shortcut TryBuildShortcut(RoomLayout layout, GateSite site, RoomAbstract itemRoom,
        ExitLimitations itemRoomExit, RoomInfo info, RoomAbstract connector, ExitLimitations entrance,
        ExitLimitations exit, RoomAbstract target, ExitLimitations targetExit, int targetDoorIndex,
        TraversalPath path, bool pathCanGate, TraversalRequirements gate)
    {
        var effect = itemRoom.environmentalEffect;
        var entryCapabilities = layout.traversalCapabilities[itemRoom.expectedCapabilitiesIndex];

        //always ordinary: the player is standing on the item when they walk out this way
        if (!itemRoomExit.toExit.CapabilitesSufficient(entryCapabilities, effect)) return null;

        /*What the connector can claim. Only a gate on the target's own door stops the player leaving the
         * target and stepping in, so that is the one site where the connector is reachable solely through
         * the item room. Everywhere else they can walk in from the low side - CanPassBarrierBeyondDoor
         * deliberately does not count jump height - and the connector has to say so.*/
        var connectorEffect = ConnectorHazard(site, gate, info.environmentType);

        //the connector's own doors are judged in the room they belong to, which matters for jumps in water
        var connectorRoomEffect = effect | connectorEffect;

        /*An environmental gate is a lock only where something is actually made hazardous. On the target's
         * own doors there is no room to make so, and in a hazard-free environment the connector may not be
         * made so either - both leave the requirement sitting on a door, where it reads as a lock to
         * generation and to the walk and stops nobody in the built room.*/
        if (gate.requiredEnvironmentalResistance != EnvironmentalEffect.None &&
            connectorEffect == EnvironmentalEffect.None)
        {
            return null;
        }

        /*A connector carrying the hazard cannot be entered at all until the player holds the resistance, so
         * that - not the target's door - is when it opens up, and expectedCapabilitiesIndex has to say so or
         * it repeats the lie this step now rejects targets for. Water is the exception: the player swims in
         * from the target's side without it, like any door-gated connector.*/
        var hazardSeals = connectorEffect != EnvironmentalEffect.None &&
                          connectorEffect != EnvironmentalEffect.Underwater;
        var hazardIndex = hazardSeals ? layout.GetIndexOfFirstSuitableCapabilities(gate) : -1;

        var connectorIndex = site == GateSite.TargetDoors
            ? itemRoom.expectedCapabilitiesIndex
            : hazardIndex >= 0
                ? hazardIndex
                : targetDoorIndex;

        var connectorCapabilities = layout.traversalCapabilities[connectorIndex];
        if (!info.traversalLimitations.CapabilitesSufficient(connectorCapabilities, effect)) return null;

        //in water the lock is a jump, and it only holds where the room actually has one out of reach
        if (connectorEffect == EnvironmentalEffect.Underwater &&
            !WaterJumpLocks(site, entrance, path, connectorCapabilities))
        {
            return null;
        }

        var connectorExitGated = false;

        switch (site)
        {
            case GateSite.ConnectorPath:
                /*Strictly earlier targets only, and not by choice: a path-gated connector is the one kind
                 * this step builds that carries traversalPathRequirements, and FinishLayout throws when
                 * such a room has doors on both sides leading to rooms at its own index. A same-tier target
                 * makes both of its neighbours match. The door-gated sites carry no path and are free of
                 * it, so the fallback lives there instead of relaxing the check.*/
                if (targetDoorIndex >= itemRoom.expectedCapabilitiesIndex) return null;
                if (!pathCanGate || !PathGateHolds(connector, path, entrance, exit)) return null;
                if (!SafeToEnterFromTarget(exit)) return null;
                if (!entrance.toExit.CapabilitesSufficient(connectorCapabilities, connectorRoomEffect)) return null;
                if (!exit.toExit.CapabilitesSufficient(connectorCapabilities, connectorRoomEffect)) return null;
                if (!targetExit.toExit.CapabilitesSufficient(connectorCapabilities, effect)) return null;
                break;

            case GateSite.ConnectorDoors:
                if (path != null) return null;
                if (!entrance.toExit.CanSatisfyRequirements(gate)) return null;
                if (!SafeToEnterFromTarget(exit)) return null;

                /*Ordinary wherever the room data allows it. Only a door authored with the affordance -
                 * VeryHighDownLeft01 puts 17.5 on both of its - cannot be rolled ordinary for a player who
                 * has not got it yet, and then it has to carry the gate instead. Asking instead whether the
                 * door *can* carry the gate gets damage types wrong: a plain door supports every colour, so
                 * every plain far door came out gated and the shortcut grew a second, pointless rocket
                 * door.*/
                connectorExitGated = !exit.toExit.CapabilitesSufficient(connectorCapabilities, connectorRoomEffect);
                if (connectorExitGated && !exit.toExit.CanSatisfyRequirements(gate)) return null;

                if (!targetExit.toExit.CapabilitesSufficient(connectorCapabilities, effect)) return null;
                break;

            case GateSite.TargetDoors:
                if (path != null) return null;
                if (!exit.toExit.CanSatisfyRequirements(gate)) return null;
                if (!targetExit.toExit.CanSatisfyRequirements(gate)) return null;
                if (!entrance.toExit.CapabilitesSufficient(connectorCapabilities, effect)) return null;
                break;
        }

        return new Shortcut
        {
            itemRoomExit = itemRoomExit,
            target = target,
            targetExit = targetExit,
            targetDoorIndex = targetDoorIndex,
            connectorIndex = connectorIndex,
            connectorInfo = info,
            connectorPosition = connector.gridPosition,
            connectorEntrance = entrance,
            connectorExit = exit,
            gateSite = site,
            connectorExitGated = connectorExitGated,
            connectorEffect = connectorEffect,
        };
    }

    /// <summary>
    /// Whether a water connector's lock site demands a jump the player cannot make underwater yet. The gate
    /// asks for DiveShell's resistance and water jump, but in the built room only the authored jump holds
    /// anyone back, so a site without one reads as a lock and stops nobody.
    /// </summary>
    private static bool WaterJumpLocks(GateSite site, ExitLimitations entrance, TraversalPath path,
        TraversalCapabilities connectorCapabilities)
    {
        var lockJump = site switch
        {
            GateSite.ConnectorDoors => entrance.toExit.requiredJumpHeight,
            GateSite.ConnectorPath => path?.limitations.requiredJumpHeight ?? 0,
            _ => 0,
        };

        return lockJump > connectorCapabilities.waterJumpHeight;
    }

    /// <summary>
    /// A required exit that never gets a door fails <see cref="RoomInfo.MatchesAbstract"/>, and a shortcut
    /// only ever wires two doors, so a connector's required exits have to be exactly those two (or fewer).
    /// </summary>
    internal static bool AllRequiredExitsWired(RoomInfo info, ExitLimitations entrance, ExitLimitations exit)
    {
        return info.requiredExits.All(r => r.MatchesPosAndDir(entrance) || r.MatchesPosAndDir(exit));
    }

    /// <summary>
    /// Whether a connector's traversal path actually locks the way the shortcut needs it to.
    ///
    /// Two things have to hold. The two doors must sit on opposite sides of the path, or the player walks
    /// between them without ever crossing it. And the trip <em>from the target</em> must be the one the
    /// ability is spent on: a one-way path is free going To -> From (see
    /// <see cref="RoomTraversalExtensions.CanCrossTraversalPath"/>), so a non-reciprocal path entered from
    /// the target's side on To would let the player walk straight through to the item room for nothing.
    /// The other direction costing nothing is fine - reaching that side at all means standing in the item
    /// room, which means holding the item.
    /// </summary>
    private static bool PathGateHolds(RoomAbstract connector, TraversalPath path, ExitLimitations entrance,
        ExitLimitations exit)
    {
        var entranceRegion = connector.TraversalRegionAt(entrance.localGridPosition);
        var exitRegion = connector.TraversalRegionAt(exit.localGridPosition);

        if (entranceRegion == exitRegion) return false;
        if (entranceRegion is TraversalRegion.Whole or TraversalRegion.Unassigned) return false;
        if (exitRegion is TraversalRegion.Whole or TraversalRegion.Unassigned) return false;

        return path.reciprocal || exitRegion == TraversalRegion.From;
    }

    /// <summary>
    /// A room worth reaching back to: one in the same environment and under the same environmental effect
    /// that the item room is not already joined to.
    ///
    /// "A lesser path" is decided by the callers rather than here, because it is a fact about the
    /// <em>door</em>: a traversal path splits a room into sides that open up at different times, so
    /// <see cref="RoomAbstract.GetExpectedCapabilitiesIndex"/> at the door is the honest reading and the
    /// room-level index is only the lower of the two. Rooms split that way are otherwise left eligible -
    /// 121 of the 696 rooms carry a path, and refusing them refuses most of the interesting neighbours.
    ///
    /// Most of the exclusions are <see cref="LayoutPlacementExtensions.SmartConnectRooms"/>'s, for the same
    /// reasons. The one added here is bosses, whose doors are authored around the fight and should not gain
    /// a back entrance. Teleporters, shops, shrines and save rooms are deliberately left eligible.
    /// </summary>
    /// <returns>null when the room qualifies, otherwise why it does not</returns>
    internal static ShortcutRejection? QualifiesAsTarget(RoomLayout layout, RoomAbstract itemRoom,
        RoomAbstract target)
    {
        if (target?.assignedRoomInfo == null || target == itemRoom) return ShortcutRejection.RoomRule;

        if (target.majorItem != MajorItem.None) return ShortcutRejection.RoomRule;
        if (target.assignedRoomInfo.boss != BossName.None) return ShortcutRejection.RoomRule;
        if (target.assignedRoomInfo.roomType is RoomType.MegaBeast or RoomType.TransitionRoom
            or RoomType.StartingRoom) return ShortcutRejection.RoomRule;
        if (target.assignedRoomInfo.environmentType != itemRoom.assignedRoomInfo.environmentType)
            return ShortcutRejection.RoomRule;
        if (target.environmentalEffect != itemRoom.environmentalEffect) return ShortcutRejection.RoomRule;

        return itemRoom.IsConnectedTo(layout.grid, target) ? ShortcutRejection.AlreadyConnected : null;
    }

    /// <summary>
    /// The soft lock guard, and it applies to exactly one door of a shortcut: the connector's, facing the
    /// target.
    ///
    /// RoomTraversalExtensions.CanPassBarrierBeyondDoor counts only GatedAbility requirements as something
    /// that stops a player entering through a door - jump height explicitly does not, because you can
    /// always drop in from outside. So a player who has not got the item can walk into a jump-gated
    /// connector from the target's side, find they cannot get through, and the only way out is turning back
    /// through the door they came in by. That is precisely what <see cref="ExitLimitations.unsafeEntry"/>
    /// denies.
    ///
    /// No other door needs it, and checking them all rejects good rooms. <c>BuriedCity1x2VeryHighLeft01</c>
    /// carries the flag on its gated Left door: reached from the target through one of its plain doors that
    /// is fine - you look at the jump and turn round - and reached from the item room it is fine too,
    /// because you are holding the item. Its mirror <c>BuriedCity1x2VeryHighRight01</c> is the same room
    /// and is unusable for the same pairing, purely because the flagged door faces the other way.
    /// </summary>
    private static bool SafeToEnterFromTarget(ExitLimitations connectorExit)
    {
        return !connectorExit.unsafeEntry;
    }

    /// <summary>
    /// Makes both sides of one doorway name the same damage type.
    ///
    /// A damage type is a coloured door: a single object standing in the doorway, which both rooms look at.
    /// So it cannot be a rocket door from one side and open from the other. Everything else in
    /// <see cref="TraversalRequirements"/> is per-side and is left alone - a jump height is what it costs to
    /// reach the door from inside its own room, which is legitimately different in each of them, and the
    /// gated abilities are authored as an obstacle just inside one room's doorway.
    ///
    /// <paramref name="authority"/> is the gated side where there is one, so the gate's colour wins, and
    /// otherwise the side rolled against the smaller capability set, whose colour the other side can always
    /// match. Never writes to the authority, which may be the shared lastGainedAffordance instance.
    /// </summary>
    internal static void MatchDoorColour(TraversalRequirements authority, TraversalRequirements partner)
    {
        if (partner == null || ReferenceEquals(authority, partner)) return;

        /*A colour the partner's door cannot show is left to fail CanSupportExitAbstract below, which
         * rejects the whole shortcut - the same answer, reached by the check that already exists.*/
        partner.requiredDamageType = authority.requiredDamageType;
    }

    /// <summary>
    /// The unused door in <paramref name="room"/> that faces back through <paramref name="cell"/>, or null
    /// when the room has none free there.
    /// </summary>
    internal static ExitLimitations ReciprocalExit(RoomLayout layout, RoomAbstract room, Int2D cell,
        Direction arrivingFrom, RoomAbstract permitted)
    {
        var local = room.GetLocalPosition(cell);
        var permittedRooms = permitted == null ? null : new List<RoomAbstract> { permitted };

        return room.GetUsableExits(layout.grid, permittedRooms, true,
                e => e.direction == arrivingFrom.Opposite() && e.localGridPosition == local)
            .FirstOrDefault();
    }

    /// <summary>
    /// <see cref="LayoutPlacementExtensions.TryPlaceRoomByEntrance"/> only asks whether the grid is free,
    /// so the environment's own bounds still have to be checked or the connector can spill outside them.
    /// </summary>
    internal static bool FitsEnvironment(RoomLayout layout, RoomAbstract room, EnvironmentType environment)
    {
        return room.GetPositionsInRoom().All(p => layout.ContainsPosition(p, environment));
    }

    /// <summary>
    /// Builds every door first and only commits once they all hold, so a shortcut that turns out not to fit
    /// leaves the layout untouched.
    ///
    /// The doors between the item room and the connector are ordinary whichever site the gate took: the
    /// player standing on the item can already walk in there, so claiming otherwise would be a gate that
    /// holds nothing, and it lets them see the lock before they have earned it.
    /// </summary>
    /// <returns>whether the shortcut was actually wired</returns>
    private static bool WireShortcut(RoomLayout layout, MicrosoftRandom random, RoomAbstract itemRoom,
        Shortcut shortcut, TraversalRequirements gate)
    {
        var effect = itemRoom.environmentalEffect;
        var entryCapabilities = layout.traversalCapabilities[itemRoom.expectedCapabilitiesIndex];

        if (shortcut.connectorInfo == null)
        {
            var itemRoomGate = new ExitAbstract(shortcut.itemRoomExit, itemRoom, gate, layout.password);
            var targetGate = new ExitAbstract(shortcut.targetExit, shortcut.target, gate, layout.password);

            if (!shortcut.itemRoomExit.CanSupportExitAbstract(itemRoomGate) ||
                !shortcut.targetExit.CanSupportExitAbstract(targetGate))
            {
                return false;
            }

            itemRoom.exits.Add(itemRoomGate);
            shortcut.target.exits.Add(targetGate);
            return true;
        }

        var connectorCapabilities = layout.traversalCapabilities[shortcut.connectorIndex];
        var connector = new RoomAbstract(shortcut.connectorInfo, shortcut.connectorPosition)
        {
            expectedCapabilitiesIndex = shortcut.connectorIndex,
            environmentalEffect = effect | shortcut.connectorEffect,
            useAltTileset = itemRoom.useAltTileset,
            altPalette = itemRoom.altPalette,
            parentPath = itemRoom.parentPath,
        };

        var outRequirements = LayoutExtensions.GetRandomSuitableRequirements(random, entryCapabilities,
            shortcut.itemRoomExit.toExit, effect);

        var backRequirements = shortcut.gateSite == GateSite.ConnectorDoors
            ? gate
            : LayoutExtensions.GetRandomSuitableRequirements(random, connectorCapabilities,
                shortcut.connectorEntrance.toExit, connector.environmentalEffect);

        var gateOnConnectorExit = shortcut.gateSite == GateSite.TargetDoors ||
                                  (shortcut.gateSite == GateSite.ConnectorDoors && shortcut.connectorExitGated);

        var onwardRequirements = gateOnConnectorExit
            ? gate
            : LayoutExtensions.GetRandomSuitableRequirements(random, connectorCapabilities,
                shortcut.connectorExit.toExit, connector.environmentalEffect);

        var targetRequirements = shortcut.gateSite == GateSite.TargetDoors
            ? gate
            : LayoutExtensions.GetRandomSuitableRequirements(random, connectorCapabilities,
                shortcut.targetExit.toExit, effect);

        if (outRequirements == null || backRequirements == null || onwardRequirements == null ||
            targetRequirements == null)
        {
            return false;
        }

        /*Both doorways reconciled before anything is built. The connector's side leads in each: it either
         * holds the gate, or was rolled against the connector's (never larger) capability set.*/
        MatchDoorColour(backRequirements, outRequirements);
        MatchDoorColour(onwardRequirements, targetRequirements);

        var toConnector = new ExitAbstract(shortcut.itemRoomExit, itemRoom, outRequirements, layout.password);
        var toItemRoom = new ExitAbstract(shortcut.connectorEntrance, connector, backRequirements,
            layout.password);
        var toTarget = new ExitAbstract(shortcut.connectorExit, connector, onwardRequirements, layout.password);
        var toConnectorFromTarget = new ExitAbstract(shortcut.targetExit, shortcut.target, targetRequirements,
            layout.password);

        if (!shortcut.itemRoomExit.CanSupportExitAbstract(toConnector) ||
            !shortcut.connectorEntrance.CanSupportExitAbstract(toItemRoom) ||
            !shortcut.connectorExit.CanSupportExitAbstract(toTarget) ||
            !shortcut.targetExit.CanSupportExitAbstract(toConnectorFromTarget))
        {
            return false;
        }

        if (shortcut.gateSite == GateSite.ConnectorPath)
        {
            connector.traversalPathRequirements.Add(gate);
        }

        layout.Add(connector, random.ZeroToMaxInt());

        itemRoom.exits.Add(toConnector);
        connector.exits.Add(toItemRoom);
        connector.exits.Add(toTarget);
        shortcut.target.exits.Add(toConnectorFromTarget);
        return true;
    }
}
