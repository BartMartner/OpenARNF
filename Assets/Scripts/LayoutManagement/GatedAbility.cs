using System;

/// <summary>
/// The abilities a doorway or traversal path can be gated on, as opposed to the continuous jump height
/// and the damage type.
///
/// These three behave alike everywhere they appear: limitations can either require one or merely support
/// it, requirements carry a "requires" flag for each, capabilities carry a matching flag, and - uniquely -
/// each is authored as an obstacle just inside a doorway. That last point is why entering through a door
/// gated on one of these lands the player in a pocket, while a jump requirement does not: jump height
/// gates reaching the door from inside its room, and dropping in from outside costs nothing.
///
/// A flags enum so a set of them can be passed around without allocating.
/// </summary>
[Flags]
public enum GatedAbility
{
    None = 0,
    GroundedSmallGaps = 1,
    ShotIgnoresTerrain = 2,
    PhaseThroughWalls = 4,
}

/// <summary>
/// Reading and writing <see cref="GatedAbility"/> across the traversal types, so the three abilities are
/// enumerated in one place rather than spelled out as parallel triples at every site that cares.
/// </summary>
public static class GatedAbilities
{
    /// <summary>
    /// Every gated ability, in the order they are rolled for when a requirement is optional. Seeds depend
    /// on that order, so it must not be rearranged.
    /// </summary>
    public static readonly GatedAbility[] inRollOrder =
    {
        GatedAbility.GroundedSmallGaps,
        GatedAbility.ShotIgnoresTerrain,
        GatedAbility.PhaseThroughWalls,
    };

    /// <summary>The field name, for log messages that name the requirement that could not be met.</summary>
    public static string RequirementName(this GatedAbility ability)
    {
        switch (ability)
        {
            case GatedAbility.GroundedSmallGaps: return "requiresGroundedSmallGaps";
            case GatedAbility.ShotIgnoresTerrain: return "requiresShotIgnoresTerrain";
            default: return "requiresPhaseThroughWalls";
        }
    }

    public static bool Has(this TraversalCapabilities capabilities, GatedAbility ability)
    {
        switch (ability)
        {
            case GatedAbility.GroundedSmallGaps: return capabilities.canTraverseGroundedSmallGaps;
            case GatedAbility.ShotIgnoresTerrain: return capabilities.shotIgnoresTerrain;
            default: return capabilities.canPhaseThroughWalls;
        }
    }

    public static bool Requires(this TraversalRequirements requirements, GatedAbility ability)
    {
        switch (ability)
        {
            case GatedAbility.GroundedSmallGaps: return requirements.requiresGroundedSmallGaps;
            case GatedAbility.ShotIgnoresTerrain: return requirements.requiresShotIgnoresTerrain;
            default: return requirements.requiresPhaseThroughWalls;
        }
    }

    public static void SetRequires(this TraversalRequirements requirements, GatedAbility ability, bool value)
    {
        switch (ability)
        {
            case GatedAbility.GroundedSmallGaps:
                requirements.requiresGroundedSmallGaps = value;
                break;
            case GatedAbility.ShotIgnoresTerrain:
                requirements.requiresShotIgnoresTerrain = value;
                break;
            default:
                requirements.requiresPhaseThroughWalls = value;
                break;
        }
    }

    public static bool Requires(this TraversalLimitations limitations, GatedAbility ability)
    {
        switch (ability)
        {
            case GatedAbility.GroundedSmallGaps: return limitations.requiresGroundedSmallGaps;
            case GatedAbility.ShotIgnoresTerrain: return limitations.requiresShotIgnoresTerrain;
            default: return limitations.requiresPhaseThroughWalls;
        }
    }

    public static bool Supports(this TraversalLimitations limitations, GatedAbility ability)
    {
        switch (ability)
        {
            case GatedAbility.GroundedSmallGaps: return limitations.supportsGroundedSmallGaps;
            case GatedAbility.ShotIgnoresTerrain: return limitations.supportsShotIgnoresTerrain;
            default: return limitations.supportsPhaseThroughWalls;
        }
    }
}
