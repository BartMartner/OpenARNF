using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Boss Rush layout generation: a hub of branch rooms per environment, each ringed by that environment's
/// boss rooms, with no item order, shops or minor items. Driven by <see cref="LayoutGenerator.BossRush"/>,
/// which owns the random stream and the catalogue this reads.
/// </summary>
public static class LayoutBossRushExtensions
{
    /// <summary>The rooms a Boss Rush run can start in, for the given environment.</summary>
    private static List<RoomInfo> BossRushStartRooms(Dictionary<EnvironmentType, RoomLists> roomInfos,
        EnvironmentType environment) =>
        roomInfos[environment].otherSpecialRoomsInfos
            .Where(r => r.sceneName.Contains("BossRushStart")).ToList();

    /// <summary>
    /// The first environment in <paramref name="candidates"/> that owns a BossRushStart room, or null if
    /// none do. In practice that is the surface tier - Surface, or ForestSlums when it was swapped in.
    /// </summary>
    private static EnvironmentType? FindBossRushStartEnvironment(
        Dictionary<EnvironmentType, RoomLists> roomInfos, List<EnvironmentType> candidates)
    {
        foreach (var environment in candidates)
        {
            if (BossRushStartRooms(roomInfos, environment).Count > 0)
            {
                return environment;
            }
        }

        return null;
    }

