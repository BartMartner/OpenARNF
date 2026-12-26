using UnityEngine;

/// <summary>What an achievement is called, how it is earned, and the item or boss it unlocks.</summary>
[CreateAssetMenu(fileName = "AchievementInfo", menuName = "MegaBeast/Achievement Info")]
public class AchievementInfo : ScriptableObject
{
    public AchievementID achievementID;
    public string displayName;
    public string description;
    public string collectMeans;
    public MajorItem associatedItem;
    public BossName associatedBoss;
    public bool hidden;
}
