using System.Collections.Generic;
using UnityEngine;

/// <summary>Every achievement, in the order the achievements screen lists them.</summary>
[CreateAssetMenu(fileName = "AchievementCatalog", menuName = "MegaBeast/Achievement Catalog")]
public class AchievementCatalog : ScriptableObject
{
    private const string ResourcePath = "AchievementCatalog";

    private static AchievementCatalog _instance;

    public static AchievementCatalog instance
    {
        get
        {
            if (!_instance)
            {
                _instance = Resources.Load<AchievementCatalog>(ResourcePath);
                if (!_instance) { Debug.LogError("Resources/" + ResourcePath + " is missing."); }
            }
            return _instance;
        }
    }

    public List<AchievementInfo> achievements = new();

    private Dictionary<AchievementID, AchievementInfo> _byID;

    public AchievementInfo this[AchievementID id] => Lookup()[id];

    public bool TryGet(AchievementID id, out AchievementInfo info) => Lookup().TryGetValue(id, out info);

    private Dictionary<AchievementID, AchievementInfo> Lookup()
    {
        if (_byID == null)
        {
            _byID = new Dictionary<AchievementID, AchievementInfo>(achievements.Count);
            foreach (var info in achievements) { _byID[info.achievementID] = info; }
        }
        return _byID;
    }

    private void OnValidate() => _byID = null;
}
