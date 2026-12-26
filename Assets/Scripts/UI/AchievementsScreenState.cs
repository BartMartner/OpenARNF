using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AchievementsScreenState : GridMenuScreenState
{
    private List<AchievementID> _achievements = new();

    protected override IList _collection => _achievements;

    public void Awake()
    {
        foreach (var info in AchievementCatalog.instance.achievements)
        {
            _achievements.Add(info.achievementID);
        }
    }

    public override string GetName(int index)
    {
        if (_achievements != null && index < _achievements.Count)
        {
            return AchievementCatalog.instance[_achievements[index]].displayName.ToUpperInvariant();
        }
        else
        {
            return string.Empty;
        }
    }

    public override string GetDescriptor(int index)
    {
        if (_achievements != null && index < _achievements.Count)
        {
            return AchievementCatalog.instance[_achievements[index]].collectMeans.ToUpperInvariant();
        }
        else
        {
            return string.Empty;
        }
    }

    public override Sprite GetSprite(int collectionIndex)
    {
        var achievementInfo = AchievementCatalog.instance[_achievements[collectionIndex]];

        if (achievementInfo.associatedItem == MajorItem.None)
        {
            return Resources.Load<Sprite>("Sprites/AchievementIcons/" + achievementInfo.achievementID);
        }
        else
        {
            return Resources.Load<Sprite>("Sprites/Items/" + achievementInfo.associatedItem);
        }
    }

    public override bool GetEnabled(int collectionIndex)
    {
        var activeSlot = SaveGameManager.activeSlot;

        if(activeSlot != null)
        {
            return activeSlot.achievements.Contains(_achievements[collectionIndex]);
        }
        else
        {
            return false;
        }
    }

    public override bool GetActive(int index)
    {
        var activeSlot = SaveGameManager.activeSlot;
        var achievement = _achievements[index];

        if (activeSlot != null && activeSlot.achievements.Contains(achievement))
        {
            return true;
        }
        else
        {
            var achievementInfo = AchievementCatalog.instance[achievement];
            return !achievementInfo.hidden;
        }
    }
}
