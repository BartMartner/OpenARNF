using UnityEngine;

public class TheFleshening : RoomBasedRandom
{
    public bool test;

    public override void Awake()
    {
        if (enabled)
        {
            foreach (Transform t in transform)
            {
                t.gameObject.SetActive(false);
            }
        }

        base.Awake();
    }

    public override void Randomize()
    {
        base.Randomize();
    #if UNITY_EDITOR
        var spawnChance = test ? 1 : 0f;
    #else
        var spawnChance = 0f;
    #endif
        
        var activeSlot = SaveGameManager.activeSlot;
        if (activeSlot != null)
        {
            if (activeSlot.achievements.Contains(AchievementID.TheFleshening))
            {
                spawnChance += 0.40f;
            }

            if (activeSlot.achievements.Contains(AchievementID.TheFlesheningII))
            {
                spawnChance += 0.35f;
            }
        }

        if (spawnChance == 0 || (SaveGameManager.activeGame != null && SaveGameManager.activeGame.gameMode == GameMode.Exterminator))
        {
            Destroy(gameObject);
            return;
        }

        for (var i = 0; i < transform.childCount; i++)
        {
            var child = transform.GetChild(i);
            if (_random.Value() < spawnChance)
            {
                child.gameObject.SetActive(true);    
                continue;
            }
            Destroy(child.gameObject);
        }
    }
}
