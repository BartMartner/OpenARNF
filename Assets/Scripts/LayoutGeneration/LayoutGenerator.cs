using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Object = UnityEngine.Object;

public class LayoutGenerator
{
    private MicrosoftRandom _random;

    /// <summary>Every room the current achievements allow, bucketed by environment. See <see cref="RoomCatalog"/>.</summary>
    public Dictionary<EnvironmentType, RoomLists> roomInfos = new();

    private MajorItemPools _itemPools;

    /// <summary>
    /// all available minor items
    /// </summary>
    private List<MinorItemType> _availableMinorItems = new();

    /// <summary>
    /// all items list in nonTraversalItems for which the player has the appropriate achievements and no segment includes in specificItems
    /// </summary>
    private List<MajorItemInfo> _availableNonTraversalItems = new();

    /// <summary>
    /// The number of attempts made by PopulateLayout last time it was called
    /// </summary>
    public int populateAttempts;

    /// <summary>
    /// How many shortcuts the last <see cref="LayoutItemRoomShortcutExtensions.AddItemRoomShortcuts"/> wired.
    /// </summary>
    public int itemRoomShortcutsAdded;

    /// <summary>
    /// One line per traversal item saying what happened, and when nothing happened, what was rejected and
    /// why.
    /// </summary>
    public readonly List<string> itemRoomShortcutReport = new();

    /// <summary>
    /// How many times a layout may be rebuilt before generation gives up on the seed entirely.
    /// </summary>
    private const int maxPopulateAttempts = 50;

    private bool _initialized;

    /// <summary>Receives what generation is doing as it runs; never null.</summary>
    public ILayoutObserver observer = NullLayoutObserver.instance;

    public void Initialize(IReadOnlyList<AchievementID> achievements)
    {
        Debug.Log("Initializing Layout Generator!");

        var loadedItemInfos = new List<MajorItemInfo>();
        loadedItemInfos.AddRange(Resources.LoadAll<MajorItemInfo>("MajorItemInfos/TraversalItems"));
        loadedItemInfos.AddRange(Resources.LoadAll<MajorItemInfo>("MajorItemInfos/OtherItems"));
        loadedItemInfos.AddRange(Resources.LoadAll<MajorItemInfo>("MajorItemInfos/ActivatedItems"));

        _itemPools = MajorItemPools.Sort(loadedItemInfos);
        roomInfos = RoomCatalog.Load(achievements);

        _initialized = true;
    }

    public RoomLayout GenerateStandardLayout(int seed, List<AchievementID> achievements = null)
    {
        var layout = new RoomLayout();
        PopulateLayout(seed, layout, achievements, glitchChance: 1).RunToCompletion();

        return layout;
    }

    public IEnumerable BossRush(int seed, RoomLayout layout, List<AchievementID> achievements)
    {
        layout.seed = seed;
        layout.gameMode = GameMode.BossRush;
        layout.password = SeedHelper.ParametersToKey(layout.gameMode, layout.seed, layout.itemOrder, achievements);

        if (!_initialized) { Initialize(achievements); }
        _random = new MicrosoftRandom(seed);

        foreach (var step in layout.PopulateBossRush(achievements, _random, roomInfos, l => LayoutFinishing.FinishLayout(l, _random)))
        {
            yield return step;
        }
    }

