using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

public class MonsterSpawnPoint : RoomBasedRandom
{
    [Range(0f, 1f)]
    public float spawnNothingChance;
    public EnemySpawnInfo[] spawns;

    private int _currentIndex = 0;
    private float[] _randomPool;

    protected override IEnumerator Start()
    {
        if (_room)
        {
            while (_room.random == null) { yield return null; }
            _random = _room.random;
            while (LayoutManager.instance && _room.roomAbstract == null) { yield return null; }
        }

        var game = SaveGameManager.activeGame;
        if (game != null && game.lockDownRoomsCleared.Contains(_room.roomAbstract.roomID))
        {
            Destroy(gameObject);
            yield break;
        }

        Randomize();
    }

    public override void Randomize()
    {
        PopulateRandomPool();
        SpawnMonster();
    }

    protected void PopulateRandomPool()
    {
        if (_random == null)
        {
            Debug.LogWarning("_random was null in " + name);
            _random = new XorShift(0);
        }

        _randomPool = new float[2];
        for (var i = 0; i < 2; i++) { _randomPool[i] = _random.Value(); }
    }

    protected float GetRandomValue()
    {
        var result = _randomPool[_currentIndex];
        _currentIndex = _currentIndex + 1 % _randomPool.Length;
        return result;
    }

    protected virtual Vector3 GetPosition(EnemySpawnInfo spawnInfo)
    {
        return transform.position + spawnInfo.offset;
    }

    protected virtual Quaternion GetRotation(EnemySpawnInfo spawnInfo)
    {
        return spawnInfo.matchRotation ? transform.rotation : spawnInfo.prefab.transform.rotation;
    }

