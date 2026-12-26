using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Generates a batch of layouts and writes what the catalogue actually produced: how often each room shows
/// up, how many repeat inside a single run, which abilities the chosen rooms lean on, and how the items,
/// bosses and patterns spread out. The companion to <see cref="MissingRoomReport"/> - that one ranks what
/// the catalogue could not supply, this one describes what it did.
///
/// Seeds are drawn at random, so two runs of the same size will not match. That is deliberate: the numbers
/// here are averages over a sweep, not a fingerprint to diff.
///
/// Achievements are left null, which unlocks everything - the widest room pool, and what the LayoutDebug
/// scene was configured to sweep with.
///
/// In the editor:  MegaBeast > Layout Generation > Test Room Counts
/// </summary>
public static class RoomCountReport
{
    [MenuItem("MegaBeast/Layout Generation/Test Room Counts (100 layouts)")]
    public static void Run100() => Run(100);

    /// <summary>The sweep worth trusting for anything rare; ten times the work of <see cref="Run100"/>.</summary>
    [MenuItem("MegaBeast/Layout Generation/Test Room Counts (1000 layouts)")]
    public static void Run1000() => Run(1000);

    /// <summary>
    /// How many runs repeat a room, by environment, where the percentages elsewhere in the report are of rooms.
    /// A run counts towards an environment only if it has a room there.
    /// </summary>
    private sealed class RepeatRuns
    {
        private sealed class Tally
        {
            public int runs, any, general, anyRepeats, generalRepeats;
            public bool seen;
            public int runAny, runGeneral;

            public void Add(bool repeat, bool isGeneral)
            {
                seen = true;
                if (!repeat) return;
                runAny++;
                if (isGeneral) { runGeneral++; }
            }

            public void EndRun()
            {
                if (seen) { runs++; }
                if (runAny > 0) { any++; }
                if (runGeneral > 0) { general++; }
                anyRepeats += runAny;
                generalRepeats += runGeneral;
                seen = false;
                runAny = runGeneral = 0;
            }

            public string Row(string label) =>
                $"  {label,-14}{runs,6}{Percent(any),11}{Average(anyRepeats, any),10}" +
                $"{Percent(general),14}{Average(generalRepeats, general),10}";

            private string Percent(int count) => runs == 0 ? "-" : $"{count * 100f / runs:0.0}%";
            private static string Average(int repeats, int count) => count == 0 ? "-" : $"{repeats / (float)count:0.0}";
        }

        private readonly Dictionary<EnvironmentType, Tally> environments = new Dictionary<EnvironmentType, Tally>();
        private readonly Tally whole = new Tally();

        public void Add(EnvironmentType environment, bool repeat, bool isGeneral)
        {
            if (!environments.TryGetValue(environment, out var tally))
            {
                environments[environment] = tally = new Tally();
            }

            tally.Add(repeat, isGeneral);
            whole.Add(repeat, isGeneral);
        }

        public void EndRun()
        {
            foreach (var tally in environments.Values) { tally.EndRun(); }
            whole.EndRun();
        }

        public void Write(StringBuilder builder)
        {
            builder.AppendLine("=====Runs that repeat a room=====");
            builder.AppendLine("  \"each\" is the average number of repeats in the runs that have any. General rooms have no type.");
            builder.AppendLine($"  {"environment",-14}{"runs",6}{"any room",11}{"each",10}{"general room",14}{"each",10}");
            foreach (var kvp in environments.OrderBy(kvp => kvp.Key)) { builder.AppendLine(kvp.Value.Row(kvp.Key.ToString())); }
            builder.AppendLine(whole.Row("whole run"));
        }
    }