    public IEnumerable ClassicBossRush(int seed, RoomLayout layout, List<AchievementID> achievements)
    {
        if (!_initialized)
        {
            Initialize(achievements);
        }

        _random = new MicrosoftRandom(seed);
        layout.seed = seed;
        layout.gameMode = GameMode.ClassicBossRush;
        var baseAbilities = new TraversalCapabilities
            { damageTypes = DamageType.Generic, baseJumpHeight = Constants.startingMaxJumpHeight, jumps = 1 };

        var layoutCompletedSuccessfully = false;
        var bossRushAttempts = 0;

        while (!layoutCompletedSuccessfully)
        {
            if (++bossRushAttempts > maxPopulateAttempts)
            {
                throw new LayoutGenerationException(seed, bossRushAttempts - 1,
                    "a boss rush room could not be placed off the previous one");
            }

            layout.Initialize(RoomLayout.standardWidth, RoomLayout.standardHeight, 0, 0);
            layoutCompletedSuccessfully = true;

            var environments = new List<EnvironmentType> { EnvironmentType.Surface };
            if (achievements == null || achievements.Contains(AchievementID.ForestSlums))
            {
                environments.Add(EnvironmentType.ForestSlums);
            }

            environments.Add(EnvironmentType.Cave);
            if (achievements == null || achievements.Contains(AchievementID.CoolantSewers))
            {
                environments.Add(EnvironmentType.CoolantSewers);
            }

            environments.Add(EnvironmentType.Factory);
            if (achievements == null || achievements.Contains(AchievementID.CrystalMines))
            {
                environments.Add(EnvironmentType.CrystalMines);
            }

            environments.Add(EnvironmentType.BuriedCity);
            environments.Add(EnvironmentType.BeastGuts);

            layout.environmentLimits.Clear();
            foreach (var env in environments)
            {
                layout.environmentLimits.Add(env, new Rect(0, 0, layout.width, layout.height));
            }

            RoomAbstract lastRoom = null;

            var items = Enum.GetValues(typeof(MajorItem)).Cast<MajorItem>().ToList().FindAll(i =>
                i != MajorItem.None && ItemManager.items != null && ItemManager.items[i].bossRushPool);

            var factorySr = _random.value > 0.5f;
            var forestMouthMeat = _random.value > 0.5f;
            var coolantWallCreep = _random.value > 0.5f;
            var crystalAdder = _random.value > 0.5f;

            //3 bosses for each area
            foreach (var env in environments)
            {
                var bossRooms = new List<RoomInfo>(roomInfos[env].bossRoomInfos);
                var itemRooms = new List<RoomInfo>(roomInfos[env].majorItemRoomInfos);

                if ((env == EnvironmentType.Cave && factorySr) || (env == EnvironmentType.Factory && !factorySr))
                {
                    bossRooms.RemoveAll(r => r.boss == BossName.MouthMeatSenior);
                }

                if ((env == EnvironmentType.Surface && forestMouthMeat) ||
                    (env == EnvironmentType.ForestSlums && !forestMouthMeat))
                {
                    bossRooms.RemoveAll(r => r.boss == BossName.MouthMeat);
                }

                if ((env == EnvironmentType.Cave && coolantWallCreep) ||
                    (env == EnvironmentType.CoolantSewers && !coolantWallCreep))
                {
                    bossRooms.RemoveAll(r => r.boss == BossName.WallCreep);
                }

                if ((env == EnvironmentType.Factory && crystalAdder) ||
                    (env == EnvironmentType.CrystalMines && !crystalAdder))
                {
                    bossRooms.RemoveAll(r => r.boss == BossName.FleshAdder);
                }

                var bosses = bossRooms.Count;

                for (var i = 0; i < bosses; i++)
                {
                    var roomInfo = _random.Pick(itemRooms);
                    var item = _random.Pick(items);
                    var info = ItemManager.items[item];
                    items.RemoveAll(x => info.rendersUseless.Contains(x));
                    items.Remove(item);

                    if (layout.roomAbstracts.Count == 0)
                    {
                        var itemAbstract = new RoomAbstract(roomInfo, new Int2D(layout.width / 2, layout.height / 2))
                        {
                            isStartingRoom = true,
                            majorItem = item
                        };
                        layout.Add(itemAbstract, _random.ZeroToMaxInt());
                        lastRoom = itemAbstract;
                    }
                    else
                    {
                        var directions = Enum.GetValues(typeof(Direction)).Cast<Direction>().ToList();
                        RoomAbstract room = null;
                        while (room == null && directions.Count > 0)
                        {
                            var direction = _random.Pick(directions);
                            directions.Remove(direction);
                            room = layout.TryPlaceOffExistingRoom(_random, lastRoom, direction.ToVector2(),
                                new List<RoomInfo> { roomInfo }, baseAbilities, baseAbilities);
                        }

                        if (room == null)
                        {
                            layoutCompletedSuccessfully = false;
                            break;
                        }

                        room.majorItem = item;
                        lastRoom = room;
                        layout.Add(room, _random.ZeroToMaxInt());
                    }

                    yield return null;

                    //Boss Room
                    {
                        roomInfo = _random.Pick(bossRooms);
                        bossRooms.Remove(roomInfo);

                        var directions = Enum.GetValues(typeof(Direction)).Cast<Direction>().ToList();
                        RoomAbstract room = null;
                        while (room == null && directions.Count > 0)
                        {
                            var direction = _random.Pick(directions);
                            directions.Remove(direction);
                            room = layout.TryPlaceOffExistingRoom(_random, lastRoom, direction.ToVector2(),
                                new List<RoomInfo> { roomInfo }, baseAbilities, baseAbilities);
                        }

                        if (room == null)
                        {
                            layoutCompletedSuccessfully = false;
                            break;
                        }

                        lastRoom = room;
                        layout.Add(room, _random.ZeroToMaxInt());
                    }

                    yield return null;
                }

                if (!layoutCompletedSuccessfully) break;
            }
        }
    }

