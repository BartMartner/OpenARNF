using UnityEngine;

/// <summary>The run's one clock. It runs while any player is alive and in control.</summary>
public class PlayClock : MonoBehaviour
{
    public static float time;

    private void Start()
    {
        time = SaveGameManager.activeGame?.playTime ?? 0;
        if (SaveGameManager.instance) { SaveGameManager.instance.onSave += Save; }
    }

    private void OnDestroy()
    {
        if (SaveGameManager.instance) { SaveGameManager.instance.onSave -= Save; }
    }

    private void Update()
    {
        foreach (var player in PlayerManager.instance.players)
        {
            if (player.enabled && player.state == DamageableState.Alive)
            {
                time += Time.deltaTime;
                return;
            }
        }
    }

    private static void Save()
    {
        if (SaveGameManager.activeGame != null) { SaveGameManager.activeGame.playTime = time; }
    }
}