    public static void Run(int tests, bool clearLog = true, List<AchievementID> achievementIds = null)
    {
        Debug.ClearDeveloperConsole();

        var roomCounts = new Dictionary<EnvironmentType, Dictionary<string, int>>();
        var envCounts = new Dictionary<EnvironmentType, int>();
        var generalEnvCounts = new Dictionary<EnvironmentType, int>();
        var sizeCounts = new Dictionary<string, int>();
        var generalSizeCounts = new Dictionary<string, int>();
        var patternCounts = new Dictionary<string, int>();
        //Dictionary<string, int> generalAllExitCounts = new Dictionary<string, int>();
        var genRoomInfoEnvSizeCounts = new Dictionary<EnvironmentType, Dictionary<string, int>>();
        var genRoomInfoSizeCounts = new Dictionary<EnvironmentType, Dictionary<string, int>>();
        var genRoomInfoCounts = new Dictionary<EnvironmentType, int>();
        var supportAbility = new Dictionary<EnvironmentType, Dictionary<string, int>>();
        var useAbility = new Dictionary<EnvironmentType, Dictionary<string, int>>();
        var itemCount = new Dictionary<MajorItem, int>();
        var bossCounts = new Dictionary<BossName, int>();

        var doublesCount = 0;
        var envDoublesCounts = new Dictionary<EnvironmentType, int>();
        var allExitCount = 0;
        var envAllExitCounts = new Dictionary<EnvironmentType, int>();
        var generalDoublesCount = 0;
        var generalEnvDoubleCounts = new Dictionary<EnvironmentType, int>();
        var generalEnvDoublesBySize = new Dictionary<EnvironmentType, Dictionary<string, int>>();
        var doublesUseAbility = new Dictionary<EnvironmentType, Dictionary<string, int>>();
        var doublesByName = new Dictionary<EnvironmentType, Dictionary<string, int>>();
        var generalAllExitCount = 0;
        var generalEnvAllExitCounts = new Dictionary<EnvironmentType, int>();

        var repeatRuns = new RepeatRuns();

        float totalAttempts = 0;

        const string jump = "Jump";
        const string fly = "Fly";
        const string smallGap = "Small Gap";
        const string pierceTerrain = "Pierce Terrain";
        //var fire = DamageType.Fire.ToString();
        //var electric = DamageType.Electric.ToString();
        //var explosive = DamageType.Explosive.ToString();
        const string velocity = nameof(DamageType.Velocity);
        const string phaseWall = "Phase Wall";

        var layoutGenerator = new LayoutGenerator();
        layoutGenerator.Initialize(achievementIds);

        foreach (var kvp in layoutGenerator.roomInfos)
        {
            if (!genRoomInfoSizeCounts.ContainsKey(kvp.Key)) { genRoomInfoSizeCounts[kvp.Key] = new Dictionary<string, int>(); }
            genRoomInfoCounts.TryAdd(kvp.Key, 0);

            if (!supportAbility.ContainsKey(kvp.Key))
            {
                supportAbility[kvp.Key] = new Dictionary<string, int>
                {
                    [jump] = 0,
                    [fly] = 0,
                    [smallGap] = 0,
                    [pierceTerrain] = 0,
                    [velocity] = 0,
                    [phaseWall] = 0
                };
            }

            var dictionary = genRoomInfoSizeCounts[kvp.Key];
            foreach (var info in kvp.Value.generalRoomInfos)
            {
                var size = info.size.ToString();
                dictionary.TryAdd(size, 0);

                dictionary[size]++;
                genRoomInfoCounts[kvp.Key]++;

                var supportJump = false;
                var supportFly = false;
                var supportSmallGap = false;
                var supportPierceTerrain = false;
                var supportVelocity = false;
                var supportPhaseWall = false;

                foreach (var exit in info.possibleExits)
                {
                    if (exit.toExit.requiredJumpHeight >= 9)
                    {
                        if (exit.toExit.requiredJumpHeight >= 14) { supportFly = true; }
                        else { supportJump = true; }
                    }

                    if (exit.toExit.supportedDamageTypes.HasFlag(DamageType.Velocity)) { supportVelocity = true; }
                    if (exit.toExit.supportsGroundedSmallGaps || exit.toExit.requiresGroundedSmallGaps) { supportSmallGap = true; }
                    if (exit.toExit.supportsShotIgnoresTerrain || exit.toExit.requiresShotIgnoresTerrain) { supportPierceTerrain = true; }
                    if (exit.toExit.supportsPhaseThroughWalls) { supportPhaseWall = true; }
                }

                foreach (var tp in info.traversalPaths)
                {
                    if (tp.limitations.requiredJumpHeight >= 9)
                    {
                        if (tp.limitations.requiredJumpHeight >= 14) { supportFly = true; }
                        else { supportJump = true; }
                    }

                    if (tp.limitations.supportedDamageTypes.HasFlag(DamageType.Velocity)) { supportVelocity = true; }
                    if (tp.limitations.supportsGroundedSmallGaps || tp.limitations.requiresGroundedSmallGaps) { supportSmallGap = true; }
                    if (tp.limitations.supportsShotIgnoresTerrain || tp.limitations.requiresShotIgnoresTerrain) { supportPierceTerrain = true; }
                    if (tp.limitations.supportsPhaseThroughWalls) { supportPhaseWall = true; }
                }

                if (supportJump) { supportAbility[kvp.Key][jump]++; }
                if (supportFly) { supportAbility[kvp.Key][fly]++; }
                if (supportSmallGap) { supportAbility[kvp.Key][smallGap]++; }
                if (supportPierceTerrain) { supportAbility[kvp.Key][pierceTerrain]++; }
                if (supportVelocity) { supportAbility[kvp.Key][velocity]++; }
                if (supportPhaseWall) { supportAbility[kvp.Key][phaseWall]++; } 
            }
        }

        var totalRooms = 0;
        var totalGeneralRooms = 0;
        
        var testStart = DateTime.UtcNow;

        var roomUsed = new Dictionary<string, int>();

        for (var i = 0; i < tests; i++)
        {
            var layout = layoutGenerator.GenerateStandardLayout(Random.Range(0, Constants.maxSeed), achievementIds);
            totalAttempts += layoutGenerator.populateAttempts;
            var roomChecked = new HashSet<string>();

            var pattern = layout.pattern.ToString();
            patternCounts.TryAdd(pattern, 0);
            patternCounts[pattern]++;

            foreach (var item in layout.allNonTraversalItemsAdded)
            {
                itemCount.TryAdd(item, 0);
                itemCount[item]++;
            }

            foreach (var item in layout.itemOrder)
            {
                itemCount.TryAdd(item, 0);
                itemCount[item]++;
            }

            var usedRooms = new HashSet<string>();
            foreach (var roomAbstract in layout.roomAbstracts)
            {
                var info = roomAbstract.assignedRoomInfo;
                var sceneName = info.sceneName;
                var roomSizeString = info.size.ToString();
                var env = info.environmentType;

                var isDouble = usedRooms.Contains(info.sceneName);
                repeatRuns.Add(env, isDouble, info.roomType == RoomType.None);
                if (!isDouble)
                {
                    usedRooms.Add(info.sceneName);
                }
                else
                {
                    envDoublesCounts.TryAdd(env, 0);
                    envDoublesCounts[info.environmentType]++;
                    doublesCount++;
                }

                if (!useAbility.ContainsKey(info.environmentType))
                {
                    useAbility[env] = new Dictionary<string, int>
                    {
                        [jump] = 0,
                        [fly] = 0,
                        [smallGap] = 0,
                        [pierceTerrain] = 0,
                        [velocity] = 0,
                        [phaseWall] = 0
                    };
                }

                var hasAllExits = info.HasAllPossibleExitsForSize();
                if (hasAllExits)
                {
                    envAllExitCounts.TryAdd(env, 0);
                    envAllExitCounts[env]++;
                    allExitCount++;
                }

                if (roomChecked.Add(sceneName))
                {
                    roomUsed.TryAdd(sceneName, 0);
                    roomUsed[sceneName]++;
                }

                if (!roomCounts.ContainsKey(env)) { roomCounts[env] = new Dictionary<string, int>(); }
                if (!roomCounts[env].ContainsKey(sceneName)) { roomCounts[env][sceneName] = 0; }

                envCounts.TryAdd(env, 0);
                sizeCounts.TryAdd(roomSizeString, 0);

                var jumpRoom = false;
                var flyRoom = false;
                var smallGapRoom = false;
                var pierceTerrainRoom = false;
                var velocityRoom = false;
                var phaseWallRoom = false;

                foreach (var exit in roomAbstract.exits)
                {
                    if (exit.toExit.maxEffectiveJumpHeight >= 9)
                    {
                        if (exit.toExit.maxEffectiveJumpHeight >= 14) { flyRoom = true; }
                        else { jumpRoom = true; }
                    }

                    if (exit.toExit.requiredDamageType.HasFlag(DamageType.Velocity)) { velocityRoom = true; }
                    if (exit.toExit.requiresGroundedSmallGaps) { smallGapRoom = true; }
                    if (exit.toExit.requiresShotIgnoresTerrain) { pierceTerrainRoom = true; }
                    if (exit.toExit.requiresPhaseThroughWalls) { phaseWallRoom = true; }
                }

                foreach (var tp in roomAbstract.traversalPathRequirements)
                {
                    if (tp.maxEffectiveJumpHeight >= 9)
                    {
                        if (tp.maxEffectiveJumpHeight >= 14) { flyRoom = true; }
                        else { jumpRoom = true; }
                    }

                    if (tp.requiredDamageType.HasFlag(DamageType.Velocity)) { velocityRoom = true; }
                    if (tp.requiresGroundedSmallGaps) { smallGapRoom = true; }
                    if (tp.requiresShotIgnoresTerrain) { pierceTerrainRoom = true; }
                    if (tp.requiresPhaseThroughWalls) { phaseWallRoom = true; }
                }

                if (jumpRoom) { useAbility[env][jump]++; }
                if (flyRoom) { useAbility[env][fly]++; }
                if (smallGapRoom) { useAbility[env][smallGap]++; }
                if (pierceTerrainRoom) { useAbility[env][pierceTerrain]++; }
                if (velocityRoom) { useAbility[env][velocity]++; }
                if (phaseWallRoom) { useAbility[env][phaseWall]++; }

                if (info.roomType == RoomType.None)
                {
                    generalEnvCounts.TryAdd(env, 0);
                    if (!generalEnvDoublesBySize.ContainsKey(env)) { generalEnvDoublesBySize.Add(env, new Dictionary<string, int>()); }
                    generalSizeCounts.TryAdd(roomSizeString, 0);
                    if (!genRoomInfoEnvSizeCounts.ContainsKey(env)) { genRoomInfoEnvSizeCounts[env] = new Dictionary<string, int>(); }
                    var envSizeDictionary = genRoomInfoEnvSizeCounts[env];
                    var envDoubleSizeDictionary = generalEnvDoublesBySize[env];

                    envSizeDictionary.TryAdd(roomSizeString, 0);

                    envSizeDictionary[roomSizeString]++;
                    generalEnvCounts[env]++;
                    generalSizeCounts[roomSizeString]++;
                    totalGeneralRooms++;

                    if (hasAllExits)
                    {
                        generalEnvAllExitCounts.TryAdd(env, 0);
                        generalEnvAllExitCounts[env]++;
                        generalAllExitCount++;
                    }

                    if (isDouble)
                    {
                        if (!doublesByName.ContainsKey(env))
                        {
                            doublesByName[env] = new Dictionary<string, int>();
                        }
                        
                        if(!doublesByName[env].ContainsKey(sceneName))
                        {
                            doublesByName[env][sceneName] = 0;
                        }
                        doublesByName[env][sceneName]++;

                        if (!doublesUseAbility.ContainsKey(env))
                        {
                            doublesUseAbility[env] = new Dictionary<string, int>
                            {
                                [jump] = 0,
                                [fly] = 0,
                                [smallGap] = 0,
                                [pierceTerrain] = 0,
                                [velocity] = 0,
                                [phaseWall] = 0
                            };
                        }

                        if (jumpRoom) { doublesUseAbility[env][jump]++; }
                        if (flyRoom) { doublesUseAbility[env][fly]++; }
                        if (smallGapRoom) { doublesUseAbility[env][smallGap]++; }
                        if (pierceTerrainRoom) { doublesUseAbility[env][pierceTerrain]++; }
                        if (velocityRoom) { doublesUseAbility[env][velocity]++; }
                        if (phaseWallRoom) { doublesUseAbility[env][phaseWall]++; }

                        envDoubleSizeDictionary.TryAdd(roomSizeString, 0);
                        envDoubleSizeDictionary[roomSizeString]++;
                        generalEnvDoubleCounts.TryAdd(env, 0);
                        generalEnvDoubleCounts[env]++;
                        generalDoublesCount++;
                    }
                }

                if(info.roomType == RoomType.BossRoom)
                {
                    bossCounts.TryAdd(info.boss, 0);

                    bossCounts[info.boss]++;
                }

                sizeCounts[roomSizeString]++;
                envCounts[info.environmentType]++;
                roomCounts[info.environmentType][sceneName]++;
                totalRooms++;
            }

            repeatRuns.EndRun();
        }

        var testTime = DateTime.UtcNow - testStart;

        if (clearLog) { Debug.ClearDeveloperConsole(); }

        var builder = new StringBuilder();

        var rList = roomUsed.ToList();
        rList.Sort((pair1, pair2) => pair1.Value.CompareTo(pair2.Value));
        foreach (var room in rList)
        {
            var appearsText = $"{room.Key} appears in ~{(float)roomUsed[room.Key] / tests * 100}% of runs";
            builder.AppendLine(appearsText);
        }

        var sortedSizeCounts = sizeCounts.ToList();
        sortedSizeCounts.Sort((pair1, pair2) => pair1.Value.CompareTo(pair2.Value));
        sortedSizeCounts.Reverse();

        foreach (var kvp in sortedSizeCounts)
        {
            var size = kvp.Key;
            float count = kvp.Value;
            generalSizeCounts.TryGetValue(size, out var noTypeCount);
            var text = $"Average {size} Rooms: {count / tests} ({noTypeCount / (float)tests} general rooms)";
            builder.AppendLine(text);            
        }

        var doubles = $"{doublesCount / (float)totalRooms * 100}% of rooms repeated in a given run.";
        builder.AppendLine(doubles);
        var allExits = $"{allExitCount / (float)totalRooms * 100}% of rooms were all exit rooms.";
        builder.AppendLine(allExits);
        var generalDoubles =
            $"{generalDoublesCount / (float)totalGeneralRooms * 100}% of general rooms (rooms with no type) repeated in a given run.";
        builder.AppendLine(generalDoubles);
        var generalAllExits =
            $"{generalAllExitCount / (float)totalGeneralRooms * 100}% of general rooms (rooms with no type) were all exit rooms.";
        builder.AppendLine(generalAllExits);

        repeatRuns.Write(builder);

        var environments = new List<EnvironmentType>
        { EnvironmentType.Surface, EnvironmentType.ForestSlums, EnvironmentType.Cave, EnvironmentType.CoolantSewers,
            EnvironmentType.Factory, EnvironmentType.CrystalMines, EnvironmentType.BuriedCity, EnvironmentType.BeastGuts,
            EnvironmentType.Glitch };

        foreach (var env in environments)
        {
            if (!envCounts.TryGetValue(env, out var totalEnvRooms1)) continue;
            
            float totalEnvRooms = totalEnvRooms1;
            float totalEnvNoTypeRooms = generalEnvCounts[env];
            float totalRoomInfos = genRoomInfoCounts[env];

            var supportRoomInfos = supportAbility[env];
            var useAbilityEnv = useAbility[env];
            var doublesUseAbilityEnv = doublesUseAbility[env];

            builder.AppendLine($"====={env}=====");
            var totalText = $"Average Total {env} Rooms: {totalEnvRooms / tests}";
            builder.AppendLine(totalText);
            totalText =
                $"Average Total {env} General Rooms: {totalEnvNoTypeRooms / tests} chosen from {totalRoomInfos} RoomInfos";
            builder.AppendLine(totalText);

            if(envAllExitCounts.TryGetValue(env, out var exitCount))
            {
                builder.AppendLine($"% of All Exit Rooms: {exitCount / totalEnvRooms * 100}");
            }

            if(envDoublesCounts.TryGetValue(env, out var envDoublesCount))
            {
                builder.AppendLine($"% of rooms that repeat: {envDoublesCount / totalEnvRooms * 100}");
            }

            if (envAllExitCounts.ContainsKey(env))
            {
                builder.AppendLine(
                    $"% of No Type All Exit Rooms: {generalEnvAllExitCounts[env] / totalEnvNoTypeRooms * 100}");
            }

            if (envDoublesCounts.ContainsKey(env))
            {
                var envDoublesTotal = generalEnvDoubleCounts[env];
                builder.AppendLine($"% of No Type Rooms that repeat: {envDoublesTotal / totalEnvNoTypeRooms * 100}");
                if (generalEnvDoublesBySize.TryGetValue(env, out var value))
                {
                    var sorted = value.ToList();
                    sorted.Sort((pair1, pair2) => pair1.Value.CompareTo(pair2.Value));
                    sorted.Reverse();

                    foreach (var kvp2 in sorted)
                    {
                        var size = kvp2.Key;
                        var count = kvp2.Value;
                        var percent = (int)(count / (float)envDoublesTotal * 100);
                        var text = $"Size {size}rooms make up {percent}% of repeating rooms in {env}";
                        builder.AppendLine(text);
                    }
                }

                foreach (var kvp in doublesUseAbilityEnv.Where(kvp => kvp.Value != 0))
                {
                    var text =
                        $"{env} repeating rooms that use {kvp.Key}: {100 * (kvp.Value / (float)envDoublesTotal)}%";
                    builder.AppendLine(text);
                }

                var nameSorted = doublesByName[env].ToList();
                nameSorted.Sort((pair1, pair2) => pair1.Value.CompareTo(pair2.Value));
                nameSorted.Reverse();
                foreach (var kvp in nameSorted)
                {
                    var text = $"{kvp.Key} repeated {kvp.Value} times over {tests} generations";
                    builder.AppendLine(text);
                }
            }

            foreach (var ability in supportRoomInfos)
            {
                var text = $"{env} Room Infos that support {ability.Key}: {ability.Value}";
                builder.AppendLine(text);
            }

            foreach (var kvp in useAbilityEnv)
            {
                if (kvp.Value == 0) continue;
                var text =
                    $"Average {env} rooms that use {kvp.Key}: {kvp.Value / (float)tests} out of {supportRoomInfos[kvp.Key]} room Infos.";
                builder.AppendLine(text);
            }

            if (genRoomInfoEnvSizeCounts.TryGetValue(env, out var sizeCount))
            {
                var sorted = sizeCount.ToList();
                sorted.Sort((pair1, pair2) => pair1.Value.CompareTo(pair2.Value));
                sorted.Reverse();

                foreach (var kvp2 in sorted)
                {
                    var size = kvp2.Key;
                    var count = kvp2.Value;
                    var percent = (int)(count / totalEnvNoTypeRooms * 100);
                    var text = $"Average {env} {size} Rooms: {(float)count / tests} ({percent}% of general rooms)";

                    if (genRoomInfoSizeCounts.TryGetValue(env, out var gRoomInfos))
                    {
                        if(gRoomInfos.TryGetValue(size, out var info))
                        {
                            count = info;
                            text += $" chosen from {count} RoomInfos";
                        }
                    }

                    builder.AppendLine(text);
                }
            }

            builder.AppendLine("=============================");
        }

        builder.AppendLine("Item Appearance:");
        var sortedItemCounts = itemCount.ToList();
        sortedItemCounts.Sort((pair1, pair2) => pair1.Value.CompareTo(pair2.Value));
        sortedItemCounts.Reverse();
        foreach (var kvp in sortedItemCounts)
        {
            builder.AppendLine($"{kvp.Key}:{kvp.Value / (float)tests}");
        }

        builder.AppendLine("=============================");

        builder.AppendLine("Boss Appearance:");
        foreach (var kvp in bossCounts)
        {
            builder.AppendLine($"{kvp.Key}:{(float)kvp.Value / tests}");
        }

        builder.AppendLine("=============================");

        foreach (var t in patternCounts.Select(kvp => $"{kvp.Key} used for {(float)kvp.Value / tests} of runs"))
        {
            Debug.Log(t);
            builder.AppendLine(t);
        }

        Debug.Log($"Test took: {testTime}");
        builder.AppendLine($"Test took: {testTime}");
        Debug.Log($"Average Total Room Count: {totalRooms / tests}");
        builder.AppendLine($"Average Total Room Count: {totalRooms / tests}");
        Debug.Log($"Average Populate Attempts: {totalAttempts / tests}");
        builder.AppendLine($"Average Populate Attempts: {totalAttempts / tests}");

        foreach (var kvp in layoutGenerator.roomInfos)
        {
            var list = new List<RoomInfo>();
            list.AddRange(kvp.Value.bossRoomInfos);
            list.AddRange(kvp.Value.generalRoomInfos);
            list.AddRange(kvp.Value.majorItemRoomInfos);
            list.AddRange(kvp.Value.gatedItemRoomInfos);
            list.AddRange(kvp.Value.megaBeastRoomInfos);
            list.AddRange(kvp.Value.minorItemRoomInfos);
            list.AddRange(kvp.Value.saveRoomInfos);
            list.AddRange(kvp.Value.shopRoomsInfos);
            list.AddRange(kvp.Value.startingRoomInfos);
            list.AddRange(kvp.Value.transitionRoomInfos);

            foreach (var room in list.Where(room => roomCounts.ContainsKey(kvp.Key) && !roomCounts[kvp.Key].ContainsKey(room.sceneName)))
            {
                builder.AppendLine($"{room.sceneName} never used!");
                Debug.LogWarning($"{room.sceneName} never used!");
            }
        }

        //the two sweeps answer different questions and would overwrite each other under one name
        var name = achievementIds == null ? "LayoutDataAllAchievements.txt" : "LayoutData.txt";
        LayoutInfo.Write(name, builder.ToString());
        Debug.Log($"[room-counts] {tests} layouts -> {LayoutInfo.Describe(name)}");
    }
}
