using System.Collections;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The player's trailing and orbiting followers, and the nanobot swarm.
/// </summary>
[RequireComponent(typeof(Player))]
public class PlayerFollowers : MonoBehaviour
{
    //the player these belong to: ownership, fixed for the lifetime, not state read back each frame
    private Player _player;

    private int _nanobotsPerSpawn = 1;
    
    private readonly List<Follower> _followers = new();

    //read-only: everything that adds or removes goes through the methods below, so the counters and
    //the spawn rules stay in one place
    public IReadOnlyList<Follower> followers => _followers;
    
    public int orbitalFollowerCount { get; set; }
    public int trailFollowerCount { get; set; }

    private readonly List<Nanobot> _nanobots = new();
    public List<Nanobot> nanobots => _nanobots;

    private int _nanobotReserve;

    private void Awake()
    {
        _player = GetComponent<Player>();
    }

    public void Add(Follower follower) => _followers.Add(follower);

    public void Remove(Follower follower) => _followers.Remove(follower);

    public Follower Find(MajorItem type) => _followers.FirstOrDefault(f => f.type == type);

    /// <summary>Followers that occupy a real slot; -1 means the follower is not indexed.</summary>
    public int assignedCount => _followers.Count(f => f.followerIndex != -1);

    /// <summary>
    /// Spawns the follower an item grants, unless one already holds that slot. Assigns positionNumber
    /// and bumps the counters inline rather than calling ReorderFollowers, because MatchItems builds
    /// the whole set in one pass and would otherwise reorder once per follower.
    /// </summary>
    public void AddItemFollower(MajorItemInfo itemInfo, int followerIndex)
    {
        if (_followers.Any(f => f.followerIndex == followerIndex)) { return; }

        var followerPrefab = Resources.Load<Follower>("Followers/" + itemInfo.type);
        var follower = Instantiate(followerPrefab);
        follower.followerIndex = followerIndex;
        follower.type = itemInfo.type;
        follower.player = _player;

        if (follower.orbital)
        {
            follower.positionNumber = orbitalFollowerCount;
            orbitalFollowerCount++;
        }
        else if (follower is TrailFollower)
        {
            follower.positionNumber = trailFollowerCount;
            trailFollowerCount++;
        }

        follower.transform.position = transform.position;
        _followers.Add(follower);
    }

    public void ReorderFollowers()
    {
        var followersChecked = 0;
        orbitalFollowerCount = 0;
        trailFollowerCount = 0;

        foreach (var follower in _followers)
        {
            if (follower.followerIndex != -1)
            {
                follower.followerIndex = followersChecked;
            }
            followersChecked++;

            if (follower.orbital)
            {
                follower.positionNumber = orbitalFollowerCount;
                orbitalFollowerCount++;
            }
            else if (follower is TrailFollower)
            {
                follower.positionNumber = trailFollowerCount;
                trailFollowerCount++;
            }
        }
    }

    public void SpawnNanobot(Vector3 nanoBotPosition, bool ignoreBonus = false)
    {
        var count = _nanobotsPerSpawn < 1 || ignoreBonus ? 1 : _nanobotsPerSpawn;

        for (var i = 0; i < count; i++)
        {
            if (_nanobots.Count <= 48)
            {
                var nanobotPrefab = Resources.Load<Nanobot>("Followers/Nanobot");
                var bot = Instantiate(nanobotPrefab, nanoBotPosition, Quaternion.identity);
                bot.player = _player;
                bot.team = _player.team;
            }
            else
            {
                var n = _nanobots.First();
                n.transform.position = nanoBotPosition;
                _nanobotReserve++;
            }
        }

        if(_nanobots.Count >= 18)
        {
            AchievementManager.instance.TryEarnAchievement(AchievementID.PhantasmalOrbs);
        }
    }

    public void OnNanobotDie()
    {
        if (_nanobotReserve <= 0) return;
        _nanobotReserve--;
        SpawnNanobot(_player.position, true);
    }

    public void AddNanobot(Nanobot nanobot)
    {
        _nanobots.Add(nanobot);
        RefreshNanobots();

        if(_nanobots.Count + _nanobotReserve >= 81)
        {
            AchievementManager.instance.TryEarnAchievement(AchievementID.OrphielsAltar);
        }
    }

    public void RemoveNanobot(Nanobot nanobot)
    {
        _nanobots.Remove(nanobot);
        RefreshNanobots();
    }

    private void RefreshNanobots()
    {
        for (var i = 0; i < _nanobots.Count; i++)
        {
            _nanobots[i].offsetRatio = i / (float)_nanobots.Count;
        }
    }

    public IEnumerator DestroyFollowers()
    {
        var count = _followers.Count;
        var wait = 1f / count;
        for (var i = count - 1; i >= 0; i--)
        {
            var f = _followers[i];
            FXManager.instance.SpawnFX(FXType.ExplosionMedium, f.position);
            Destroy(f.gameObject);
            yield return new WaitForSeconds(wait);
        }

        ClearFollowers();
    }

    private void OnDestroy() => DestroyAll();

    public void DestroyAll()
    {
        foreach (var f in _followers)
        {
            if (f) { Destroy(f.gameObject); }
        }
        ClearFollowers();
    }

    private void ClearFollowers()
    {
        _followers.Clear();
        orbitalFollowerCount = 0;
        trailFollowerCount = 0;        
    }

    public void ResetAbilities()
    {
        _nanobotsPerSpawn = 1;
    }

    public void MatchItems(MajorItemInfo itemInfo)
    {
        if (itemInfo.bonusNanobots > 0) { _nanobotsPerSpawn += itemInfo.bonusNanobots; }
    }
}