    public IEnumerable PopulateLayout(int seed, RoomLayout layout, List<AchievementID> achievements,
        List<MajorItem> itemOrder = null, HashSet<MajorItem> itemsCollected = null, LayoutPattern chosenPattern = null,
        float glitchChance = 0, bool swapEnvironments = true)
    {
        if (!_initialized)
        {
            Initialize(achievements);
        }

        achievements ??= Enum.GetValues(typeof(AchievementID)).Cast<AchievementID>().ToList();

        _random = new MicrosoftRandom(seed);
        layout.seed = seed;
        var glitchRoll = _random.value;
        layout.hasGlitchWorld = layout.gameMode == GameMode.Normal && glitchRoll < glitchChance;

        var layoutCompletedSuccessfully = false;
        populateAttempts = 0;

        _availableMinorItems = Enum.GetValues(typeof(MinorItemType)).Cast<MinorItemType>()
            .Where(i => i != MinorItemType.None).ToList();
        if (!achievements.Contains(AchievementID.GlitchModule))
        {
            _availableMinorItems.Remove(MinorItemType.GlitchModule);
        }

        if (!achievements.Contains(AchievementID.GlitchScrap))
        {
            _availableMinorItems.Remove(MinorItemType.GlitchScrap);
        }

        var patternPassedIn = chosenPattern != null;

        var failureReason = "none recorded";

        void FailAttempt(string reason)
        {
            layoutCompletedSuccessfully = false;
            failureReason = reason;
        }

        while (!layoutCompletedSuccessfully)
        {
            populateAttempts++;

            if (populateAttempts > maxPopulateAttempts)
            {
                throw new LayoutGenerationException(seed, populateAttempts - 1, failureReason);
            }

            if (populateAttempts % 10 == 0)
            {
                Debug.LogError("OH SHIT!");
                Debug.LogError($"Attempted to build layout with seed ({seed}) 10+ times. Incrementing Seed!");
                Debug.LogError("OH SHIT!");
                seed++;
                yield return null;
            }

            if (!patternPassedIn)
            {
                var patterns = Resources.LoadAll<LayoutPattern>("LayoutPatterns/")
                    .Where(p => p.allowedGameModes.HasFlag(layout.gameMode)).ToList();
                chosenPattern = patterns[_random.Range(0, patterns.Count)];
                observer.OnPhase("Chosen Pattern: " + chosenPattern.name);
            }

            //Copy pattern for use
            var pattern = Object.Instantiate(chosenPattern);
            if (!patternPassedIn)
            {
                chosenPattern = null;
            }

            layout.Initialize(pattern);

            if (swapEnvironments)
            {
                if (achievements.Contains(AchievementID.ForestSlums) && _random.value > 0.5f)
                {
                    pattern.SwapEnvironment(EnvironmentType.Surface, EnvironmentType.ForestSlums);
                }

                if (achievements.Contains(AchievementID.CoolantSewers) && _random.value > 0.5f)
                {
                    pattern.SwapEnvironment(EnvironmentType.Cave, EnvironmentType.CoolantSewers);
                }

                if (achievements.Contains(AchievementID.CrystalMines) && _random.value > 0.5f)
                {
                    pattern.SwapEnvironment(EnvironmentType.Factory, EnvironmentType.CrystalMines);
                }
            }

            layout.SetEnvironmentOrder(pattern.segments);

            if (layout.itemOrder == null ||
                layout.itemOrder.Count !=
                pattern.traversalItemCount) //the pattern has changed, generate a new item order
            {
                layout.itemOrder = itemOrder != null && itemOrder.Count == pattern.traversalItemCount
                    ? itemOrder
                    : LayoutExtensions.GenerateItemOrder(seed, pattern, achievements, _itemPools.traversalItems);
                layout.traversalCapabilities =
                    LayoutExtensions.GetTraversalCapabilities(layout.itemOrder, _itemPools.traversalItems);
                layout.password =
                    SeedHelper.ParametersToKey(layout.gameMode, layout.seed, layout.itemOrder, achievements);
            }

            pattern.Initialize(layout, _random, achievements.Contains(AchievementID.RevenantStation));
            layout.patternID = pattern.id;

            _availableNonTraversalItems = _itemPools.nonTraversalItems.FindAll(i =>
                i.requiredAchievement == AchievementID.None || achievements.Contains(i.requiredAchievement));
            var availableStartingItems = _availableNonTraversalItems.FindAll(i =>
                i.startingItemPool && (itemsCollected == null || itemsCollected.Contains(i.type)));

            //Remove items that have been assigned to certain segments by the layout pattern for the availableNonTraversalItems pool
            foreach (var seg in layout.pattern.segments)
            {
                if (seg.specificItems != null)
                {
                    _availableNonTraversalItems.RemoveAll(i => seg.specificItems.Contains(i.type));
                }
            }

            if (layout.gameMode != GameMode.MegaMap)
            {
                var startingItemsRandom = new MicrosoftRandom(seed - populateAttempts);

                var startingItemChance = achievements.Contains(AchievementID.TheQuickening) ? 0.7f : 0.4f;
                var startingMinorItem = achievements.Contains(AchievementID.ThoroughBot) &&
                                        startingItemsRandom.value < startingItemChance;
                var startingActivatedItem = achievements.Contains(AchievementID.FastBot) &&
                                            startingItemsRandom.value < startingItemChance;
                var startingPassiveItem = achievements.Contains(AchievementID.FightBot) &&
                                          startingItemsRandom.value < startingItemChance;
                var startingFollower = achievements.Contains(AchievementID.OrbBot) &&
                                       startingItemsRandom.value < startingItemChance;
                var startingWeapon = achievements.Contains(AchievementID.GunBot) &&
                                     startingItemsRandom.value < startingItemChance;

                if (startingMinorItem)
                {
                    layout.startingMinorItem =
                        _availableMinorItems[startingItemsRandom.Range(0, _availableMinorItems.Count)];
                }

                if (startingActivatedItem)
                {
                    var possibleItems = availableStartingItems.FindAll(i =>
                        !layout.allNonTraversalItemsAdded.Contains(i.type) && i.isActivatedItem);
                    if (possibleItems.Count > 0)
                    {
                        var item = possibleItems[startingItemsRandom.Range(0, possibleItems.Count)].type;
                        layout.startingActivatedItem = item;
                        layout.allNonTraversalItemsAdded.Add(item);
                    }
                }

                if (startingPassiveItem)
                {
                    var possibleItems = availableStartingItems.FindAll(i =>
                        !layout.allNonTraversalItemsAdded.Contains(i.type) && !i.isEnergyWeapon &&
                        !i.isActivatedItem && !i.follower);
                    if (possibleItems.Count > 0)
                    {
                        var item = possibleItems[startingItemsRandom.Range(0, possibleItems.Count)].type;
                        layout.startingPassiveItem = item;
                        layout.allNonTraversalItemsAdded.Add(item);
                        //Debug.Log("Starting Passive Item: " + item.ToString());
                    }
                }

                if (startingFollower)
                {
                    var possibleItems = availableStartingItems.FindAll(i =>
                        !layout.allNonTraversalItemsAdded.Contains(i.type) && i.follower);
                    if (possibleItems.Count > 0)
                    {
                        var item = possibleItems[startingItemsRandom.Range(0, possibleItems.Count)].type;
                        layout.startingFollower = item;
                        layout.allNonTraversalItemsAdded.Add(item);
                        //Debug.Log("Starting Follower Item: " + item.ToString());
                    }
                }

                if (startingWeapon)
                {
                    var possibleItems = availableStartingItems.FindAll(i =>
                        !layout.allNonTraversalItemsAdded.Contains(i.type) && i.isEnergyWeapon);
                    if (possibleItems.Count > 0)
                    {
                        var item = possibleItems[startingItemsRandom.Range(0, possibleItems.Count)].type;
                        layout.startingWeapon = item;
                        layout.allNonTraversalItemsAdded.Add(item);
                        //Debug.Log("Starting Weapon Item: " + item.ToString());
                    }
                }
            }

            var startingAbilities = layout.traversalCapabilities[0];

            yield return null;

            #region Add Layout Segments

            var segmentAddedSuccsessfully = false;
            LayoutGenerationSegment lastSegment = null;

            foreach (var segment in pattern.segments)
            {
                LayoutSegmentGeneration.SetupLayoutGenerationSegment(_random, roomInfos, layout.password, segment,
                    lastSegment, startingAbilities);

                foreach (var step in LayoutSegmentGeneration.CreateLayoutGenerationSegment(layout, _random, roomInfos,
                             observer, _availableNonTraversalItems, segment, _itemPools.traversalItems))
                {
                    segmentAddedSuccsessfully = step;
                    yield return null;
                    if (!segmentAddedSuccsessfully) break;
                }

                lastSegment = segment;
                if (!segmentAddedSuccsessfully) break;
            }

            if (!segmentAddedSuccsessfully)
            {
                layout.LogError("Layout could not be completed because segment (" + lastSegment.environmentType +
                                ") could not be added. Making another attempt.");
                FailAttempt("segment " + lastSegment.environmentType + " could not be added");
                continue;
            }

            #endregion

            #region FinalBoss

            IEnumerable<bool> bossRoutine = null;
            if (layout.pattern.hasMegaBeast)
            {
                bossRoutine = LayoutFinalBoss.AddMegaBeast(layout, _random, roomInfos, observer,
                    layout.pattern.finalBossZone);
            }
            else if (layout.pattern.hasBeastRemnants)
            {
                bossRoutine = LayoutFinalBoss.AddBeastRemnants(layout, _random, roomInfos, observer);
            }

            if (bossRoutine != null)
            {
                var mbSuccess = true;
                foreach (var step in bossRoutine)
                {
                    if (!step)
                    {
                        mbSuccess = false;
                        break;
                    }

                    yield return null;
                }

                if (!mbSuccess)
                {
                    Debug.LogError(
                        "Layout could not be completed because Mega Beast room could not be added. Making another attempt.");
                    FailAttempt("the Mega Beast room could not be added");
                    continue;
                }
            }

            #endregion

            var success = true;
            foreach (var connection in pattern.segmentsToConnect)
            {
                foreach (var step in LayoutSegmentGeneration.ConnectSegments(layout, _random, roomInfos, observer,
                             connection))
                {
                    if (!step)
                    {
                        success = false;
                        break;
                    }

                    yield return null;
                }

                yield return null;
                if (!success) break;
            }

            if (!success)
            {
                Debug.LogError(
                    "Layout could not be completed because environments could not be connected. Making another attempt.");
                FailAttempt("environments could not be connected");
                continue;
            }

            foreach (var _ in LayoutSpecialRooms.AddTeleporters(layout, _random, roomInfos, observer))
            {
                yield return null;
            }

            foreach (var _ in LayoutSpecialRooms.AddBonusItems(layout, _random, roomInfos, observer,
                         _availableNonTraversalItems))
            {
                yield return null;
            }

            foreach (var _ in LayoutSpecialRooms.AddShops(layout, _random, roomInfos, observer, _itemPools,
                         achievements))
            {
                yield return null;
            }

            foreach (var _ in LayoutSpecialRooms.AddShrines(layout, _random, roomInfos, observer))
            {
                yield return null;
            }

            foreach (var _ in LayoutSpecialRooms.AddMinorItems(layout, _random, roomInfos, observer,
                         _availableMinorItems))
            {
                yield return null;
            }

            //Double-Check Items and Assign Door IDs

            #region Final Checks

            layoutCompletedSuccessfully = true;

            if (layout.allNonTraversalItemsAdded.Distinct().Count() != layout.allNonTraversalItemsAdded.Count)
            {
                FailAttempt("duplicate non-traversal items");
                Debug.LogError("!Duplicate Non-traversal Items!");
            }

            observer.OnPhase("Double Checking Achievements and Items");

            foreach (var item in layout.allNonTraversalItemsAdded)
            {
                var achievement = ItemManager.items[item].requiredAchievement;
                if (achievement != AchievementID.None && !achievements.Contains(achievement))
                {
                    Debug.LogError("Item added to layout without the necessary achievement: " + achievement);
                    FailAttempt("an item was added without its achievement");
                    break;
                }
            }

            layout.roomAbstracts.ForEach(a => layout.SmartConnectRooms(_random, a));

            LayoutFinishing.ReplaceRooms(layout, _random, roomInfos);

            itemRoomShortcutsAdded = layout.AddItemRoomShortcuts(_random, roomInfos, itemRoomShortcutReport);
            layout.AddItemRoomPassThroughs(_random, roomInfos);

            observer.OnPhase("PostProcessing Rooms");

            if (layoutCompletedSuccessfully && !LayoutFinishing.FinishLayout(layout, _random))
            {
                FailAttempt("FinishLayout rejected the finished layout");
            }

            #endregion

            if (layoutCompletedSuccessfully)
            {
                Debug.Log("Layout completed successfully after " + populateAttempts + " attempts!");
            }
            else
            {
                observer.OnAttemptFailed(failureReason, populateAttempts);
            }
        }
    }
}
