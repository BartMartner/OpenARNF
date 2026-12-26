using UnityEngine;

/// <summary>Getting back up after shaking off fatigue. Still without control until the fatigue pose has faded.</summary>
public class FatigueRecoveryPState : FatiguePState
{
    public override void OnEnter(Player player, PlayerState previous)
    {
        base.OnEnter(player, previous);
        amount = 0.4f;
    }

    public override void Update()
    {
        player.JustGravity();
        if (amount <= 0)
        {
            player.SetState(player.grounded ? new StandPState() : new AirPState());
            return;
        }

        amount -= Time.deltaTime * 0.5f;
        animatorDriver.SetFatigue(true, amount);
    }
}
