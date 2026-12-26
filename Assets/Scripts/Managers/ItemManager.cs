using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public static class ItemManager
{
    private static Dictionary<MajorItem, MajorItemInfo> _items;
    public static Dictionary<MajorItem, MajorItemInfo> items
    {
        get
        {
            if (_items == null)
            {
                _items = new Dictionary<MajorItem, MajorItemInfo>();
                var loadedItemInfos = new List<MajorItemInfo>();

                try
                {
                    loadedItemInfos.AddRange(Resources.LoadAll<MajorItemInfo>("MajorItemInfos/TraversalItems"));
                    loadedItemInfos.AddRange(Resources.LoadAll<MajorItemInfo>("MajorItemInfos/OtherItems"));
                    loadedItemInfos.AddRange(Resources.LoadAll<MajorItemInfo>("MajorItemInfos/ActivatedItems"));
                }
                catch (Exception exc)
                {
                    _items = null;
                    Debug.LogException(exc);
                    return null;
                }

                foreach (var item in loadedItemInfos)
                {
                    if(Constants.excludeItems.Contains(item.type))
                    {
                        continue;
                    }

                    _items.Add(item.type, item);
                }
            }

            return _items;
        }
    }

    //Minor items have no asset of their own - a name and a blurb for the collect screen is all
    //anything reads. Cached because the screen asks for one on every pickup, and unlike a plain
    //object a ScriptableObject has a native counterpart behind it.
    private static readonly Dictionary<MinorItemType, ItemInfo> _minorItems = new();

    public static ItemInfo GetMinorItemInfo(MinorItemType item)
    {
        //the cached entry can outlive its native object across a play session without a domain reload
        if (_minorItems.TryGetValue(item, out var cached) && cached) { return cached; }

        var info = item switch
        {
            MinorItemType.DamageModule => MinorItem("Damage Module", "Damage Up!"),
            MinorItemType.HealthTank => MinorItem("Health Tank", "Health Up!"),
            MinorItemType.EnergyModule => MinorItem("Energy Module", "Energy Up!"),
            MinorItemType.RedScrap => MinorItem("Red Archaic Scrap", "Can be donated to shrines and forged by allies."),
            MinorItemType.GreenScrap => MinorItem("Green Archaic Scrap", "Can be donated to shrines and forged by allies."),
            MinorItemType.BlueScrap => MinorItem("Blue Archaic Scrap", "Can be donated to shrines and forged by allies."),
            MinorItemType.AttackModule => MinorItem("Attack Module", "Rate of Fire Up!"),
            MinorItemType.SpeedModule => MinorItem("Speed Module", "Speed Up!"),
            MinorItemType.ShotSpeedModule => MinorItem("Shot Speed Module", "Shot Speed Up!"),
            MinorItemType.GlitchModule => MinorItem("Glitch Module", "-1 to a random stat, +1 to two others"),
            _ => MinorItem("Error", "Error"),
        };

        _minorItems[item] = info;
        return info;
    }

    private static ItemInfo MinorItem(string fullName, string description)
    {
        var info = ScriptableObject.CreateInstance<ItemInfo>();
        info.fullName = fullName;
        info.description = description;
        //it is not an asset and must not be swept up by an unused-asset unload
        info.hideFlags = HideFlags.HideAndDontSave;
        return info;
    }
}
