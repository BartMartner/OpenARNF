using UnityEngine;

/// <summary>
/// The player's scrap currencies.
/// </summary>
public class PlayerWallet : MonoBehaviour
{
    // A fresh player's purse; loading a save overwrites all four.
    public int grayScrap { get; set; } = 25;
    public int redScrap { get; set; } = 5;
    public int greenScrap { get; set; } = 5;
    public int blueScrap { get; set; } = 5;

    public int totalSpecialScrap => redScrap + greenScrap + blueScrap;

    public void GainScrap(CurrencyType type, float amount)
    {
        switch (type)
        {
            case CurrencyType.Gray:
                grayScrap = Mathf.Clamp((int)(grayScrap + amount), 0, 99);
                break;
            case CurrencyType.Red:
                redScrap = Mathf.Clamp((int)(redScrap + amount), 0, 99);
                break;
            case CurrencyType.Green:
                greenScrap = Mathf.Clamp((int)(greenScrap + amount), 0, 99);
                break;
            case CurrencyType.Blue:
                blueScrap = Mathf.Clamp((int)(blueScrap + amount), 0, 99);
                break;
        }

        if (AchievementManager.instance)
        {
            if (grayScrap >= 50)
            {
                AchievementManager.instance.TryEarnAchievement(AchievementID.ArtificeHelm);
                if (grayScrap >= 99) { AchievementManager.instance.TryEarnAchievement(AchievementID.ScrapCache); }
            }

            if(redScrap >= 3 && greenScrap >= 3 && blueScrap >= 3)
            {
                AchievementManager.instance.TryEarnAchievement(AchievementID.ArtificeBeam);
            }
        }

        var activeSlot = SaveGameManager.activeSlot;
        if (activeSlot != null)
        {
            if(!activeSlot.scrapCollected.ContainsKey(type))
            {
                activeSlot.scrapCollected.Add(type, 0);
            }

            if (activeSlot.scrapCollected[type] < long.MaxValue)
            {
                activeSlot.scrapCollected[type] += (int)amount;
            }
        }
    }

    public int GetScrap(CurrencyType type)
    {
        switch(type)
        {
            case CurrencyType.Red:
                return redScrap;
            case CurrencyType.Blue:
                return blueScrap;
            case CurrencyType.Green:
                return greenScrap;
            case CurrencyType.Gray:
            default:
                return grayScrap;
        }
    }
}
