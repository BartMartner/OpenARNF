using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The "which, where, and how far in" decisions behind shops, shrines, teleporters and bonus items -
/// separated from the placement machinery in LayoutGenerator so they can be read and tested on their own.
///
/// The two assignment methods draw from a seeded random and are deterministic for a given seed; the two
/// capability-index methods are pure. All four preserve the exact draw order of the code they came from,
/// because layout generation is seed-reproducible and reordering draws would change every layout.
/// </summary>
public static class SpecialRoomPolicy
{
    /// <summary>
    /// Spreads the three smith shops across the second and third environments - one environment gets two,
    /// the other gets one - and puts the Traitor in the Buried City when that achievement is unlocked.
    /// </summary>
    public static Dictionary<EnvironmentType, List<ShopType>> AssignShopsToEnvironments(
        MicrosoftRandom random, EnvironmentType[] environmentOrder, List<AchievementID> achievements)
    {
        var twoShops = new List<ShopType> { ShopType.OrbSmith, ShopType.GunSmith, ShopType.Artificer };
        var oneShop = twoShops[random.Range(0, twoShops.Count)];
        twoShops.Remove(oneShop);

        var envShops = new Dictionary<EnvironmentType, List<ShopType>>();

        if (random.value > 0.5f)
        {
            envShops[environmentOrder[1]] = twoShops;
            envShops[environmentOrder[2]] = new List<ShopType> { oneShop };
        }
        else
        {
            envShops[environmentOrder[1]] = new List<ShopType> { oneShop };
            envShops[environmentOrder[2]] = twoShops;
        }

        if (achievements.Contains(AchievementID.TheTraitor))
        {
            envShops[EnvironmentType.BuriedCity] = new List<ShopType> { ShopType.TheTraitor };
        }

        return envShops;
    }

    /// <summary>
    /// One shrine per environment, in environment order, drawing without replacement from the shrine types.
    /// Stops early when the shrine types run out, so late environments may get none.
    /// </summary>
    public static Dictionary<EnvironmentType, List<ShrineType>> AssignShrinesToEnvironments(
        MicrosoftRandom random, EnvironmentType[] environmentOrder)
    {
        var envShrines = new Dictionary<EnvironmentType, List<ShrineType>>();
        var shrineTypes = Enum.GetValues(typeof(ShrineType)).Cast<ShrineType>().ToList();
        shrineTypes.Remove(ShrineType.None);

        var validEnvs = new HashSet<EnvironmentType>();
        foreach (var env in environmentOrder)
        {
            if (env == EnvironmentType.BeastGuts || env == EnvironmentType.Glitch) continue;
            validEnvs.Add(env);
        }

        foreach (var env in validEnvs)
        {
            var shrine = shrineTypes[random.Range(0, shrineTypes.Count)];
            shrineTypes.Remove(shrine);
            envShrines.Add(env, new List<ShrineType> { shrine });
            if (shrineTypes.Count <= 0)
            {
                break;
            }
        }

        return envShrines;
    }

    /// <summary>
    /// How far into the item order a teleporter's branch room may sit. Earlier environments cap lower so the
    /// teleporter stays reachable: the second environment before its boss, the third mid-way, the rest open.
    /// </summary>
    public static int TeleporterMaxCapabilityIndex(EnvironmentType[] environmentOrder, EnvironmentType environment)
    {
        if (environment == environmentOrder[1]) return 2; //before boss
        if (environment == environmentOrder[2]) return 4;
        return 6;
    }

    /// <summary>
    /// How far into the item order a bonus item's branch room may sit. An item restricted out of the later
    /// environments has to be reachable earlier, so its cap drops to the last index that environment spans.
    /// </summary>
    /// <param name="unrestrictedMax">the cap to use when the item has no environment restrictions</param>
    public static int BonusItemMaxCapabilityIndex(MajorItemInfo item, int unrestrictedMax)
    {
        if (item.restrictedEnvironments.Length <= 0) return unrestrictedMax;

        var r = item.restrictedEnvironments;
        //Area1 = 0; Area2 = 1,2; Area3 = 3,4; Buried City = 5,6;
        if (r.Contains(EnvironmentType.Cave) || r.Contains(EnvironmentType.CoolantSewers)) return 1;
        if (r.Contains(EnvironmentType.Factory) || r.Contains(EnvironmentType.CrystalMines)) return 3;
        if (r.Contains(EnvironmentType.BuriedCity)) return 5;

        return unrestrictedMax;
    }
}
