using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How layouts are drawn on the debug and builder maps: each environment's pattern and colour, the icons for
/// items and special rooms, and each door's sprite for the ability its gate requires, tinted by the damage
/// type it requires. Loaded from Resources.
/// </summary>
public class LayoutMapStyle : ScriptableObject
{
    public const string ResourceName = "LayoutMapStyle";

    [Serializable]
    public struct EnvironmentLook
    {
        public EnvironmentType environment;
        public Sprite pattern;
        public Color color;
    }

    /// <summary>A gate's sprite for a door in the top or bottom wall, and for one in a side wall.</summary>
    [Serializable]
    public struct GateSprites
    {
        public Sprite topOrBottomDoor;
        public Sprite sideDoor;

        public Sprite For(bool topOrBottom) => topOrBottom ? topOrBottomDoor : sideDoor;
    }

    [Serializable]
    public struct ShopLook
    {
        public ShopType shop;
        public Sprite icon;
    }

    [Serializable]
    public struct ShrineLook
    {
        public ShrineType shrine;
        public Sprite icon;
    }

    public EnvironmentLook[] environments = Array.Empty<EnvironmentLook>();

    [Header("Room icons")]
    public Sprite startIcon;
    public Sprite branchIcon;
    /// <summary>A major item with no sprite of its own, tinted with its damage type's colour.</summary>
    public Sprite itemFallbackIcon;
    public Sprite bossIcon;
    public Sprite saveIcon;
    public Sprite teleporterIcon;
    public Sprite megaBeastIcon;
    public ShopLook[] shops = Array.Empty<ShopLook>();
    public ShrineLook[] shrines = Array.Empty<ShrineLook>();

    [Header("Doors")]

    /// <summary>A door with no ability gate, and the pattern for an environment with none of its own.</summary>
    public Sprite plain;

    public GateSprites jump;
    public GateSprites groundedSmallGap;
    public GateSprites shotIgnoresTerrain;
    public GateSprites phaseThroughWalls;

    private static LayoutMapStyle _instance;

    public static LayoutMapStyle instance
    {
        get
        {
            if (!_instance) _instance = Resources.Load<LayoutMapStyle>(ResourceName);
            return _instance;
        }
    }

    private static readonly Color UnknownEnvironment = new Color32(150, 150, 150, 255);

    public Sprite EnvironmentPattern(EnvironmentType environment)
    {
        foreach (var look in environments)
        {
            if (look.environment == environment && look.pattern) return look.pattern;
        }

        return plain;
    }

    public Color EnvironmentColor(EnvironmentType environment)
    {
        foreach (var look in environments)
        {
            if (look.environment == environment) return look.color;
        }

        return UnknownEnvironment;
    }

    /// <summary>A major item's sprite, or the fallback icon when it has none.</summary>
    public Sprite MajorItemIcon(MajorItem item)
    {
        var icon = Resources.Load<Sprite>("Sprites/Items/" + item);
        return icon ? icon : itemFallbackIcon;
    }

    /// <summary>White for a major item with its own sprite, otherwise its damage type's colour.</summary>
    public static Color MajorItemColor(MajorItem item)
    {
        if (Resources.Load<Sprite>("Sprites/Items/" + item)) return Color.white;
        return Constants.damageTypeColors.TryGetValue(Constants.DamageTypeFromItem(item), out var color) ? color : Color.white;
    }

    public static Sprite MinorItemIcon(MinorItemType type)
    {
        var path = "Sprites/Pickups/" + type;
        var icon = Resources.Load<Sprite>(path);
        return icon ? icon : Resources.Load<Sprite>(path + "_0");
    }

    /// <summary>The icons for what a room is: boss, save, teleporter, MegaBeast, shop and shrine.</summary>
    public void RoomIcons(RoomInfo info, List<Sprite> icons)
    {
        icons.Clear();
        if (info == null) return;
        if (info.boss != BossName.None) icons.Add(bossIcon);
        if (info.roomType == RoomType.SaveRoom) icons.Add(saveIcon);
        if (info.roomType == RoomType.Teleporter) icons.Add(teleporterIcon);
        if (info.roomType == RoomType.MegaBeast) icons.Add(megaBeastIcon);
        foreach (var look in shops)
        {
            if (look.shop != ShopType.None && look.shop == info.shopType) icons.Add(look.icon);
        }

        foreach (var look in shrines)
        {
            if (look.shrine != ShrineType.None && look.shrine == info.shrineType) icons.Add(look.icon);
        }

        icons.RemoveAll(icon => !icon);
    }

    /// <summary>The sprite for a gate with these requirements, on a door in the top or bottom wall or a side wall.</summary>
    public Sprite DoorSprite(TraversalRequirements requirements, bool topOrBottom)
    {
        if (requirements == null) return plain;
        if (requirements.minEffectiveJumpHeight > Constants.startingMaxJumpHeight) return jump.For(topOrBottom);
        if (requirements.requiresGroundedSmallGaps) return groundedSmallGap.For(topOrBottom);
        if (requirements.requiresShotIgnoresTerrain) return shotIgnoresTerrain.For(topOrBottom);
        if (requirements.requiresPhaseThroughWalls) return phaseThroughWalls.For(topOrBottom);
        return plain;
    }

    /// <summary>The damage type's colour, grey when phase-proofing is required, white otherwise.</summary>
    public static Color DoorColor(TraversalRequirements requirements)
    {
        if (requirements == null) return Color.white;
        if (Constants.damageTypeColors.TryGetValue(requirements.requiredDamageType, out var color)) return color;
        return requirements.requiresPhaseProof ? Color.gray : Color.white;
    }
}