    public void SpawnMonster()
    {
        //Spawn nothing always uses room random!
        if (spawnNothingChance > 0 && GetRandomValue() < spawnNothingChance)
        {
            Destroy(gameObject);
            return;
        }

        EnemySpawnInfo spawnInfo = null;
        
        EnemySpawnInfo[] usableSpawns = null;
        if (SaveGameManager.activeSlot != null)
        {
            usableSpawns = spawns.Where(s => SaveGameManager.activeSlot.achievements.ContainsAll(s.requiredAchievements) &&
                !s.prohibittedGameModes.HasFlag(SaveGameManager.activeGame.gameMode)).ToArray();
        }
        else
        {
            usableSpawns = spawns;
        }

        var sumProbabilityFactor = Mathf.Max(usableSpawns.Sum(s => s.weight), float.Epsilon);
        var randPercent = GetRandomValue();

        for (var i = 0; i < usableSpawns.Length; i++)
        {
            var probability = usableSpawns[i].weight / sumProbabilityFactor;
            if (randPercent <= probability)
            {
                spawnInfo = usableSpawns[i];
                break;
            }
            randPercent -= probability;
        }

        if (spawnInfo != null)
        {
            var position = GetPosition(spawnInfo);
            var rotation = GetRotation(spawnInfo);

            Enemy enemy = null;

            ChampionSpawnInfo[] usableChampions = null;
            var championChance = 0.085f;

            var game = SaveGameManager.activeGame;
            var slot = SaveGameManager.activeSlot;
            var roomID = LayoutManager.RoomAt(transform.position) ? LayoutManager.RoomAt(transform.position).roomAbstract.roomID : string.Empty;

            foreach (var p in PlayerManager.instance.players)
            {
                if (p.GetComponent<PlayerItems>().itemsPossessed.Contains(MajorItem.TyrsHorns)) { championChance += 0.15f; }
            }

            var environmentChampions = spawnInfo.championVariants
                .Where(c => c != null && c.prefab && (!_room || c.allowedEnvironments.Includes(_room.environmentType)))
                .ToArray();

            if (slot != null)
            {
                usableChampions = environmentChampions.Where(s => slot.achievements.ContainsAll(s.stats.requiredAchievements) &&
                    !s.stats.prohibittedGameModes.HasFlag(slot.activeGameData.gameMode)).ToArray();

                if (usableChampions.Length > 0)
                {
                    if (slot.achievements.Contains(AchievementID.TheFleshening)) { championChance += 0.025f; }
                    if (slot.achievements.Contains(AchievementID.TheFlesheningII)) { championChance += 0.05f; }

                    if (game != null)
                    {
                        if (game.gameMode == GameMode.Exterminator) { championChance += 0.25f; }
                        if (game.gameMode == GameMode.Spooky) { championChance += 0.05f; }
                        if (game.roomsChampionsSpawned.Contains(roomID)) { championChance *= 0.40f; }
                    }
                }
            }
            else
            {
                usableChampions = environmentChampions;
            }

            var champChanceRoll = Random.value;
            if (usableChampions.Length > 0 && champChanceRoll < championChance)
            {
                ChampionSpawnInfo champion = null;

                var sum = Mathf.Max(usableChampions.Sum((s) => s.weight), float.Epsilon);
                var roll = Random.value;
                for (var i = 0; i < usableChampions.Length; i++)
                {
                    var probability = usableChampions[i].weight / sum;
                    if (roll <= probability)
                    {
                        champion = usableChampions[i];
                        break;
                    }
                    roll -= probability;
                }

                if (champion != null && champion.prefab)
                {
                    enemy = Instantiate(champion.prefab, position, rotation, transform.parent);

                    var dropPickups = enemy.GetComponent<SpawnPickUpsOnDeath>();
                    if (dropPickups)
                    {
                        dropPickups.spawnChance = 1;
                        dropPickups.minDrops += champion.stats.dropBonus;
                        dropPickups.maxDrops += champion.stats.dropBonus;
                        dropPickups.scrapChance = champion.stats.scrapChanceBonus;
                        dropPickups.buffs = new DropType[] { DropType.AttackBuff, DropType.DamageBuff, DropType.SpeedBuff };
                    }

                    if (Random.value < champion.stats.dropMinorItemChance && champion.stats.minorItemDrops.Length > 0)
                    {
                        if (dropPickups) Destroy(dropPickups);
                        enemy.onEndDeath.AddListener(() =>
                        {
                            if (!enemy.selfDestruct)
                            {
                                var type = champion.stats.minorItemDrops[Random.Range(0, champion.stats.minorItemDrops.Length)];
                                var prefab = ResourcePrefabManager.instance.LoadGameObject("PickUps/" + type).GetComponent<MinorItemPickUp>();
                                var minorItem = Instantiate(prefab, enemy.transform.position, Quaternion.identity, enemy.transform.parent);
                                minorItem.data.globalID = -99;
                            }
                        });
                    }

                    if (game == null || game.allowAchievements)
                    {
                        enemy.onEndDeath.AddListener(() =>
                        {
                            if (slot != null && slot.championsKilled < ushort.MaxValue)
                            {
                                slot.championsKilled++;
                                if (AchievementManager.instance && slot.championsKilled >= 20)
                                {
                                    AchievementManager.instance.TryEarnAchievement(AchievementID.TyrsHorns);
                                }
                            }
                        });
                    }

                    if (game != null && !game.roomsChampionsSpawned.Contains(roomID))
                    {
                        game.roomsChampionsSpawned.Add(roomID);
                        SaveGameManager.instance.Save();
                    }
                }
            }
            else
            {
                enemy = Instantiate<Enemy>(spawnInfo.prefab, position, rotation, transform.parent);
            }

            if (enemy)
            {
                if (spawnInfo.startingDirection != Vector3.zero)
                {
                    var ponger = enemy.GetComponent<PongerBehavior>();
                    if (ponger)
                    {
                        ponger.startingDirection = spawnInfo.startingDirection;
                        ponger.randomStartingDirection = false;
                    }

                    var newPonger = enemy.GetComponentInChildren<NewPongerBehavior>();
                    if (newPonger)
                    {
                        newPonger.startingDirection = spawnInfo.startingDirection;
                        newPonger.randomStartingDirection = false;
                    }

                    var wrap = enemy.GetComponentInChildren<WrapMovement>();
                    if (wrap) { wrap.direction = spawnInfo.startingDirection; }
                }

                if(spawnInfo.overridePrewarm)
                {
                    var eventTimer = enemy.GetComponentInChildren<EventTimer>();
                    if (eventTimer) { eventTimer.preWarm = spawnInfo.preWarm; }

                    var shooter = enemy.GetComponentInChildren<TimedShooter>();
                    if (shooter) { shooter.preWarm = spawnInfo.preWarm; }
                }
            }
        }

        Destroy(gameObject);
    }

#if UNITY_EDITOR
    public virtual void OnDrawGizmos()
    {
        if (spawns is not { Length: > 0 }) return;
        var index = (int)(UnityEditor.EditorApplication.timeSinceStartup % spawns.Length);
        if (!spawns[index].prefab) return;
        
        var spriteRenderer = spawns[index].prefab.GetComponentInChildren<SpriteRenderer>();
        var sr = GetComponentInChildren<SpriteRenderer>();
        if (!sr || !spriteRenderer) return;

        if (sr.gameObject != gameObject)
        {
            var enemyRoot = spawns[index].prefab.transform;
            var spriteOffset = enemyRoot.InverseTransformPoint(spriteRenderer.transform.position);
            sr.transform.localPosition = spawns[index].offset + spriteOffset;
        }
        sr.sprite = spriteRenderer.sprite;
    }