    /// <param name="finishLayout">The generator's own final pass over a layout.</param>
    public static IEnumerable PopulateBossRush(this RoomLayout layout, List<AchievementID> achievements,
        MicrosoftRandom random, Dictionary<EnvironmentType, RoomLists> roomInfos,
        Func<RoomLayout, bool> finishLayout)
    {
        var baseAbilities = new TraversalCapabilities() { damageTypes = DamageType.Generic, baseJumpHeight = Constants.startingMaxJumpHeight, jumps = 1 };

        var layoutCompletedSuccessfully = false;

        while (!layoutCompletedSuccessfully)
        {
            layout.Initialize(RoomLayout.standardWidth, RoomLayout.standardHeight, 0, 0);
            layout.environmentLimits.Clear();
            layout.traversalCapabilities = new List<TraversalCapabilities>() { baseAbilities };

            layoutCompletedSuccessfully = true;

            #region Environments
            var environments = new List<EnvironmentType>() { EnvironmentType.Surface };
            if (achievements == null || achievements.Contains(AchievementID.ForestSlums))
            {
                environments.Add(EnvironmentType.ForestSlums);
                if (random.value > 0.5f) { environments.SwapEnvironments(EnvironmentType.Surface, EnvironmentType.ForestSlums); }
            }

            environments.Add(EnvironmentType.Cave);
            if (achievements == null || achievements.Contains(AchievementID.CoolantSewers))
            {
                environments.Add(EnvironmentType.CoolantSewers);
                if (random.value > 0.5f) { environments.SwapEnvironments(EnvironmentType.Cave, EnvironmentType.CoolantSewers); }
            }

            environments.Add(EnvironmentType.Factory);
            if (achievements == null || achievements.Contains(AchievementID.CrystalMines))
            {
                environments.Add(EnvironmentType.CrystalMines);
                if (random.value > 0.5f) { environments.SwapEnvironments(EnvironmentType.Factory, EnvironmentType.CrystalMines); }
            }

            environments.Add(EnvironmentType.BuriedCity);
            #endregion

            //var items = Enum.GetValues(typeof(MajorItem)).Cast<MajorItem>().ToList().FindAll((i) => i != MajorItem.None && (ItemManager.items != null && ItemManager.items[i].bossRushPool));
            var availableBosses = LayoutExtensions.GetBossList(achievements);

            /* GlitchBoss never belongs in a Boss Rush. Today that already holds three ways over - GetBossList
             * strips it from the null case, no achievement maps to it, and the Glitch environment is not in
             * the environments list - but none of those state the rule, and each could quietly stop being
             * true. Assert it here so the guarantee survives a new achievement or a relocated boss room. */
            availableBosses.Remove(BossName.GlitchBoss);

            #region Determine Bosses Per Region
            if (availableBosses.Count < 12) { throw new Exception("Only " + availableBosses.Count + " Bosses. Not enough bosses for Boss Rush!"); }

            //reusable
            List<RoomInfo> infos;
            EnvironmentType env;
            var bossRoomInfos = new Dictionary<EnvironmentType, List<RoomInfo>>();

            //possible Room Infos
            var environmentCopy = new List<EnvironmentType>(environments);
            var min = Mathf.Min(availableBosses.Count, 18);

            var totalRoomInfos = bossRoomInfos.Values.Sum(s => s.Count);
            while (totalRoomInfos < min)
            {
                env = totalRoomInfos == 0 ? EnvironmentType.BuriedCity : random.Pick(environmentCopy);
                infos = new List<RoomInfo>(roomInfos[env].bossRoomInfos);
                infos.RemoveAll((r) => !availableBosses.Contains(r.boss));
                if (infos.Count > 0)
                {
                    bossRoomInfos[env] = infos;
                    totalRoomInfos = bossRoomInfos.Values.Sum(s => s.Count);
                    environmentCopy.Remove(env);
                }
            }

            /* Only the surface tier (Surface, or ForestSlums when it was swapped in above) owns a
             * BossRushStart room, and the swap logic keeps whichever was rolled at index 0. The RemoveAll
             * below drops every environment that wasn't chosen for boss rooms, which can include that one -
             * so capture the start environment before it can disappear. Prefer an environment that survives
             * the filter, which is what environments[0] resolved to whenever this worked; only fall back to
             * the pre-filter choice when neither surface-tier environment was picked for bosses. */
            var startEnvironment = FindBossRushStartEnvironment(roomInfos, environments);

            environments.RemoveAll(e => environmentCopy.Contains(e));

            if (environments.Count > 0)
            {
                var survivingStart = FindBossRushStartEnvironment(roomInfos, environments);
                if (survivingStart.HasValue)
                {
                    startEnvironment = survivingStart;
                }

                /* The surface tier drew no boss rooms, so environments[0] is a later tier and the run's boss
                 * rooms skip the surface tier entirely. */
                if (BossRushStartRooms(roomInfos, environments[0]).Count == 0)
                {
                    layout.LogWarning($"Boss Rush: no boss rooms were drawn for the surface tier, so the start " + $"room comes from {startEnvironment} while the first boss environment is " + $"{environments[0]}. Password: ");
                }
            }

            if (!startEnvironment.HasValue)
            {
                throw new Exception(
                    "Boss Rush found no environment with a BossRushStart room. Checked: " +
                    string.Join(", ", environmentCopy.Concat(environments).Distinct()));
            }

            //Mouth Meat in Cave or Factory?
            if (bossRoomInfos.ContainsKey(EnvironmentType.Factory) && bossRoomInfos.ContainsKey(EnvironmentType.Cave) &&
                bossRoomInfos[EnvironmentType.Factory].Any(r => r.boss == BossName.MouthMeatSenior) &&
                bossRoomInfos[EnvironmentType.Cave].Any(r => r.boss == BossName.MouthMeatSenior))
            {
                var fCount = bossRoomInfos[EnvironmentType.Factory].Count;
                var cCount = bossRoomInfos[EnvironmentType.Cave].Count;
                if (fCount > cCount || (fCount == cCount && random.value > 0.5f))
                {
                    bossRoomInfos[EnvironmentType.Factory].RemoveAll(r => r.boss == BossName.MouthMeatSenior);
                }
                else
                {
                    bossRoomInfos[EnvironmentType.Cave].RemoveAll(r => r.boss == BossName.MouthMeatSenior);
                }
            }

            //Flesh Adder in Factory or Mines?
            if (bossRoomInfos.ContainsKey(EnvironmentType.CrystalMines) && bossRoomInfos.ContainsKey(EnvironmentType.Factory)) //Flesh Adder had to be defeated for Crystal Mines to Be Unlocked
            {
                var fCount = bossRoomInfos[EnvironmentType.Factory].Count;
                var cCount = bossRoomInfos[EnvironmentType.CrystalMines].Count;
                if (fCount > cCount || (fCount == cCount && random.value > 0.5f))
                {
                    bossRoomInfos[EnvironmentType.Factory].RemoveAll(r => r.boss == BossName.FleshAdder);
                }
                else
                {
                    bossRoomInfos[EnvironmentType.CrystalMines].RemoveAll(r => r.boss == BossName.FleshAdder);
                }
            }

            //Wall Creep in Caves or Sewers?
            if (bossRoomInfos.ContainsKey(EnvironmentType.CoolantSewers) && bossRoomInfos.ContainsKey(EnvironmentType.Cave)) //WallCreep had to be defeated for CoolantSewers to Be Unlocked
            {
                var cCount = bossRoomInfos[EnvironmentType.Cave].Count;
                var sCount = bossRoomInfos[EnvironmentType.CoolantSewers].Count;
                if (cCount > sCount || (cCount == sCount && random.value > 0.5f))
                {
                    bossRoomInfos[EnvironmentType.Cave].RemoveAll(r => r.boss == BossName.WallCreep);
                }
                else
                {
                    bossRoomInfos[EnvironmentType.CoolantSewers].RemoveAll(r => r.boss == BossName.WallCreep);
                }
            }

            //Mouth Meat in Surface or Forest?
            if (bossRoomInfos.ContainsKey(EnvironmentType.ForestSlums) && bossRoomInfos.ContainsKey(EnvironmentType.Surface)) //MouthMeat had to be defeated for ForestSlums to Be Unlocked
            {
                var sCount = bossRoomInfos[EnvironmentType.Surface].Count;
                var fCount = bossRoomInfos[EnvironmentType.ForestSlums].Count;
                if (sCount > fCount || (sCount == fCount && random.value > 0.5f))
                {
                    bossRoomInfos[EnvironmentType.Surface].RemoveAll(r => r.boss == BossName.MouthMeat);
                }
                else
                {
                    bossRoomInfos[EnvironmentType.ForestSlums].RemoveAll(r => r.boss == BossName.MouthMeat);
                }
            }

            //only want 12 of these rooms
            totalRoomInfos = bossRoomInfos.Values.Sum(s => s.Count);
            while (totalRoomInfos > 12) //start removing possible rooms from the most populous environments
            {
                var mostRooms = 0;
                var crowdedEnv = EnvironmentType.Surface;
                foreach (var kvp in bossRoomInfos)
                {
                    var count = kvp.Value.Count;
                    if (count > mostRooms)
                    {
                        mostRooms = count;
                        crowdedEnv = kvp.Key;
                    }
                }

                var pick = random.Pick(bossRoomInfos[crowdedEnv]);
                bossRoomInfos[crowdedEnv].Remove(pick);
                totalRoomInfos--;
            }
            #endregion

            environments.ForEach(e => layout.environmentLimits.Add(e, new Rect(0, 0, layout.width, layout.height)));
            layout.environmentOrder = layout.environmentLimits.Keys.ToArray();

            RoomAbstract lastRoom = null;

            var allDirections = Enum.GetValues(typeof(Direction)).Cast<Direction>().ToList();

            #region Place Starting Room
            infos = BossRushStartRooms(roomInfos, startEnvironment.Value);
            lastRoom = new RoomAbstract(random.Pick(infos), new Int2D(layout.width / 2, layout.height - layout.height / 3));
            lastRoom.isStartingRoom = true;
            lastRoom.shopOfferings = new List<MajorItem>();
            foreach (var kvp in ItemManager.items)
            {
                var item = kvp.Value;
                if (!item.bossRushPool) continue;
                if (item.orbSmithPool || item.artificerPool || item.gunSmithPool || item.isTraversalItem)
                {
                    lastRoom.shopOfferings.Add(item.type);
                }
            }
            lastRoom.shopOfferings.Shuffle(random);
            layout.Add(lastRoom, random.ZeroToMaxInt());
            #endregion
            
            var shrines = Enum.GetValues(typeof(ShrineType)).Cast<ShrineType>().ToList();
            shrines.Remove(ShrineType.None);

            //3 bosses for each area alternate shrines and teleporters
            var spec = 0;
            for (var e = 0; e < environments.Count; e++)
            {
                env = environments[e];
                infos = bossRoomInfos[env];

                Direction direction;

                #region Place Main Branch
                var minExits = 8;
                var minArea = infos.Count > 2 ? 5 : 4;
                var branchRooms = roomInfos[env].generalRoomInfos.Where((r) => r.size.x * r.size.y >= minArea && r.possibleExits.Count >= minExits && r.SuitableBranchingRoom(baseAbilities)).ToList();
                var directions = new List<Direction> { Direction.Down };
                if (random.value > 0.5f)
                {
                    directions.Add(Direction.Left);
                    directions.Add(Direction.Right);
                }
                else
                {
                    directions.Add(Direction.Left);
                    directions.Add(Direction.Right);
                }
                directions.Add(Direction.Up);

                RoomAbstract branchRoom = null;
                while(branchRoom == null && directions.Count > 0)
                {
                    direction = directions.First();
                    directions.Remove(direction);
                    branchRoom = layout.TryPlaceOffExistingRoom(random, lastRoom, Direction.Down.ToVector2(), branchRooms, baseAbilities, baseAbilities);
                }

                if (branchRoom == null)
                {
                    Debug.LogWarning("Boss Rush couldn't place Branch Room!");
                    layoutCompletedSuccessfully = false;
                    break;
                }

                layout.Add(branchRoom, random.ZeroToMaxInt());
                lastRoom = branchRoom;
                #endregion

                RoomAbstract room = null;
                yield return null;

                #region Final Boss
                if (env == EnvironmentType.BuriedCity)
                {
                    var finalInfos = roomInfos[env].otherSpecialRoomsInfos.Where(r => r.sceneName.Contains("BeastRemnant")).ToList();
                    directions = new List<Direction> { Direction.Up, Direction.Left, Direction.Right };
                    directions.Shuffle(random);
                    room = null;

                    while (room == null && directions.Count > 0)
                    {
                        direction = directions.First();
                        directions.Remove(direction);
                        room = layout.TryPlaceOffExistingRoom(random, branchRoom, direction.ToVector2(), finalInfos, baseAbilities, baseAbilities);
                    }

                    if (room == null)
                    {
                        Debug.LogWarning("Boss Rush couldn't place Final Boss Room!");
                        layoutCompletedSuccessfully = false;
                        break;
                    }

                    layout.Add(room, random.ZeroToMaxInt());
                    yield return null;
                }

                if (!layoutCompletedSuccessfully) { break; }
                #endregion

                #region Place Boss Rooms
                foreach (var roomInfo in infos)
                {
                    directions = new List<Direction> { Direction.Up, Direction.Left, Direction.Right };
                    directions.Shuffle(random);
                    directions.Add(Direction.Down);
                    room = null;

                    while (room == null && directions.Count > 0)
                    {
                        direction = directions.First();
                        directions.Remove(direction);
                        room = layout.TryPlaceOffExistingRoom(random, branchRoom, direction.ToVector2(), new List<RoomInfo> { roomInfo }, baseAbilities, baseAbilities);
                    }

                    if (room == null)
                    {
                        Debug.LogWarning("Boss Rush couldn't place Boss Room!");
                        layoutCompletedSuccessfully = false;
                        break;
                    }

                    layout.bossesAdded.Add(roomInfo.boss);
                    layout.Add(room, random.ZeroToMaxInt());

                    yield return null;
                }

                if(!layoutCompletedSuccessfully) { break; }
                #endregion

                #region Shrine or Teleporter
                if (spec % 2 == 1)
                {
                    infos = roomInfos[env].teleporterRoomInfos;
                }
                else
                {
                    infos = roomInfos[env].shrineRoomsInfos.Where(r => shrines.Contains(r.shrineType)).ToList();
                }

                //TODO: make special rooms branch off of Wall Creep and Blightbark if they exist

                directions = new List<Direction> { Direction.Up, Direction.Left, Direction.Right };
                directions.Shuffle(random);
                directions.Add(Direction.Down);
                room = null;

                while (room == null && directions.Count > 0)
                {
                    direction = directions.First();
                    directions.Remove(direction);
                    room = layout.TryPlaceOffExistingRoom(random, lastRoom, direction.ToVector2(), infos, baseAbilities, baseAbilities);
                }

                if(room == null)
                {
                    Debug.LogWarning("Boss Rush couldn't place Special Room!");
                    layoutCompletedSuccessfully = false;
                    break;
                }

                layout.Add(room, random.ZeroToMaxInt());
                if (room.assignedRoomInfo.roomType == RoomType.Shrine) { shrines.Remove(room.assignedRoomInfo.shrineType); }

                spec++;
                #endregion

                if (!layoutCompletedSuccessfully) break;

                layoutCompletedSuccessfully = finishLayout(layout);
            }
        }
    }

}

