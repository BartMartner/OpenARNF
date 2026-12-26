public class MajorItemPickUp : PickUp
{
    public MajorItem itemType;

    public override void OnPickUp(Player player)
    {
        if (onPickUp != null) { onPickUp.Invoke(player); }

        ItemManager.items.TryGetValue(itemType, out var itemInfo);
        if (ItemCollectScreen.instance)
        {
            ItemCollectScreen.instance.Show(itemInfo, player);
        }
        else if (pickUpSound)
        {
            AudioManager.instance.PlayOneShot(pickUpSound);
        }
        
        player.GetComponent<PlayerItems>().CollectMajorItem(itemType);
        Destroy(gameObject);
    }
}
