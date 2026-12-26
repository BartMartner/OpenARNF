using System.Collections.Generic;

public class MajorItemPools
{
    public readonly Dictionary<MajorItem, MajorItemInfo> traversalItems = new();
    private readonly Dictionary<MajorItem, MajorItemInfo> _activatedItems = new();
    private readonly Dictionary<MajorItem, MajorItemInfo> _orbSmithItems = new();
    private readonly Dictionary<MajorItem, MajorItemInfo> _gunSmithItems = new();
    private readonly Dictionary<MajorItem, MajorItemInfo> _artificerItems = new();
    private readonly Dictionary<MajorItem, MajorItemInfo> _theTraitorItems = new();
    public readonly List<MajorItemInfo> nonTraversalItems = new();
    
    public static MajorItemPools Sort(IEnumerable<MajorItemInfo> itemInfos)
    {
        var pools = new MajorItemPools();

        foreach (var item in itemInfos)
        {
            if (Constants.excludeItems.Contains(item.type))
            {
                continue;
            }

            if (item.isTraversalItem)
            {
                pools.traversalItems.Add(item.type, item);
            }
            else
            {
                if (item.nontraversalPool)
                {
                    pools.nonTraversalItems.Add(item);
                }

                if (item.isActivatedItem)
                {
                    pools._activatedItems.Add(item.type, item);
                }

                if (item.orbSmithPool)
                {
                    pools._orbSmithItems.Add(item.type, item);
                }

                if (item.gunSmithPool)
                {
                    pools._gunSmithItems.Add(item.type, item);
                }

                if (item.artificerPool)
                {
                    pools._artificerItems.Add(item.type, item);
                }

                if (item.theTraitorPool)
                {
                    pools._theTraitorItems.Add(item.type, item);
                }
            }
        }

        return pools;
    }

    /// <summary>
    /// The pool a shop of the given type sells from, or null for an unhandled shop type.
    /// </summary>
    public Dictionary<MajorItem, MajorItemInfo> ShopPool(ShopType shopType)
    {
        return shopType switch
        {
            ShopType.OrbSmith => _orbSmithItems,
            ShopType.GunSmith => _gunSmithItems,
            ShopType.Artificer => _artificerItems,
            ShopType.TheTraitor => _theTraitorItems,
            _ => null
        };
    }
}
