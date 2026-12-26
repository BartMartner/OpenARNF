public class BuffPickUp : Drop
{
    public PlayerStatType statType;    

    public override void OnPickUp(Player player)
    {
        player.GetComponent<PlayerPowers>().AddTempStatMod(statType, Constants.defaultTempBuffRank);
        base.OnPickUp(player);
    }
}
