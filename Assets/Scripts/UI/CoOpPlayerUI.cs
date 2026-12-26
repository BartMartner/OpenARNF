/// <summary>A true co-op player's HUD panel: the shared player HUD plus their own scrap.</summary>
public class CoOpPlayerUI : PlayerHUD
{
    public CurrencyTracker currencyTracker;

    public override void AssignPlayer(Player player)
    {
        base.AssignPlayer(player);
        currencyTracker.player = player;
    }
}