    /// <summary>Draws the placement gizmos of whichever monster this point would produce.</summary>
    public virtual void OnDrawGizmosSelected()
    {
        if (spawns is not { Length: > 0 }) return;
        var index = (int)(UnityEditor.EditorApplication.timeSinceStartup % spawns.Length);
        var spawnInfo = spawns[index];
        if (!spawnInfo.prefab) return;

        var origin = GetPosition(spawnInfo);
        var rotation = GetRotation(spawnInfo);
        var enemyRoot = spawnInfo.prefab.transform;

        foreach (var drawer in spawnInfo.prefab.GetComponentsInChildren<IPlacementGizmos>(true))
        {
            var offset = enemyRoot.InverseTransformPoint(((Component)drawer).transform.position);
            drawer.DrawPlacementGizmos(origin + rotation * offset, rotation);
        }
    }

    /// <summary>
    /// The entry threats of every monster this point can produce, champions included. A startingDirection
    /// replaces each variant's own for this call.
    /// </summary>
    public void DescribeEntryThreats(List<(Enemy prefab, EntryThreat threat)> results, Vector3? startingDirection = null)
    {
        if (spawns == null) return;

        var threats = new List<EntryThreat>();
        foreach (var spawnInfo in spawns)
        {
            if (!spawnInfo.prefab) continue;

            var origin = GetPosition(spawnInfo);
            var rotation = GetRotation(spawnInfo);
            var start = startingDirection ?? spawnInfo.startingDirection;
            Describe(spawnInfo.prefab, origin, rotation, start, threats, results);

            if (spawnInfo.championVariants == null) continue;
            foreach (var champion in spawnInfo.championVariants)
            {
                if (champion?.prefab) Describe(champion.prefab, origin, rotation, start, threats, results);
            }
        }
    }

    private static void Describe(Enemy prefab, Vector3 origin, Quaternion rotation, Vector3 startingDirection,
        List<EntryThreat> scratch, List<(Enemy prefab, EntryThreat threat)> results)
    {
        var enemyRoot = prefab.transform;
        foreach (var describer in prefab.GetComponentsInChildren<IEntryThreat>(true))
        {
            var offset = enemyRoot.InverseTransformPoint(((Component)describer).transform.position);
            var context = new EntryThreatContext(origin + rotation * offset, rotation, startingDirection);

            scratch.Clear();
            describer.DescribeEntryThreats(context, scratch);
            foreach (var threat in scratch) results.Add((prefab, threat));
        }
    }
#endif
}

[Serializable]
public class EnemySpawnInfo
{
    public MonsterDefinition monster;
    [Range(0,1)]
    public float weight = 1f;
    public AchievementID[] requiredAchievements;
    public bool matchRotation = true;
    public Vector3 startingDirection;
    public Vector3 offset;
    public GameMode prohibittedGameModes;
    public bool overridePrewarm;
    [Range(0, 1)]
    public float preWarm;

    public Enemy prefab => monster ? monster.prefab : null;

    public ChampionSpawnInfo[] championVariants =>
        monster && monster.championVariants != null ? monster.championVariants : Array.Empty<ChampionSpawnInfo>();
}

[Serializable]
public class ChampionSpawnInfo
{
    public Enemy prefab;
    [Range(0, 1)]
    public float weight = 1f;
    public ChampionStats stats;
    public EnvironmentMask allowedEnvironments = EnvironmentMasks.All;
}
